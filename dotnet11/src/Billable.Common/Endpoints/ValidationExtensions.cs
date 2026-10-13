using FluentValidation;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Billable.Common.Endpoints;

public static class ValidationExtensions
{
    /// <summary>
    /// Runs the slice's validator explicitly from the endpoint, before the handler is called.
    /// This replaces the old SlimMessageBus <c>ValidationInterceptor</c>.
    /// </summary>
    /// <returns>A 400 validation problem, or <see langword="null"/> when the request is valid.</returns>
    public static async Task<ValidationProblem?> ValidateRequestAsync<T>(
        this IValidator<T> validator, T request, CancellationToken cancellationToken)
    {
        var validation = await validator.ValidateAsync(request, cancellationToken);
        return validation.IsValid ? null : TypedResults.ValidationProblem(validation.ToDictionary());
    }
}
