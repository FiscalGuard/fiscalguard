using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace FiscalGuard.Infrastructure;

public sealed class FiscalGuardDbContextFactory : IDesignTimeDbContextFactory<FiscalGuardDbContext>
{
    public FiscalGuardDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException("Defina ConnectionStrings__DefaultConnection para executar ferramentas de migration.");
        }

        var options = new DbContextOptionsBuilder<FiscalGuardDbContext>()
            .UseNpgsql(connectionString)
            .Options;
        return new FiscalGuardDbContext(options);
    }
}
