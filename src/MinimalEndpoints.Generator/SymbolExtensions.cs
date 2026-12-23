using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace MinimalEndpoints.Generator;

internal static class SymbolExtensions
{
    public static bool IsSame(this ISymbol? left, ISymbol? right)
    {
        return left is not null && SymbolEqualityComparer.Default.Equals(left, right);
    }

    /// <summary>
    /// 比较类型；contract 是 <c>typeof(Base&lt;&gt;)</c> 这样的开放泛型时，匹配它的任意构造类型。
    /// </summary>
    public static bool Matches(this INamedTypeSymbol type, INamedTypeSymbol contract)
    {
        return contract.IsUnboundGenericType
            ? type.OriginalDefinition.IsSame(contract.OriginalDefinition)
            : type.IsSame(contract);
    }

    public static bool InheritsFrom(this INamedTypeSymbol type, INamedTypeSymbol? baseType)
    {
        if (baseType is null)
        {
            return false;
        }

        for (var current = type.BaseType; current is not null; current = current.BaseType)
        {
            if (current.Matches(baseType))
            {
                return true;
            }
        }

        return false;
    }

    public static bool Implements(this INamedTypeSymbol type, INamedTypeSymbol? contract)
    {
        return contract is not null && type.AllInterfaces.Any(implemented => implemented.Matches(contract));
    }

    public static AttributeData? GetAttribute(this ISymbol symbol, INamedTypeSymbol? attributeType)
    {
        if (attributeType is null)
        {
            return null;
        }

        return symbol.GetAttributes().FirstOrDefault(attribute => attribute.AttributeClass.IsSame(attributeType));
    }

    public static T GetNamedArgument<T>(this AttributeData? attribute, string name, T fallback)
    {
        if (attribute is null)
        {
            return fallback;
        }

        foreach (var argument in attribute.NamedArguments)
        {
            if (argument.Key == name && argument.Value.Value is T value)
            {
                return value;
            }
        }

        return fallback;
    }

    public static bool IsVisibleInAssembly(this ISymbol symbol)
    {
        return symbol.DeclaredAccessibility is
            Accessibility.Public or Accessibility.Internal or Accessibility.ProtectedOrInternal;
    }

    /// <summary>
    /// 指定程序集里的生成代码能否调用该方法。
    /// </summary>
    public static bool IsCallableFrom(this IMethodSymbol method, IAssemblySymbol assembly)
    {
        if (method.DeclaredAccessibility == Accessibility.Public)
        {
            return true;
        }

        return method.IsVisibleInAssembly() &&
               (method.ContainingAssembly.IsSame(assembly) || method.ContainingAssembly.GivesAccessTo(assembly));
    }

    public static Location GetSourceLocation(this ISymbol symbol)
    {
        return symbol.Locations.FirstOrDefault(location => location.IsInSource) ?? Location.None;
    }

    public static string ToGlobalName(this ITypeSymbol type)
    {
        return type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
    }

    public static string EscapeIdentifier(this string identifier)
    {
        return SyntaxFacts.GetKeywordKind(identifier) == SyntaxKind.None ? identifier : "@" + identifier;
    }
}
