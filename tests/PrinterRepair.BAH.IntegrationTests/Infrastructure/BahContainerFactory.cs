using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using PrinterRepair.BAH.Infrastructure;
using Testcontainers.MsSql;
using Testcontainers.Redis;

namespace PrinterRepair.BAH.IntegrationTests.Infrastructure;

public sealed class BahContainerFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly MsSqlContainer _msSqlContainer = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest")
        .Build();

    private readonly RedisContainer _redisContainer = new RedisBuilder("redis:7-alpine")
        .Build();

    public async Task InitializeAsync()
    {
        await Task.WhenAll(
            _msSqlContainer.StartAsync(),
            _redisContainer.StartAsync());

        await Services.ApplyBahMigrationsAsync();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");

        string bahDbConn = _msSqlContainer.GetConnectionString()
            .Replace("Database=master", "Database=PrinterRepairBahDb", StringComparison.OrdinalIgnoreCase);

        builder.UseSetting("ConnectionStrings:BahDb", bahDbConn);
        builder.UseSetting("ConnectionStrings:Redis", _redisContainer.GetConnectionString());
    }

    public new async Task DisposeAsync()
    {
        await base.DisposeAsync();
        await Task.WhenAll(
            _msSqlContainer.DisposeAsync().AsTask(),
            _redisContainer.DisposeAsync().AsTask());
    }
}

[CollectionDefinition(Name)]
public sealed class BahIntegrationCollection : ICollectionFixture<BahContainerFactory>
{
    public const string Name = "BahIntegration";
}
