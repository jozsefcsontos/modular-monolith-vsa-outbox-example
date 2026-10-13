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
        app.MapPost($"{ClientRoutes.ById}/hold", async (
                Guid clientId,
                PutClientOnHoldRequest request,
                IValidator<PutClientOnHoldRequest> validator,
                PutClientOnHoldHandler handler,
                CancellationToken ct) =>
            {
                var validation = await validator.ValidateRequestAsync(request, ct);
                if (!validation.IsSuccess)
                {
                    return validation.ToMinimalApiResult();
                }

                return (await handler.HandleAsync(clientId, request.Reason, ct)).ToMinimalApiResult();
            })
            .WithName("PutClientOnHold")
            .WithTags(ClientRoutes.Tag)
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
}

/// <summary>Thin orchestration: load, call domain behaviour, save.</summary>
internal sealed class PutClientOnHoldHandler(ClientsDbContext db) : IHandler
{
    public async Task<Result> HandleAsync(Guid clientId, string reason, CancellationToken ct)
    {
        var client = await db.Clients.FindAsync([clientId], ct);
        if (client is null)
        {
            return ClientErrors.NotFound(clientId);
        }

        var result = client.PutOnHold(reason);
        if (!result.IsSuccess)
        {
            return result;
        }

        await db.SaveChangesAsync(ct);
        return Result.NoContent();
    }
}
