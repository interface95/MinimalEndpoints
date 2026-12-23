using System.Collections.Immutable;

namespace MinimalEndpoints.Generator;

/// <summary>
/// 生成器按元数据名识别的类型。生成器不引用 Abstractions，新增公共类型时在这里登记名字。
/// </summary>
internal static class MetadataNames
{
    public const string AbstractionsAssembly = "MinimalEndpoints.Abstractions";
    public const string OptionsAttribute = "MinimalEndpoints.Abstractions.ApiEndpointsOptionsAttribute";
    public const string EndpointAttribute = "MinimalEndpoints.Abstractions.ApiEndpointAttribute";
    public const string DefaultBaseType = "MinimalEndpoints.Abstractions.ApiEndpointBase";
    public const string DefaultInterfaceType = "MinimalEndpoints.Abstractions.IApiEndpoint";
    public const string RoutePrefixAttribute = "MinimalEndpoints.Abstractions.RoutePrefixAttribute";
    public const string HttpGetAttribute = "MinimalEndpoints.Abstractions.HttpGetAttribute";
    public const string HttpPostAttribute = "MinimalEndpoints.Abstractions.HttpPostAttribute";
    public const string HttpPutAttribute = "MinimalEndpoints.Abstractions.HttpPutAttribute";
    public const string HttpDeleteAttribute = "MinimalEndpoints.Abstractions.HttpDeleteAttribute";
    public const string HttpPatchAttribute = "MinimalEndpoints.Abstractions.HttpPatchAttribute";
    public const string WebApplication = "Microsoft.AspNetCore.Builder.WebApplication";
    public const string EndpointRouteBuilder = "Microsoft.AspNetCore.Routing.IEndpointRouteBuilder";

    public static readonly ImmutableArray<string> RouteAttributes = ImmutableArray.Create(
        HttpGetAttribute, HttpPostAttribute, HttpPutAttribute, HttpDeleteAttribute, HttpPatchAttribute);

    /// <summary>
    /// MVC 的同名特性。它们不会被映射，只用来提示用户引错了命名空间。
    /// </summary>
    public static readonly ImmutableArray<string> MvcRouteAttributes = ImmutableArray.Create(
        "Microsoft.AspNetCore.Mvc.HttpGetAttribute",
        "Microsoft.AspNetCore.Mvc.HttpPostAttribute",
        "Microsoft.AspNetCore.Mvc.HttpPutAttribute",
        "Microsoft.AspNetCore.Mvc.HttpDeleteAttribute",
        "Microsoft.AspNetCore.Mvc.HttpPatchAttribute");
}
