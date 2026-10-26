using Billable.Common.Domain;
using Microsoft.EntityFrameworkCore;

namespace Billable.Common.Persistence;

public static class ModelBuilderExtensions
{
    /// <summary>Domain events are transient; they are never persisted.</summary>
    public static ModelBuilder IgnoreDomainEvents(this ModelBuilder modelBuilder)
    {
        var aggregates = modelBuilder.Model.GetEntityTypes()
            .Where(t => t.BaseType is null && typeof(Entity).IsAssignableFrom(t.ClrType))
            .Select(t => t.ClrType)
            .ToList();

        foreach (var type in aggregates)
        {
            modelBuilder.Entity(type).Ignore(nameof(Entity.DomainEvents));
        }

        return modelBuilder;
    }
}
