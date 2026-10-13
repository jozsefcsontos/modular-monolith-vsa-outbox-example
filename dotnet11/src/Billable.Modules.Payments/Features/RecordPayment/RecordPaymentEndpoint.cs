using Billable.Modules.Payments.Domain;
using Billable.Modules.Payments.Features.Shared;

namespace Billable.Modules.Payments.Features.RecordPayment;

internal sealed record RecordPaymentRequest(Guid InvoiceId, decimal Amount, string Currency, DateOnly ReceivedOn, string Reference);

internal sealed class RecordPaymentValidator : AbstractValidator<RecordPaymentRequest>
{
    public RecordPaymentValidator()
    {
        RuleFor(x => x.InvoiceId).NotEmpty();
        RuleFor(x => x.Amount).GreaterThan(0);
        RuleFor(x => x.Currency).NotEmpty().Length(3);
        RuleFor(x => x.Reference).NotEmpty().MaximumLength(100);
    }
}

internal sealed class RecordPaymentEndpoint : IApiEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost(PaymentRoutes.Base, async Task<IResult> (
                RecordPaymentRequest request,
                IValidator<RecordPaymentRequest> validator,
                RecordPaymentHandler handler,
                CancellationToken ct) =>
            {
                if (await validator.ValidateRequestAsync(request, ct) is { } invalid)
                {
                    return invalid;
                }

                var result = await handler.HandleAsync(request, ct);
                return result switch
                {
                    PaymentResponse payment => TypedResults.Created($"{PaymentRoutes.Base}/{payment.Id}", payment),
                    InvoiceNotFound error => ApiProblems.NotFound(error),
                    InvoiceNotPayable error => ApiProblems.Conflict(error),
                    CurrencyMismatch error => ApiProblems.Conflict(error),
                    Overpayment error => ApiProblems.Conflict(error),
                };
            })
            .WithName("RecordPayment")
            .WithTags(PaymentRoutes.Tag)
            .Produces<PaymentResponse>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
}
