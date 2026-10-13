using Billable.Modules.Clients.Domain;
using Billable.Modules.Clients.Features.Shared;
using Billable.Modules.Clients.Infrastructure;

namespace Billable.Modules.Clients.Features.PutClientOnHold;

internal sealed record PutClientOnHoldRequest(string Reason);

internal sealed class PutClientOnHoldValidator : AbstractValidator<PutClientOnHoldRequest>
{
    public PutClientOnHoldValidator() => RuleFor(x => x.Reason).NotEmpty().MaximumLength(500);
}

internal sealed class PutClientOnHoldEndpoint : IApiEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost($"{ClientRoutes.ById}/hold", async Task<IResult> (
                Guid clientId,
                PutClientOnHoldRequest request,
                IValidator<PutClientOnHoldRequest> validator,
                PutClientOnHoldHandler handler,
                CancellationToken ct) =>
            {
                if (await validator.ValidateRequestAsync(request, ct) is { } invalid)
                {
                    return invalid;
                }

                var result = await handler.HandleAsync(clientId, request.Reason, ct);
                return result switch
                {
                    Success => TypedResults.NoContent(),
                    ClientNotFound error => ApiProblems.NotFound(error),
                    ClientAlreadyOnHold error => ApiProblems.Conflict(error),
                };
            })
            .WithName("PutClientOnHold")
            .WithTags(ClientRoutes.Tag)
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
}

internal union PutClientOnHoldResult(Success, ClientNotFound, ClientAlreadyOnHold);

/// <summary>Thin orchestration: load, call domain behaviour, save.</summary>
internal sealed class PutClientOnHoldHandler(ClientsDbContext db) : IHandler
{
    public async Task<PutClientOnHoldResult> HandleAsync(Guid clientId, string reason, CancellationToken ct)
    {
        var client = await db.Clients.FindAsync([clientId], ct);
        if (client is null)
        {
            return new ClientNotFound(clientId);
        }

        if (client.PutOnHold(reason) is { } rejected)
        {
            return rejected;
        }

        await db.SaveChangesAsync(ct);
        return new Success();
    }
}
