using Microsoft.AspNetCore.Http;
using MinimalEndpoints.Abstractions;

namespace SampleWebApi.Endpoints;

[RoutePrefix("/api/items")]
public class ItemEndpoints : ApiEndpointBase
{
    [HttpGet("")]
    public static IResult List() => Results.Ok(new[] { new { Id = 1, Name = "A" } });

    [HttpGet("{id:int}")]
    public static IResult Get(int id) => Results.Ok(new { Id = id, Name = "Sample" });

    [HttpPost("")]
    public static IResult Create() => Results.Created("/api/items/2", new { Id = 2 });
}
