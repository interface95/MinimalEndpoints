using System;

namespace MinimalEndpoints.Abstractions;

[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
public sealed class RoutePrefixAttribute(string prefix) : Attribute
{
    public string Prefix { get; } = prefix;
}
