using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PrinterRepair.BAH.Application.Abstractions;
using PrinterRepair.BAH.Application.Ports;
using PrinterRepair.BAH.Application.Repositories;
using PrinterRepair.BAH.Infrastructure.Gateways;
using PrinterRepair.BAH.Infrastructure.Persistence;
using PrinterRepair.BAH.Infrastructure.Repositories;

namespace PrinterRepair.BAH.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddBahInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddDbContext<BahDbContext>((sp, options) =>
        {
            IConfiguration config = sp.GetRequiredService<IConfiguration>();
            string connectionString = config.GetConnectionString("BahDb")
                ?? throw new InvalidOperationException("Missing connection string 'BahDb'.");

            options.UseSqlServer(connectionString, sqlOptions =>
            {
                sqlOptions.MigrationsHistoryTable("__EFMigrationsHistory", "bah");
            });
        });

        string? redisConnection = configuration.GetConnectionString("Redis");
        if (!string.IsNullOrWhiteSpace(redisConnection))
        {
            services.AddStackExchangeRedisCache(options =>
            {
                options.Configuration = redisConnection;
                options.InstanceName = "printerrepair:bah:";
            });
        }
        else
        {
            services.AddDistributedMemoryCache();
        }

        services.AddScoped<IServiceInvoiceRepository, SqlServiceInvoiceRepository>();
        services.AddScoped<IIdempotencyStore, SqlIdempotencyStore>();
        services.AddScoped<IPaymentGatewayPort, SimulatedStripeGatewayAdapter>();

        return services;
    }

    public static async Task ApplyBahMigrationsAsync(this IServiceProvider services)
    {
        await using AsyncServiceScope scope = services.CreateAsyncScope();
        BahDbContext dbContext = scope.ServiceProvider.GetRequiredService<BahDbContext>();

        if (dbContext.Database.IsRelational())
        {
            await dbContext.Database.MigrateAsync();
        }
    }
}
