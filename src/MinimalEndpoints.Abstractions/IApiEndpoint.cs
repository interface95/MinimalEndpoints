using Microsoft.AspNetCore.Routing;

namespace MinimalEndpoints.Abstractions;

public interface IApiEndpoint
{
    void Register(IEndpointRouteBuilder routes);
}
