using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace MinimalEndpoints.Generator;

[Generator]
public sealed class MinimalEndpointsGenerator : IIncrementalGenerator
{
#pragma warning disable RS2008 // This project does not ship analyzer diagnostics; ME0001 is a source-generator usage warning.
    private static readonly DiagnosticDescriptor AmbiguousRouteMethodDescriptor = new(
        id: "ME0001",
        title: "Method-level route handler is ambiguous",
        messageFormat: "Method-level route handler '{0}.{1}' is overloaded; rename the method or use manual Register routing",
        category: "MinimalEndpoints",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true);
#pragma warning restore RS2008

    private const string OptionsAttributeMetadataName = "MinimalEndpoints.Abstractions.ApiEndpointsOptionsAttribute";
    private const string EndpointAttributeMetadataName = "MinimalEndpoints.Abstractions.ApiEndpointAttribute";
    private const string DefaultBaseTypeMetadataName = "MinimalEndpoints.Abstractions.ApiEndpointBase";
    private const string DefaultInterfaceTypeMetadataName = "MinimalEndpoints.Abstractions.IApiEndpoint";
    private const string RoutePrefixAttributeMetadataName = "MinimalEndpoints.Abstractions.RoutePrefixAttribute";
    private const string HttpGetAttributeMetadataName = "MinimalEndpoints.Abstractions.HttpGetAttribute";
    private const string HttpPostAttributeMetadataName = "MinimalEndpoints.Abstractions.HttpPostAttribute";
    private const string HttpPutAttributeMetadataName = "MinimalEndpoints.Abstractions.HttpPutAttribute";
    private const string HttpDeleteAttributeMetadataName = "MinimalEndpoints.Abstractions.HttpDeleteAttribute";
    private const string HttpPatchAttributeMetadataName = "MinimalEndpoints.Abstractions.HttpPatchAttribute";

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
                predicate: static (node, _) => node is ClassDeclarationSyntax cds && IsCandidateClass(cds),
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

    private static bool IsCandidateClass(ClassDeclarationSyntax cds)
    {
        return cds.BaseList is not null ||
               cds.AttributeLists.Count > 0 ||
               cds.Members.OfType<MethodDeclarationSyntax>().Any(m => m.AttributeLists.Count > 0);
    }

    private static GeneratorOptions ReadOptions(Compilation compilation)
    {
        var optionsAttr = compilation.GetTypeByMetadataName(OptionsAttributeMetadataName);
        var endpointAttr = compilation.GetTypeByMetadataName(EndpointAttributeMetadataName);
        var routePrefixAttr = compilation.GetTypeByMetadataName(RoutePrefixAttributeMetadataName);
        var httpGetAttr = compilation.GetTypeByMetadataName(HttpGetAttributeMetadataName);
        var httpPostAttr = compilation.GetTypeByMetadataName(HttpPostAttributeMetadataName);
        var httpPutAttr = compilation.GetTypeByMetadataName(HttpPutAttributeMetadataName);
        var httpDeleteAttr = compilation.GetTypeByMetadataName(HttpDeleteAttributeMetadataName);
        var httpPatchAttr = compilation.GetTypeByMetadataName(HttpPatchAttributeMetadataName);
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
            RoutePrefixAttribute: routePrefixAttr,
            HttpGetAttribute: httpGetAttr,
            HttpPostAttribute: httpPostAttr,
            HttpPutAttribute: httpPutAttr,
            HttpDeleteAttribute: httpDeleteAttr,
            HttpPatchAttribute: httpPatchAttr,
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
        var methodRoutes = CollectMethodRoutes(type, options);

        if (!isMarked && !matchesBase && !matchesInterface && methodRoutes.Routes.IsEmpty && methodRoutes.InvalidRoutes.IsEmpty)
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
            HasRegisterEndpointRouteBuilder: registerKinds.HasRegisterEndpointRouteBuilder,
            MethodRoutes: methodRoutes.Routes,
            InvalidRoutes: methodRoutes.InvalidRoutes);
    }

    private static MethodRouteCollection CollectMethodRoutes(INamedTypeSymbol type, GeneratorOptions options)
    {
        var verbs = new[]
        {
            new HttpVerb(options.HttpGetAttribute, "Get"),
            new HttpVerb(options.HttpPostAttribute, "Post"),
            new HttpVerb(options.HttpPutAttribute, "Put"),
            new HttpVerb(options.HttpDeleteAttribute, "Delete"),
            new HttpVerb(options.HttpPatchAttribute, "Patch")
        };

        if (verbs.All(v => v.AttributeType is null))
            return new MethodRouteCollection(ImmutableArray<MethodRoute>.Empty, ImmutableArray<InvalidMethodRoute>.Empty);

        var prefix = GetRoutePrefix(type, options.RoutePrefixAttribute);
        var routes = new List<MethodRoute>();
        var invalidRoutes = new List<InvalidMethodRoute>();
        var publicStaticMethodCounts = type.GetMembers()
            .OfType<IMethodSymbol>()
            .Where(IsPublicStaticOrdinaryNonGenericMethod)
            .GroupBy(method => method.Name, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal);

        foreach (var method in type.GetMembers().OfType<IMethodSymbol>())
        {
            if (!IsSupportedRouteMethod(method))
                continue;

            var matchingVerbs = GetMatchingVerbs(method, verbs).ToArray();
            if (matchingVerbs.Length == 0)
                continue;

            if (matchingVerbs.Length != 1)
                continue;

            if (publicStaticMethodCounts.TryGetValue(method.Name, out var overloadCount) && overloadCount > 1)
            {
                invalidRoutes.Add(new InvalidMethodRoute(type.Name, method.Name));
                continue;
            }

            var (verb, pattern) = matchingVerbs[0];
            routes.Add(new MethodRoute(
                HttpMethod: verb,
                Pattern: CombinePrefix(prefix, pattern),
                MethodName: method.Name,
                SortKey: GetSourceSortKey(method)));
        }

        return new MethodRouteCollection(
            routes
            .OrderBy(route => route.SortKey)
            .ThenBy(route => route.MethodName, StringComparer.Ordinal)
                .ToImmutableArray(),
            invalidRoutes
                .Distinct()
                .ToImmutableArray());
    }

    private static string? GetRoutePrefix(INamedTypeSymbol type, INamedTypeSymbol? routePrefixAttribute)
    {
        var attr = GetAttribute(type, routePrefixAttribute);
        if (attr is { ConstructorArguments.Length: > 0 } && attr.ConstructorArguments[0].Value is string prefix)
            return prefix;

        return null;
    }

    private static bool IsSupportedRouteMethod(IMethodSymbol method)
    {
        return IsPublicStaticOrdinaryNonGenericMethod(method);
    }

    private static bool IsPublicStaticOrdinaryNonGenericMethod(IMethodSymbol method)
    {
        return method.IsStatic &&
               !method.IsGenericMethod &&
               method.DeclaredAccessibility == Accessibility.Public &&
               method.MethodKind == MethodKind.Ordinary;
    }

    private static IEnumerable<(string Verb, string Pattern)> GetMatchingVerbs(IMethodSymbol method, HttpVerb[] verbs)
    {
        foreach (var verb in verbs)
        {
            if (verb.AttributeType is null)
                continue;

            var attr = GetAttribute(method, verb.AttributeType);
            if (attr is { ConstructorArguments.Length: > 0 } && attr.ConstructorArguments[0].Value is string pattern)
                yield return (verb.MethodName, pattern);
        }
    }

    private static int GetSourceSortKey(IMethodSymbol method)
    {
        var location = method.Locations.FirstOrDefault(l => l.IsInSource);
        return location?.SourceSpan.Start ?? int.MaxValue;
    }

    private static string CombinePrefix(string? prefix, string pattern)
    {
        if (string.IsNullOrEmpty(prefix))
            return pattern;

        var trimmedPrefix = prefix!.TrimEnd('/');
        if (trimmedPrefix.Length == 0 && prefix.StartsWith("/", StringComparison.Ordinal))
            trimmedPrefix = "/";

        if (string.IsNullOrEmpty(pattern))
            return trimmedPrefix;

        var normalizedPattern = pattern.StartsWith("/", StringComparison.Ordinal) ? pattern : "/" + pattern;
        if (trimmedPrefix == "/")
            return normalizedPattern;

        return trimmedPrefix + normalizedPattern;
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

    private static AttributeData? GetAttribute(IMethodSymbol method, INamedTypeSymbol attrType)
    {
        foreach (var a in method.GetAttributes())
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

        foreach (var invalidRoute in endpoints.SelectMany(endpoint => endpoint.InvalidRoutes).Distinct())
        {
            context.ReportDiagnostic(Diagnostic.Create(
                AmbiguousRouteMethodDescriptor,
                Location.None,
                invalidRoute.TypeName,
                invalidRoute.MethodName));
        }

        var ordered = endpoints
            .GroupBy(e => e.TypeName, StringComparer.Ordinal)
            .Select(g => g.First())
            .OrderBy(e => e.Order)
            .ThenBy(e => e.TypeName, StringComparer.Ordinal)
            .ToArray();

        var hasMethodRoutes = ordered.Any(ep => !ep.MethodRoutes.IsDefaultOrEmpty);

        var needsWebApplicationUsingForRouteBuilderCast =
            emitRouteBuilder &&
            ordered.Any(ep => ep.HasRegisterWebApplication && !ep.HasRegisterEndpointRouteBuilder);

        var sb = new StringBuilder();
        sb.AppendLine("// <auto-generated/>");
        sb.AppendLine("using System;");
        sb.AppendLine("using Microsoft.Extensions.DependencyInjection;");
        if (emitWebApp || needsWebApplicationUsingForRouteBuilderCast || hasMethodRoutes)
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
            if (!ep.NeedsInstanceRegistration)
                continue;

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
                if (ordered.Any(ep => ep.NeedsRouteBuilderServiceProvider))
                    sb.AppendLine("            var sp = routes.ServiceProvider;");
                foreach (var ep in ordered)
                {
                    AppendMethodRoutes(sb, ep, "routes");

                    if (!ep.NeedsRouteBuilderServiceProvider)
                        continue;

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
                if (ordered.Any(ep => ep.NeedsWebApplicationServiceProvider))
                    sb.AppendLine("            var sp = app.Services;");
                foreach (var ep in ordered)
                {
                    AppendMethodRoutes(sb, ep, "app");

                    if (!ep.NeedsWebApplicationServiceProvider)
                        continue;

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

    private static void AppendMethodRoutes(StringBuilder sb, EndpointInfo endpoint, string routeBuilderVariable)
    {
        foreach (var route in endpoint.MethodRoutes)
        {
            sb.Append("            ")
                .Append(routeBuilderVariable)
                .Append(".Map")
                .Append(route.HttpMethod)
                .Append('(')
                .Append(SymbolDisplay.FormatLiteral(route.Pattern, quote: true))
                .Append(", ")
                .Append(endpoint.TypeName)
                .Append('.')
                .Append(EscapeIdentifier(route.MethodName))
                .AppendLine(");");
        }
    }

    private static string EscapeIdentifier(string identifier)
    {
        return SyntaxFacts.GetKeywordKind(identifier) == SyntaxKind.None ? identifier : "@" + identifier;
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
        INamedTypeSymbol? RoutePrefixAttribute,
        INamedTypeSymbol? HttpGetAttribute,
        INamedTypeSymbol? HttpPostAttribute,
        INamedTypeSymbol? HttpPutAttribute,
        INamedTypeSymbol? HttpDeleteAttribute,
        INamedTypeSymbol? HttpPatchAttribute,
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
        bool HasRegisterEndpointRouteBuilder,
        ImmutableArray<MethodRoute> MethodRoutes,
        ImmutableArray<InvalidMethodRoute> InvalidRoutes)
    {
        public bool NeedsInstanceRegistration => HasRegisterWebApplication || HasRegisterEndpointRouteBuilder;

        public bool NeedsRouteBuilderServiceProvider => HasRegisterEndpointRouteBuilder || HasRegisterWebApplication;

        public bool NeedsWebApplicationServiceProvider => NeedsInstanceRegistration;
    }

    private readonly record struct MethodRoute(
        string HttpMethod,
        string Pattern,
        string MethodName,
        int SortKey);

    private readonly record struct InvalidMethodRoute(string TypeName, string MethodName);

    private readonly record struct MethodRouteCollection(
        ImmutableArray<MethodRoute> Routes,
        ImmutableArray<InvalidMethodRoute> InvalidRoutes);

    private readonly record struct HttpVerb(INamedTypeSymbol? AttributeType, string MethodName);
}
