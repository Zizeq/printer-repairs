using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace PrinterRepair.BAH.Infrastructure.Persistence;

internal sealed class BahDbContextFactory : IDesignTimeDbContextFactory<BahDbContext>
{
    public BahDbContext CreateDbContext(string[] args)
    {
        var optionsBuilder = new DbContextOptionsBuilder<BahDbContext>();
        optionsBuilder.UseSqlServer(
            "Server=localhost,1433;Database=PrinterRepairBahDb;User Id=sa;Password=Strong_Passw0rd_2026!;TrustServerCertificate=True;Encrypt=False",
            sqlOptions => sqlOptions.MigrationsHistoryTable("__EFMigrationsHistory", "bah"));

        return new BahDbContext(optionsBuilder.Options);
    }
}
