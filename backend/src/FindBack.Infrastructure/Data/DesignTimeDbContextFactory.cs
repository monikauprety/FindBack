using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace FindBack.Infrastructure.Data;

/// <summary>Used only by `dotnet ef` to create migrations; no database connection is opened.</summary>
public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<FindBackDbContext>
{
    public FindBackDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<FindBackDbContext>()
            .UseSqlServer("Server=(design-time);Database=FindBack;Trusted_Connection=True;TrustServerCertificate=True")
            .Options;
        return new FindBackDbContext(options);
    }
}
