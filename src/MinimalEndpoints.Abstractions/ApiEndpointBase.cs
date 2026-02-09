using Microsoft.AspNetCore.Routing;

namespace MinimalEndpoints.Abstractions;

public abstract class ApiEndpointBase : IApiEndpoint
{
    public abstract void Register(IEndpointRouteBuilder routes);
}
