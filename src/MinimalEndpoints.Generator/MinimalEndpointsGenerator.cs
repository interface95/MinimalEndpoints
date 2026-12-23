using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace MinimalEndpoints.Generator;

[Generator]
public sealed class MinimalEndpointsGenerator : IIncrementalGenerator
{
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var options = context.CompilationProvider.Select(static (compilation, _) => GeneratorOptions.Read(compilation));
        var symbols = options.Select(static (value, _) => value.Symbols);
        var emitOptions = options.Select(static (value, _) => value.Emit);

        var analyses = DiscoverEndpoints(context.SyntaxProvider, symbols);

        var endpoints = Merge(analyses.Select(source => source
            .Where(static analysis => analysis.Endpoint is not null)
            .Select(static (analysis, _) => analysis.Endpoint!.Value)));

        context.RegisterSourceOutput(
            endpoints.Combine(emitOptions),
            static (spc, input) => EndpointEmitter.Emit(spc, input.Left, input.Right));

        // 诊断带源码位置，走单独的输出，避免位置变化时连带重新生成代码。
        var diagnostics = Merge(analyses.Select(source => source
            .SelectMany(static (analysis, _) => analysis.Diagnostics)));

        context.RegisterSourceOutput(diagnostics, static (spc, items) =>
        {
            // 同一个类可能被分析多次（partial、多个路由方法），去重后再上报。
            foreach (var diagnostic in items.Distinct())
            {
                spc.ReportDiagnostic(diagnostic);
            }
        });

        context.RegisterSourceOutput(
            context.CompilationProvider.Select(static (compilation, _) => GetMismatchedVersion(compilation)),
            static (spc, version) => ReportVersionMismatch(spc, version));
    }

    private static List<IncrementalValuesProvider<EndpointAnalysis>> DiscoverEndpoints(
        SyntaxValueProvider syntax,
        IncrementalValueProvider<KnownSymbols> symbols)
    {
        var analyses = new List<IncrementalValuesProvider<EndpointAnalysis>>
        {
            syntax.CreateSyntaxProvider(
                    static (node, _) => IsConventionCandidate(node),
                    static (ctx, ct) => (INamedTypeSymbol)ctx.SemanticModel.GetDeclaredSymbol(ctx.Node, ct)!)
                .Combine(symbols)
                .Select(static (pair, _) => EndpointAnalyzer.AnalyzeConventionType(pair.Left, pair.Right))
        };

        // 方法级路由按特性名查找，不必绑定所有类的所有特性。
        foreach (var attributeName in MetadataNames.RouteAttributes)
        {
            analyses.Add(syntax.ForAttributeWithMetadataName(
                    attributeName,
                    static (node, _) => node is MethodDeclarationSyntax,
                    static (ctx, _) => ctx.TargetSymbol.ContainingType)
                .Combine(symbols)
                .Select(static (pair, _) => EndpointAnalyzer.AnalyzeEndpoint(pair.Left, pair.Right)));
        }

        foreach (var attributeName in MetadataNames.MvcRouteAttributes)
        {
            analyses.Add(syntax.ForAttributeWithMetadataName(
                    attributeName,
                    static (node, _) => node is MethodDeclarationSyntax,
                    static (ctx, _) => (Method: (IMethodSymbol)ctx.TargetSymbol, ctx.Attributes[0].AttributeClass!.Name))
                .Combine(symbols)
                .Select(static (pair, _) => EndpointAnalyzer.AnalyzeMvcMethod(pair.Left.Method, pair.Left.Name, pair.Right)));
        }

        return analyses;
    }

    private static bool IsConventionCandidate(SyntaxNode node)
    {
        // 接口不能成为端点；结构体也不能，但要提示用户。
        if (node is not (ClassDeclarationSyntax or RecordDeclarationSyntax or StructDeclarationSyntax))
        {
            return false;
        }

        var declaration = (TypeDeclarationSyntax)node;
        return declaration.BaseList is not null || declaration.AttributeLists.Count > 0;
    }

    private static IncrementalValueProvider<ImmutableArray<T>> Merge<T>(
        IEnumerable<IncrementalValuesProvider<T>> sources)
    {
        return sources
            .Select(source => source.Collect())
            .Aggregate((left, right) => left
                .Combine(right)
                .Select(static (pair, _) => pair.Left.AddRange(pair.Right)));
    }

    /// <summary>
    /// 返回与生成器版本不一致的 Abstractions 版本；一致或没有引用时返回 null。
    /// </summary>
    private static string? GetMismatchedVersion(Compilation compilation)
    {
        var abstractions = compilation.GetTypeByMetadataName(MetadataNames.DefaultInterfaceType)?.ContainingAssembly;
        if (abstractions?.Name != MetadataNames.AbstractionsAssembly)
        {
            return null;
        }

        var version = abstractions.Identity.Version.ToString(3);
        return version == GeneratorVersion ? null : version;
    }

    private static void ReportVersionMismatch(SourceProductionContext context, string? abstractionsVersion)
    {
        if (abstractionsVersion is null)
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(
            EndpointDiagnostics.VersionMismatch, Location.None, abstractionsVersion, GeneratorVersion));
    }

    private static string GeneratorVersion => typeof(MinimalEndpointsGenerator).Assembly.GetName().Version.ToString(3);
}
