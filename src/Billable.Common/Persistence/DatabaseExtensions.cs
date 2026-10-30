using Billable.Common.Events;
using Billable.Common.Outbox;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

namespace Billable.Common.Persistence;

public static class DatabaseExtensions
{
    /// <summary>Name of the Aspire database resource (see the AppHost).</summary>
    public const string ConnectionName = "billable";

    /// <summary>
    /// Registers a module's DbContext with its outbox. All modules share one PostgreSQL database,
    /// but each module owns its own schema, migrations history table and outbox table.
    /// The context's model must call <see cref="ModelBuilderExtensions.AddOutbox"/>.
    /// </summary>
    public static IHostApplicationBuilder AddModuleDbContext<TContext>(this IHostApplicationBuilder builder, string schema)
        where TContext : DbContext
    {
        builder.AddEventsAndOutbox();

        builder.Services.AddDbContext<TContext>((sp, options) => options
            .UseNpgsql(
                sp.GetRequiredService<IConfiguration>().GetConnectionString(ConnectionName),
                npgsql => npgsql
                    .MigrationsHistoryTable("__ef_migrations_history", schema)
                    .UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery))
            .UseSnakeCaseNamingConvention()
            .AddInterceptors(sp.GetRequiredService<DispatchDomainEventsInterceptor>()));

        // Adds Aspire health checks, retries, tracing and metrics on top of our registration.
        builder.EnrichNpgsqlDbContext<TContext>();

        builder.Services.AddSingleton(new ModuleDbContext(typeof(TContext)));

        // One outbox processor per module, and a health check that reports stuck or dead-lettered messages.
        builder.Services.AddHostedService<OutboxProcessor<TContext>>();
        builder.Services.AddHealthChecks().AddCheck<OutboxHealthCheck<TContext>>($"outbox-{schema}");

        return builder;
    }

    /// <summary>Applies pending migrations of every module. Intended for development.</summary>
    public static async Task ApplyModuleMigrationsAsync(this WebApplication app)
    {
        await using var scope = app.Services.CreateAsyncScope();

        foreach (var module in scope.ServiceProvider.GetServices<ModuleDbContext>())
        {
            var db = (DbContext)scope.ServiceProvider.GetRequiredService(module.ContextType);
            await db.Database.MigrateAsync();
        }
    }

    /// <summary>Services shared by every module: registered by the first <c>AddModuleDbContext</c> call.</summary>
    private static void AddEventsAndOutbox(this IHostApplicationBuilder builder)
    {
        if (builder.Services.Any(d => d.ServiceType == typeof(OutboxConsumers)))
        {
            return;
        }

        builder.Services.AddOptions<OutboxOptions>().BindConfiguration(OutboxOptions.SectionName);
        builder.Services.TryAddSingleton(TimeProvider.System);
        builder.Services.AddSingleton<OutboxConsumers>();
        builder.Services.AddSingleton<OutboxSignal>();
        builder.Services.AddScoped<OutboxWriter>();
        builder.Services.AddScoped<IEventPublisher, EventPublisher>();
        builder.Services.AddScoped<DispatchDomainEventsInterceptor>();

        builder.Services.AddOpenTelemetry()
            .WithTracing(tracing => tracing.AddSource(OutboxTelemetry.Name))
            .WithMetrics(metrics => metrics.AddMeter(OutboxTelemetry.Name));
    }

    private sealed record ModuleDbContext(Type ContextType);
}
