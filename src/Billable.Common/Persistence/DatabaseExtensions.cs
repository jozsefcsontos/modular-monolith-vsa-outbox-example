using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace Billable.Common.Persistence;

public static class DatabaseExtensions
{
    /// <summary>Name of the Aspire database resource (see the AppHost).</summary>
    public const string ConnectionName = "billable";

    /// <summary>
    /// Registers a module's DbContext. All modules share one PostgreSQL database,
    /// but each module owns its own schema and migrations history table.
    /// </summary>
    public static IHostApplicationBuilder AddModuleDbContext<TContext>(this IHostApplicationBuilder builder, string schema)
        where TContext : DbContext
    {
        builder.Services.TryAddScoped<PublishDomainEventsInterceptor>();

        builder.Services.AddDbContext<TContext>((sp, options) => options
            .UseNpgsql(
                sp.GetRequiredService<IConfiguration>().GetConnectionString(ConnectionName),
                npgsql => npgsql
                    .MigrationsHistoryTable("__ef_migrations_history", schema)
                    .UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery))
            .UseSnakeCaseNamingConvention()
            .AddInterceptors(sp.GetRequiredService<PublishDomainEventsInterceptor>()));

        // Adds Aspire health checks, retries, tracing and metrics on top of our registration.
        builder.EnrichNpgsqlDbContext<TContext>();

        builder.Services.AddSingleton(new ModuleDbContext(typeof(TContext)));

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

    private sealed record ModuleDbContext(Type ContextType);
}
