using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace ReleaseScout.Intranet.Data;

/// <summary>Nur für <c>dotnet ef migrations</c>.</summary>
internal sealed class DesignTimeFactory : IDesignTimeDbContextFactory<ScoutDb>
{
    public ScoutDb CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<ScoutDb>().UseSqlite("Data Source=design.db").Options);
}
