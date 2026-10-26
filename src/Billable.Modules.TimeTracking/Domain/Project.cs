namespace Billable.Modules.TimeTracking.Domain;

public sealed class Project : Entity
{
    private Project()
    {
    }

    public Guid ClientId { get; private set; }

    public string Name { get; private set; } = null!;

    public bool IsArchived { get; private set; }

    public static Project Create(Guid clientId, string name) =>
        new() { Id = Guid.CreateVersion7(), ClientId = clientId, Name = name };

    public Result Archive()
    {
        if (IsArchived)
        {
            return TimeTrackingErrors.ProjectArchived(Id);
        }

        IsArchived = true;
        return Result.Success();
    }
}
