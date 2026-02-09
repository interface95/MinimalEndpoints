using System;

namespace MinimalEndpoints.Abstractions;

/// <summary>
/// 端点级配置（可选）：用于显式标记端点，或覆盖默认行为。
/// </summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
public sealed class ApiEndpointAttribute : Attribute
{
    /// <summary>
    /// DI 生命周期覆盖。
    /// </summary>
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
