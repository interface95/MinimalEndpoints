using System;

namespace MinimalEndpoints.Abstractions;

/// <summary>
/// 控制 ApiEndpointsGenerator 的生成行为（程序集级配置）。
/// </summary>
[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = false)]
public sealed class ApiEndpointsOptionsAttribute : Attribute
{
    /// <summary>
    /// 约定式发现：继承该基类的非抽象类视为端点。
    /// </summary>
    public Type? BaseType { get; set; }

    /// <summary>
    /// 约定式发现：实现该接口的非抽象类视为端点。
    /// </summary>
    public Type? InterfaceType { get; set; }

    /// <summary>
    /// 生成代码的命名空间。
    /// </summary>
    public string? GeneratedNamespace { get; set; }

    /// <summary>
    /// 生成的静态类名。
    /// </summary>
    public string? GeneratedClassName { get; set; }

    /// <summary>
    /// 生成的 DI 扩展方法名。
    /// </summary>
    public string AddMethodName { get; set; } = "AddApiEndpoints";

    /// <summary>
    /// 生成的路由映射扩展方法名。
    /// </summary>
    public string MapMethodName { get; set; } = "MapApiEndpoints";

    /// <summary>
    /// 未指定 Lifetime 的端点默认注册生命周期。
    /// </summary>
    public EndpointLifetime DefaultLifetime { get; set; } = EndpointLifetime.Singleton;

    /// <summary>
    /// 是否生成 MapApiEndpoints(WebApplication) 重载。
    /// </summary>
    public bool EmitWebApplicationOverload { get; set; } = true;

    /// <summary>
    /// 是否生成 MapApiEndpoints(IEndpointRouteBuilder) 重载。
    /// </summary>
    public bool EmitEndpointRouteBuilderOverload { get; set; } = true;
}
