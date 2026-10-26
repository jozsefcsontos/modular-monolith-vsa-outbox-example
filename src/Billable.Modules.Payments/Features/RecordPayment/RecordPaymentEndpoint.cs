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
        app.MapPost(PaymentRoutes.Base, async (
                RecordPaymentRequest request,
                IValidator<RecordPaymentRequest> validator,
                RecordPaymentHandler handler,
                CancellationToken ct) =>
            {
                var validation = await validator.ValidateRequestAsync(request, ct);
                if (!validation.IsSuccess)
                {
                    return validation.ToMinimalApiResult();
                }

                return (await handler.HandleAsync(request, ct)).ToMinimalApiResult();
            })
            .WithName("RecordPayment")
            .WithTags(PaymentRoutes.Tag)
            .Produces<PaymentResponse>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
}
