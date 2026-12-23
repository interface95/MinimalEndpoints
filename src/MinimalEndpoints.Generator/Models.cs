using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace MinimalEndpoints.Generator;

/// <summary>
/// 生成一个端点所需的全部信息。只含值类型和字符串，两次编译之间可以直接比较。
/// </summary>
internal readonly record struct EndpointInfo(
    string TypeName,
    int Order,
    bool IsRegisteredInContainer,
    bool HasRegisterWebApplication,
    bool HasRegisterEndpointRouteBuilder,
    string? RegisterInterface,
    EquatableArray<MethodRoute> MethodRoutes)
{
    public bool HasRegister => HasRegisterWebApplication || HasRegisterEndpointRouteBuilder;

    /// <summary>
    /// 调用 Register 的表达式；显式实现的接口方法只能通过接口调用。
    /// </summary>
    public string RegisterReceiver => RegisterInterface is null ? "endpoint" : $"(({RegisterInterface})endpoint)";
}

/// <param name="HandlerCast">方法组前的转换，例如 <c>(global::System.Delegate)</c>；不需要时为空字符串。</param>
internal readonly record struct MethodRoute(
    string HttpMethod,
    string Pattern,
    string MethodName,
    string HandlerCast);

internal readonly record struct EndpointAnalysis(EndpointInfo? Endpoint, ImmutableArray<Diagnostic> Diagnostics)
{
    public static EndpointAnalysis None => new(null, ImmutableArray<Diagnostic>.Empty);
}
