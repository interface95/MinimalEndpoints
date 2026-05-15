using Microsoft.AspNetCore.Routing;

namespace MinimalEndpoints.Abstractions;

public abstract class ApiEndpointBase : IApiEndpoint
{
    public virtual void Register(IEndpointRouteBuilder routes)
    {
    }
}
