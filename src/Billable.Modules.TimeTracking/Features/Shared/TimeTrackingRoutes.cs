using System.Linq.Expressions;
using Billable.Modules.TimeTracking.Domain;

namespace Billable.Modules.TimeTracking.Features.Shared;

internal static class TimeTrackingRoutes
{
    public const string ProjectsTag = "Projects";
    public const string TimeEntriesTag = "Time entries";

    public const string Projects = "/projects";
    public const string ProjectById = "/projects/{projectId:guid}";
    public const string TimeEntries = "/time-entries";
    public const string TimeEntryById = "/time-entries/{timeEntryId:guid}";
}

internal sealed record ProjectResponse(Guid Id, Guid ClientId, string Name, bool IsArchived);

internal sealed record TimeEntryResponse(
    Guid Id,
    Guid ProjectId,
    Guid ClientId,
    DateOnly Date,
    decimal Hours,
    string Description,
    bool IsBillable,
    Guid? InvoiceId,
    DateTimeOffset? ReservedUntil);

internal static class ProjectMappings
{
    /// <summary>
    /// The only place the Project field list is written. Read slices use it in SQL
    /// (<c>.Select(ProjectMappings.Projection)</c>); <c>ToResponse()</c> runs the same expression in memory.
    /// </summary>
    public static readonly Expression<Func<Project, ProjectResponse>> Projection =
        p => new ProjectResponse(p.Id, p.ClientId, p.Name, p.IsArchived);

    private static readonly Func<Project, ProjectResponse> Map = Projection.Compile();

    public static ProjectResponse ToResponse(this Project p) => Map(p);
}

internal static class TimeEntryMappings
{
    /// <summary>
    /// The only place the TimeEntry field list is written. Read slices use it in SQL
    /// (<c>.Select(TimeEntryMappings.Projection)</c>); <c>ToResponse()</c> runs the same expression in memory.
    /// </summary>
    public static readonly Expression<Func<TimeEntry, TimeEntryResponse>> Projection =
        e => new TimeEntryResponse(e.Id, e.ProjectId, e.ClientId, e.Date, e.Hours, e.Description, e.IsBillable, e.InvoiceId, e.ReservedUntil);

    private static readonly Func<TimeEntry, TimeEntryResponse> Map = Projection.Compile();

    public static TimeEntryResponse ToResponse(this TimeEntry e) => Map(e);
}
