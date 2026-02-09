using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace MinimalEndpoints.Generator;

[Generator]
public sealed class MinimalEndpointsGenerator : IIncrementalGenerator
{
    private const string OptionsAttributeMetadataName = "MinimalEndpoints.Abstractions.ApiEndpointsOptionsAttribute";
    private const string EndpointAttributeMetadataName = "MinimalEndpoints.Abstractions.ApiEndpointAttribute";
    private const string DefaultBaseTypeMetadataName = "MinimalEndpoints.Abstractions.ApiEndpointBase";
    private const string DefaultInterfaceTypeMetadataName = "MinimalEndpoints.Abstractions.IApiEndpoint";

    private enum EndpointLifetime
    {
        Unspecified = 0,
        Singleton = 1,
        Scoped = 2,
        Transient = 3
    }

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var optionsProvider = context.CompilationProvider.Select(
            static (compilation, ct) => ReadOptions(compilation));

        var candidateTypes = context.SyntaxProvider
            .CreateSyntaxProvider(
                predicate: static (node, _) => node is ClassDeclarationSyntax cds && (cds.BaseList is not null || cds.AttributeLists.Count > 0),
                transform: static (ctx, ct) =>
                {
                    var cds = (ClassDeclarationSyntax)ctx.Node;
                    return ctx.SemanticModel.GetDeclaredSymbol(cds, ct) as INamedTypeSymbol;
                })
            .Where(static s => s is not null)!;

        var endpointsProvider = candidateTypes
            .Combine(optionsProvider)
            .Select(static (pair, ct) => TryCreateEndpointInfo(pair.Left, pair.Right))
            .Where(static e => e is not null)
            .Select(static (e, ct) => e!.Value)
            .Collect();

        var generationInput = endpointsProvider.Combine(optionsProvider);

        context.RegisterSourceOutput(
            generationInput,
            (spc, input) =>
            {
                var endpoints = input.Left;
                var options = input.Right;
                Emit(spc, endpoints, options);
            });
    }

    private static GeneratorOptions ReadOptions(Compilation compilation)
    {
        var optionsAttr = compilation.GetTypeByMetadataName(OptionsAttributeMetadataName);
        var endpointAttr = compilation.GetTypeByMetadataName(EndpointAttributeMetadataName);
        var webApplication = compilation.GetTypeByMetadataName("Microsoft.AspNetCore.Builder.WebApplication");
        var endpointRouteBuilder = compilation.GetTypeByMetadataName("Microsoft.AspNetCore.Routing.IEndpointRouteBuilder");

        INamedTypeSymbol? baseType = null;
        INamedTypeSymbol? interfaceType = null;
        string? generatedNamespace = null;
        string? generatedClassName = null;
        string addMethodName = "AddApiEndpoints";
        string mapMethodName = "MapApiEndpoints";
        EndpointLifetime defaultLifetime = EndpointLifetime.Singleton;
        bool emitWebAppOverload = true;
        bool emitRouteBuilderOverload = true;

        if (optionsAttr is not null)
        {
            var attrs = compilation.Assembly.GetAttributes();
            var opt = attrs.FirstOrDefault(a => SymbolEqualityComparer.Default.Equals(a.AttributeClass, optionsAttr));
            if (opt is not null)
            {
                foreach (var namedArg in opt.NamedArguments)
                {
                    switch (namedArg.Key)
                    {
                        case "BaseType":
                            if (namedArg.Value.Kind == TypedConstantKind.Type &&
                                namedArg.Value.Value is INamedTypeSymbol t1)
                                baseType = t1;
                            break;
                        case "InterfaceType":
                            if (namedArg.Value.Kind == TypedConstantKind.Type &&
                                namedArg.Value.Value is INamedTypeSymbol t2)
                                interfaceType = t2;
                            break;
                        case "GeneratedNamespace":
                            generatedNamespace = namedArg.Value.Value as string;
                            break;
                        case "GeneratedClassName":
                            generatedClassName = namedArg.Value.Value as string;
                            break;
                        case "AddMethodName":
                            addMethodName = namedArg.Value.Value as string ?? addMethodName;
                            break;
                        case "MapMethodName":
                            mapMethodName = namedArg.Value.Value as string ?? mapMethodName;
                            break;
                        case "DefaultLifetime":
                            if (namedArg.Value.Value is int l)
                                defaultLifetime = (EndpointLifetime)l;
                            break;
                        case "EmitWebApplicationOverload":
                            if (namedArg.Value.Value is bool b1)
                                emitWebAppOverload = b1;
                            break;
                        case "EmitEndpointRouteBuilderOverload":
                            if (namedArg.Value.Value is bool b2)
                                emitRouteBuilderOverload = b2;
                            break;
                    }
                }
            }
        }

        baseType ??= compilation.GetTypeByMetadataName(DefaultBaseTypeMetadataName);
        interfaceType ??= compilation.GetTypeByMetadataName(DefaultInterfaceTypeMetadataName);

        generatedNamespace ??= compilation.AssemblyName ?? "Generated";
        generatedClassName ??= "GeneratedApiEndpoints";

        return new GeneratorOptions(
            EndpointAttribute: endpointAttr,
            BaseType: baseType,
            InterfaceType: interfaceType,
            WebApplication: webApplication,
            EndpointRouteBuilder: endpointRouteBuilder,
            GeneratedNamespace: generatedNamespace,
            GeneratedClassName: generatedClassName,
            AddMethodName: addMethodName,
            MapMethodName: mapMethodName,
            DefaultLifetime: defaultLifetime,
            EmitWebApplicationOverload: emitWebAppOverload,
            EmitEndpointRouteBuilderOverload: emitRouteBuilderOverload);
    }

    private static EndpointInfo? TryCreateEndpointInfo(INamedTypeSymbol? type, GeneratorOptions options)
    {
        if (type is null)
            return null;

        if (type.TypeKind != TypeKind.Class || type.IsAbstract)
            return null;

        var endpointAttrData = GetAttribute(type, options.EndpointAttribute);
        var isMarked = endpointAttrData is not null;

        if (endpointAttrData is not null)
        {
            var skip = GetNamedBool(endpointAttrData, "Skip");
            if (skip == true)
                return null;
        }

        var matchesBase = options.BaseType is not null && InheritsFrom(type, options.BaseType);
        var matchesInterface = options.InterfaceType is not null && Implements(type, options.InterfaceType);

        if (!isMarked && !matchesBase && !matchesInterface)
            return null;

        var lifetime = options.DefaultLifetime;
        var lifetimeOverride = GetNamedEnum(endpointAttrData, "Lifetime");
        if (lifetimeOverride is EndpointLifetime lt && lt != EndpointLifetime.Unspecified)
            lifetime = lt;

        var order = GetNamedInt(endpointAttrData, "Order") ?? 0;

        var typeName = type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)
            .Replace("global::", string.Empty);

        var registerKinds = GetRegisterKinds(type, options.WebApplication, options.EndpointRouteBuilder);

        return new EndpointInfo(
            TypeName: typeName,
            Lifetime: lifetime,
            Order: order,
            HasRegisterWebApplication: registerKinds.HasRegisterWebApplication,
            HasRegisterEndpointRouteBuilder: registerKinds.HasRegisterEndpointRouteBuilder);
    }

    private static AttributeData? GetAttribute(INamedTypeSymbol type, INamedTypeSymbol? attrType)
    {
        if (attrType is null)
            return null;

        foreach (var a in type.GetAttributes())
        {
            if (SymbolEqualityComparer.Default.Equals(a.AttributeClass, attrType))
                return a;
        }

        return null;
    }

    private static bool InheritsFrom(INamedTypeSymbol type, INamedTypeSymbol baseType)
    {
        for (var t = type.BaseType; t is not null; t = t.BaseType)
        {
            if (SymbolEqualityComparer.Default.Equals(t, baseType))
                return true;
        }
        return false;
    }

    private static bool Implements(INamedTypeSymbol type, INamedTypeSymbol iface)
    {
        return type.AllInterfaces.Any(i => SymbolEqualityComparer.Default.Equals(i, iface));
    }

    private static bool? GetNamedBool(AttributeData attr, string name)
    {
        foreach (var kv in attr.NamedArguments)
        {
            if (kv.Key == name && kv.Value.Value is bool b)
                return b;
        }
        return null;
    }

    private static int? GetNamedInt(AttributeData? attr, string name)
    {
        if (attr is null)
            return null;

        foreach (var kv in attr.NamedArguments)
        {
            if (kv.Key == name && kv.Value.Value is int i)
                return i;
        }
        return null;
    }

    private static EndpointLifetime? GetNamedEnum(AttributeData? attr, string name)
    {
        if (attr is null)
            return null;

        foreach (var kv in attr.NamedArguments)
        {
            if (kv.Key == name && kv.Value.Value is int i)
                return (EndpointLifetime)i;
        }
        return null;
    }

    private static void Emit(SourceProductionContext context, ImmutableArray<EndpointInfo> endpoints, GeneratorOptions options)
    {
        if (endpoints.IsDefaultOrEmpty)
            return;

        var emitWebApp = options.EmitWebApplicationOverload && options.WebApplication is not null;
        var emitRouteBuilder = options.EmitEndpointRouteBuilderOverload && options.EndpointRouteBuilder is not null;

        var canEmitMap = emitWebApp || emitRouteBuilder;

        var ordered = endpoints
            .OrderBy(e => e.Order)
            .ThenBy(e => e.TypeName, StringComparer.Ordinal)
            .ToArray();

        var needsWebApplicationUsingForRouteBuilderCast =
            emitRouteBuilder &&
            ordered.Any(ep => ep.HasRegisterWebApplication && !ep.HasRegisterEndpointRouteBuilder);

        var sb = new StringBuilder();
        sb.AppendLine("// <auto-generated/>");
        sb.AppendLine("using System;");
        sb.AppendLine("using Microsoft.Extensions.DependencyInjection;");
        if (emitWebApp || needsWebApplicationUsingForRouteBuilderCast)
            sb.AppendLine("using Microsoft.AspNetCore.Builder;");
        if (emitRouteBuilder)
            sb.AppendLine("using Microsoft.AspNetCore.Routing;");
        sb.AppendLine();
        sb.Append("namespace ").Append(options.GeneratedNamespace).AppendLine();
        sb.AppendLine("{");
        sb.Append("    public static class ").Append(options.GeneratedClassName).AppendLine();
        sb.AppendLine("    {");

        // AddApiEndpoints
        sb.Append("        public static void ").Append(options.AddMethodName).AppendLine("(this IServiceCollection services)");
        sb.AppendLine("        {");
        foreach (var ep in ordered)
        {
            var reg = ep.Lifetime switch
            {
                EndpointLifetime.Scoped => "AddScoped",
                EndpointLifetime.Transient => "AddTransient",
                _ => "AddSingleton"
            };
            sb.Append("            services.").Append(reg).Append('<').Append(ep.TypeName).AppendLine(">();");
        }
        sb.AppendLine("        }");

        if (canEmitMap)
        {
            sb.AppendLine();

            if (emitRouteBuilder)
            {
                sb.Append("        public static void ").Append(options.MapMethodName)
                    .AppendLine("(this IEndpointRouteBuilder routes)");
                sb.AppendLine("        {");
                sb.AppendLine("            var sp = routes.ServiceProvider;");
                foreach (var ep in ordered)
                {
                    sb.AppendLine("            {");
                    sb.Append("                var endpoint = sp.GetRequiredService<").Append(ep.TypeName).AppendLine(">();");
                    if (ep.HasRegisterEndpointRouteBuilder)
                    {
                        sb.AppendLine("                endpoint.Register(routes);");
                    }
                    else if (ep.HasRegisterWebApplication)
                    {
                        sb.AppendLine("                if (routes is WebApplication app) endpoint.Register(app);");
                        sb.AppendLine("                else throw new InvalidOperationException(\"Endpoint requires WebApplication but routes is not a WebApplication.\");");
                    }
                    else
                    {
                        sb.AppendLine("                // No compatible Register(...) method found.");
                    }
                    sb.AppendLine("            }");
                }
                sb.AppendLine("        }");
            }

            if (emitWebApp)
            {
                sb.AppendLine();
                sb.Append("        public static void ").Append(options.MapMethodName)
                    .AppendLine("(this WebApplication app)");
                sb.AppendLine("        {");
                sb.AppendLine("            var sp = app.Services;");
                foreach (var ep in ordered)
                {
                    sb.AppendLine("            {");
                    sb.Append("                var endpoint = sp.GetRequiredService<").Append(ep.TypeName).AppendLine(">();");
                    if (ep.HasRegisterWebApplication)
                    {
                        sb.AppendLine("                endpoint.Register(app);");
                    }
                    else if (ep.HasRegisterEndpointRouteBuilder)
                    {
                        sb.AppendLine("                endpoint.Register(app); // WebApplication implements IEndpointRouteBuilder");
                    }
                    else
                    {
                        sb.AppendLine("                // No compatible Register(...) method found.");
                    }
                    sb.AppendLine("            }");
                }
                sb.AppendLine("        }");
            }
        }

        sb.AppendLine("    }");
        sb.AppendLine("}");

        context.AddSource($"{options.GeneratedClassName}.g.cs", SourceText.From(sb.ToString(), Encoding.UTF8));
    }

    private static (bool HasRegisterWebApplication, bool HasRegisterEndpointRouteBuilder) GetRegisterKinds(
        INamedTypeSymbol type,
        INamedTypeSymbol? webApplication,
        INamedTypeSymbol? endpointRouteBuilder)
    {
        var methods = type.GetMembers("Register").OfType<IMethodSymbol>().Where(m => !m.IsStatic).ToArray();

        var hasWebApp =
            webApplication is not null &&
            methods.Any(m => m.Parameters.Length == 1 && SymbolEqualityComparer.Default.Equals(m.Parameters[0].Type, webApplication));

        var hasRouteBuilder =
            endpointRouteBuilder is not null &&
            methods.Any(m => m.Parameters.Length == 1 && SymbolEqualityComparer.Default.Equals(m.Parameters[0].Type, endpointRouteBuilder));

        return (hasWebApp, hasRouteBuilder);
    }

    private readonly record struct GeneratorOptions(
        INamedTypeSymbol? EndpointAttribute,
        INamedTypeSymbol? BaseType,
        INamedTypeSymbol? InterfaceType,
        INamedTypeSymbol? WebApplication,
        INamedTypeSymbol? EndpointRouteBuilder,
        string GeneratedNamespace,
        string GeneratedClassName,
        string AddMethodName,
        string MapMethodName,
        EndpointLifetime DefaultLifetime,
        bool EmitWebApplicationOverload,
        bool EmitEndpointRouteBuilderOverload);

    private readonly record struct EndpointInfo(
        string TypeName,
        EndpointLifetime Lifetime,
        int Order,
        bool HasRegisterWebApplication,
        bool HasRegisterEndpointRouteBuilder);
}
