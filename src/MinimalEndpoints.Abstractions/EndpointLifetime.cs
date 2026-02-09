namespace MinimalEndpoints.Abstractions;

public enum EndpointLifetime
{
    Unspecified = 0,
    Singleton = 1,
    Scoped = 2,
    Transient = 3
}
