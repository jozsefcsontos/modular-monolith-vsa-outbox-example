using Microsoft.AspNetCore.Routing;

namespace Billable.Common.Endpoints;

/// <summary>Marker for a slice's Minimal API endpoint. Discovered by assembly scanning.</summary>
public interface IApiEndpoint
{
    void MapEndpoint(IEndpointRouteBuilder app);
}

/// <summary>Marker for a slice's handler. Registered as a scoped service by assembly scanning.</summary>
public interface IHandler;
