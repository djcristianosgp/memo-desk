using MemoDesk.Infrastructure.Paths;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace MemoDesk.Infrastructure.Persistence;

public sealed class MemoDeskDbContextFactory : IDesignTimeDbContextFactory<MemoDeskDbContext>
{
    public MemoDeskDbContext CreateDbContext(string[] args)
    {
        var paths = new LocalAppPaths();
        var optionsBuilder = new DbContextOptionsBuilder<MemoDeskDbContext>();
        optionsBuilder.UseSqlite($"Data Source={paths.DatabaseFilePath}");
        return new MemoDeskDbContext(optionsBuilder.Options);
    }
}
