using Billable.Common.Domain;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Billable.Common.Endpoints;

/// <summary>
/// Turns an <see cref="Error"/> into a ProblemDetails response. The endpoint picks the status code
/// per union case (HTTP is the endpoint's concern, not the domain's); this only builds the body.
/// </summary>
public static class ApiProblems
{
    public static ProblemHttpResult BadRequest(Error error) => Problem(error, StatusCodes.Status400BadRequest);

    public static ProblemHttpResult NotFound(Error error) => Problem(error, StatusCodes.Status404NotFound);

    public static ProblemHttpResult Conflict(Error error) => Problem(error, StatusCodes.Status409Conflict);

    private static ProblemHttpResult Problem(Error error, int statusCode) =>
        TypedResults.Problem(
            detail: error.Message,
            statusCode: statusCode,
            extensions: new Dictionary<string, object?> { ["code"] = error.Code });
}
