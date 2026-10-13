using Ardalis.Result;
using Ardalis.Result.FluentValidation;
using FluentValidation;

namespace Billable.Common.Endpoints;

public static class ValidationExtensions
{
    /// <summary>
    /// Runs the slice's validator explicitly from the endpoint, before the handler is called.
    /// This replaces the old SlimMessageBus <c>ValidationInterceptor</c>.
    /// </summary>
    public static async Task<Result> ValidateRequestAsync<T>(
        this IValidator<T> validator, T request, CancellationToken cancellationToken)
    {
        var validation = await validator.ValidateAsync(request, cancellationToken);
        return validation.IsValid ? Result.Success() : Result.Invalid(validation.AsErrors());
    }
}
