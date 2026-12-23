using System;

namespace MinimalEndpoints.Abstractions;

/// <summary>
/// 端点级配置（可选）：用于显式标记端点，或覆盖默认行为。
/// </summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
public sealed class ApiEndpointAttribute : Attribute
{
    /// <summary>
    /// 已弃用，不再生效：端点只在启动映射时创建一次，一律注册为单例。
    /// Scoped / Transient 依赖请写成路由处理方法的参数，不要用构造函数注入。
    /// </summary>
    [Obsolete("Lifetime has no effect: endpoints are created once at startup and are always registered as singletons. Take scoped dependencies as route handler parameters instead.")]
    public EndpointLifetime Lifetime { get; set; } = EndpointLifetime.Unspecified;

    /// <summary>
    /// 是否跳过该端点的生成注册/映射。
    /// </summary>
    public bool Skip { get; set; } = false;

    /// <summary>
    /// 端点排序（先按 Order，再按类型名）。
    /// </summary>
    public int Order { get; set; } = 0;
}
