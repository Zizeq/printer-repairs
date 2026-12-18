using System.Net.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PrinterRepair.Diagnostics.Application.Ports;
using PrinterRepair.Diagnostics.Application.Repositories;
using PrinterRepair.Diagnostics.Infrastructure.Acl;
using PrinterRepair.Diagnostics.Infrastructure.Persistence;

namespace PrinterRepair.Diagnostics.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var useInMemory = configuration.GetValue<bool>("Persistence:UseInMemoryDatabase");

        services.AddDbContext<DiagnosticsDbContext>(options =>
        {
            if (useInMemory)
            {
                var dbName = configuration["Persistence:InMemoryDatabaseName"] ?? "DiagnosticsLabDb";
                options.UseInMemoryDatabase(dbName);
            }
            else
            {
                var connectionString = configuration.GetConnectionString("DiagnosticsDb")
                    ?? throw new InvalidOperationException("Missing connection string 'DiagnosticsDb'.");

                options.UseSqlServer(connectionString, sqlOptions =>
                {
                    sqlOptions.MigrationsHistoryTable("__EFMigrationsHistory", "diagnostics");
                });
            }
        });

        services.AddScoped<IRepairTicketRepository, Repositories.RepairTicketRepository>();

        string? redisConnection = configuration.GetConnectionString("Redis");
        if (!string.IsNullOrWhiteSpace(redisConnection))
        {
            services.AddStackExchangeRedisCache(options =>
            {
                options.Configuration = redisConnection;
                options.InstanceName = "printerrepair:diagnostics:";
            });
        }
        else
        {
            services.AddDistributedMemoryCache();
        }

        services.AddSingleton<PartsSupplierTranslator>();
        services.AddSingleton(sp =>
        {
            var config = sp.GetRequiredService<IConfiguration>();
            var baseUrl = config["PartsSupplier:BaseUrl"] ?? "https://legacy-supplier.example.local/";
            var handler = new SocketsHttpHandler
            {
                PooledConnectionLifetime = TimeSpan.FromMinutes(2)
            };
            var httpClient = new HttpClient(handler)
            {
                BaseAddress = new Uri(baseUrl),
                Timeout = TimeSpan.FromSeconds(30)
            };
            return new HttpPartsSupplierAdapter(httpClient);
        });
        services.AddScoped<IPartsSupplierPort, LegacyPartsSupplierAcl>();

        return services;
    }

    public static async Task InitializeDatabaseAsync(this IServiceProvider serviceProvider)
    {
        await using var scope = serviceProvider.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<DiagnosticsDbContext>();

        await DiagnosticsDataSeeder.SeedAsync(context);
    }
}