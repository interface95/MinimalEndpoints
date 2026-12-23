using MinimalEndpoints.Abstractions;
using Microsoft.AspNetCore.Routing;

namespace SampleWebApi.Endpoints;

/// <summary>
/// 天气端点示例 — 演示注册顺序 / Weather endpoint — demonstrates ordering
/// </summary>
[ApiEndpoint(Order = 10)]
public class WeatherEndpoint : ApiEndpointBase
{
    private static readonly string[] Summaries =
    [
        "Freezing", "Bracing", "Chilly", "Cool", "Mild",
        "Warm", "Balmy", "Hot", "Sweltering", "Scorching"
    ];

    public override void Register(IEndpointRouteBuilder routes)
    {
        routes.MapGet("/weather", () =>
        {
            var forecasts = Enumerable.Range(1, 5).Select(i => new
            {
                Date = DateOnly.FromDateTime(DateTime.Now.AddDays(i)),
                TemperatureC = Random.Shared.Next(-20, 55),
                Summary = Summaries[Random.Shared.Next(Summaries.Length)]
            });
            return forecasts;
        });
    }
}
