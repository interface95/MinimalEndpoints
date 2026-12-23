using Microsoft.CodeAnalysis;

namespace MinimalEndpoints.Generator;

#pragma warning disable RS2008 // 诊断未做发布跟踪（没有 AnalyzerReleases.*.md）。
internal static class EndpointDiagnostics
{
    public static readonly DiagnosticDescriptor AmbiguousRouteMethod = Warning(
        "ME0001",
        "Method-level route handler is ambiguous",
        "Method-level route handler '{0}.{1}' is overloaded; rename the method or use manual Register routing");

    public static readonly DiagnosticDescriptor IgnoredRouteMethod = Warning(
        "ME0002",
        "Method-level route handler is ignored",
        "Method-level route handler '{0}.{1}' is ignored: {2}");

    public static readonly DiagnosticDescriptor IgnoredEndpoint = Warning(
        "ME0003",
        "Endpoint maps no routes",
        "Endpoint '{0}' maps no routes: {1}");

    public static readonly DiagnosticDescriptor MvcRouteAttribute = Warning(
        "ME0004",
        "MVC route attribute is not mapped",
        "'{0}.{1}' is not mapped because it uses Microsoft.AspNetCore.Mvc.{2}; use MinimalEndpoints.Abstractions.{2} instead");

    public static readonly DiagnosticDescriptor VersionMismatch = Warning(
        "ME0005",
        "MinimalEndpoints package versions differ",
        "MinimalEndpoints.Abstractions {0} is used with MinimalEndpoints.Generator {1}; reference the same version of both packages, otherwise endpoints may not be mapped");

    private static DiagnosticDescriptor Warning(string id, string title, string messageFormat)
    {
        return new DiagnosticDescriptor(
            id, title, messageFormat, "MinimalEndpoints", DiagnosticSeverity.Warning, isEnabledByDefault: true);
    }
}
#pragma warning restore RS2008
