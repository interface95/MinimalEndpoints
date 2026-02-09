using MinimalEndpoints.Abstractions;
using Microsoft.AspNetCore.Routing;

namespace SampleWebApi.Endpoints;

/// <summary>
/// 演示 [ApiEndpoint(Skip = true)] — 此端点不会被自动注册
/// Demonstrates [ApiEndpoint(Skip = true)] — this endpoint will NOT be auto-registered
/// </summary>
[ApiEndpoint(Skip = true)]
public class SkippedEndpoint : ApiEndpointBase
{
    public override void Register(IEndpointRouteBuilder routes)
    {
        routes.MapGet("/skipped", () => "You should never see this!");
    }
}
