using MinimalEndpoints.Abstractions;
using Microsoft.AspNetCore.Routing;

namespace SampleWebApi.Endpoints;

/// <summary>
/// 最简端点示例 / Simplest endpoint example
/// </summary>
public class HelloEndpoint : ApiEndpointBase
{
    public override void Register(IEndpointRouteBuilder routes)
    {
        routes.MapGet("/hello", () => new { Message = "Hello from MinimalEndpoints!" });
        routes.MapGet("/hello/{name}", (string name) => new { Message = $"Hello, {name}!" });
    }
}
