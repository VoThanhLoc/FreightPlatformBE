using BuildingBlocks.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace BuildingBlocks.UnitTests.Infrastructure.Persistence;

// Test-only contexts standing in for future module contexts. They live in the test project, never in production code.

internal sealed class TestItem
{
    public Guid Id { get; set; }

    public string Name { get; set; } = string.Empty;
}

internal sealed class AlphaModuleDbContext(DbContextOptions<AlphaModuleDbContext> options) : ModuleDbContext(options)
{
    public DbSet<TestItem> Items => Set<TestItem>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.Entity<TestItem>().ToTable("TestItems");
    }
}

internal sealed class BetaModuleDbContext(DbContextOptions<BetaModuleDbContext> options) : ModuleDbContext(options)
{
    public DbSet<TestItem> Items => Set<TestItem>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.Entity<TestItem>().ToTable("TestItems");
    }
}
