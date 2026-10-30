using Billable.Common.Domain;
using Billable.Common.Outbox;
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

    /// <summary>Adds the module's <c>outbox_messages</c> table, in the module's default schema.</summary>
    public static ModelBuilder AddOutbox(this ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfiguration(new OutboxMessageConfiguration());
        return modelBuilder;
    }
}
