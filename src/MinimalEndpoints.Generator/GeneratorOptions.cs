using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace MinimalEndpoints.Generator;

/// <summary>
/// 分析端点时用到的符号。符号属于某一次编译，只能停留在分析阶段，不能传给输出阶段。
/// </summary>
internal readonly record struct KnownSymbols(
    INamedTypeSymbol? EndpointAttribute,
    INamedTypeSymbol? RoutePrefixAttribute,
    INamedTypeSymbol? HttpGetAttribute,
    INamedTypeSymbol? HttpPostAttribute,
    INamedTypeSymbol? HttpPutAttribute,
    INamedTypeSymbol? HttpDeleteAttribute,
    INamedTypeSymbol? HttpPatchAttribute,
    INamedTypeSymbol? BaseType,
    INamedTypeSymbol? InterfaceType,
    INamedTypeSymbol? DefaultBaseType,
    INamedTypeSymbol? DefaultInterfaceType,
    INamedTypeSymbol? WebApplication,
    INamedTypeSymbol? EndpointRouteBuilder)
{
    public IEnumerable<(string Verb, INamedTypeSymbol? Attribute)> Verbs
    {
        get
        {
            yield return ("Get", HttpGetAttribute);
            yield return ("Post", HttpPostAttribute);
            yield return ("Put", HttpPutAttribute);
            yield return ("Delete", HttpDeleteAttribute);
            yield return ("Patch", HttpPatchAttribute);
        }
    }
}

/// <summary>
/// 生成代码时用到的选项，全部是值。
/// </summary>
internal readonly record struct EmitOptions(
    string GeneratedNamespace,
    string GeneratedClassName,
    string AddMethodName,
    string MapMethodName,
    bool EmitWebApplicationOverload,
    bool EmitEndpointRouteBuilderOverload);

internal readonly record struct GeneratorOptions(KnownSymbols Symbols, EmitOptions Emit)
{
    public static GeneratorOptions Read(Compilation compilation)
    {
        var attribute = compilation.Assembly.GetAttribute(
            compilation.GetTypeByMetadataName(MetadataNames.OptionsAttribute));
        var defaultBaseType = compilation.GetTypeByMetadataName(MetadataNames.DefaultBaseType);
        var defaultInterfaceType = compilation.GetTypeByMetadataName(MetadataNames.DefaultInterfaceType);

        var symbols = new KnownSymbols(
            EndpointAttribute: compilation.GetTypeByMetadataName(MetadataNames.EndpointAttribute),
            RoutePrefixAttribute: compilation.GetTypeByMetadataName(MetadataNames.RoutePrefixAttribute),
            HttpGetAttribute: compilation.GetTypeByMetadataName(MetadataNames.HttpGetAttribute),
            HttpPostAttribute: compilation.GetTypeByMetadataName(MetadataNames.HttpPostAttribute),
            HttpPutAttribute: compilation.GetTypeByMetadataName(MetadataNames.HttpPutAttribute),
            HttpDeleteAttribute: compilation.GetTypeByMetadataName(MetadataNames.HttpDeleteAttribute),
            HttpPatchAttribute: compilation.GetTypeByMetadataName(MetadataNames.HttpPatchAttribute),
            BaseType: attribute.GetNamedArgument("BaseType", defaultBaseType),
            InterfaceType: attribute.GetNamedArgument("InterfaceType", defaultInterfaceType),
            DefaultBaseType: defaultBaseType,
            DefaultInterfaceType: defaultInterfaceType,
            WebApplication: compilation.GetTypeByMetadataName(MetadataNames.WebApplication),
            EndpointRouteBuilder: compilation.GetTypeByMetadataName(MetadataNames.EndpointRouteBuilder));

        var generatedNamespace = attribute.GetNamedArgument("GeneratedNamespace", string.Empty);
        if (string.IsNullOrWhiteSpace(generatedNamespace))
        {
            generatedNamespace = ToNamespace(compilation.AssemblyName);
        }

        var emit = new EmitOptions(
            GeneratedNamespace: generatedNamespace,
            GeneratedClassName: attribute.GetNamedArgument("GeneratedClassName", "GeneratedApiEndpoints"),
            AddMethodName: attribute.GetNamedArgument("AddMethodName", "AddApiEndpoints"),
            MapMethodName: attribute.GetNamedArgument("MapMethodName", "MapApiEndpoints"),
            EmitWebApplicationOverload:
                symbols.WebApplication is not null &&
                attribute.GetNamedArgument("EmitWebApplicationOverload", true),
            EmitEndpointRouteBuilderOverload:
                symbols.EndpointRouteBuilder is not null &&
                attribute.GetNamedArgument("EmitEndpointRouteBuilderOverload", true));

        return new GeneratorOptions(symbols, emit);
    }

    /// <summary>
    /// 程序集名可以包含连字符、空格或以数字开头，逐段转换成合法的命名空间。
    /// </summary>
    private static string ToNamespace(string? assemblyName)
    {
        if (string.IsNullOrWhiteSpace(assemblyName))
        {
            return "Generated";
        }

        return string.Join(".", assemblyName!.Split('.').Select(ToIdentifier));
    }

    private static string ToIdentifier(string text)
    {
        var sb = new StringBuilder(text.Length + 1);
        foreach (var c in text)
        {
            sb.Append(SyntaxFacts.IsIdentifierPartCharacter(c) ? c : '_');
        }

        if (sb.Length == 0 || !SyntaxFacts.IsIdentifierStartCharacter(sb[0]))
        {
            sb.Insert(0, '_');
        }

        return sb.ToString().EscapeIdentifier();
    }
}
