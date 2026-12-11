using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Volvo.Cli.Storage;

internal sealed class LocalDatabase(DbContextOptions<LocalDatabase> options) : DbContext(options)
{
    internal DbSet<Credential> Credentials => Set<Credential>();
    internal DbSet<Selection> Selections => Set<Selection>();
    internal DbSet<AccountState> AccountStates => Set<AccountState>();
    internal DbSet<KeyCleanup> KeyCleanups => Set<KeyCleanup>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<Credential>().Property(x => x.Id).ValueGeneratedNever();
        model.Entity<Selection>().Property(x => x.Id).ValueGeneratedNever();
        model.Entity<AccountState>().Property(x => x.Id).ValueGeneratedNever();
        model.Entity<KeyCleanup>().Property(x => x.Id).ValueGeneratedNever();
    }
}

internal sealed class Credential
{
    public int Id { get; set; } = 1;
    public Guid Identity { get; set; }
    public required byte[] Payload { get; set; }
    public KeyProvider KeyProvider { get; set; }
    public bool RefreshPending { get; set; }
}

internal enum KeyProvider
{
    Native,
    External,
    File,
}

internal sealed class AccountState
{
    public int Id { get; set; } = 1;
    public Guid Revision { get; set; }
}

internal sealed class Selection
{
    public int Id { get; set; } = 1;
    public required string Vin { get; set; }
}

internal sealed class KeyCleanup
{
    public int Id { get; set; } = 1;
    public KeyProvider KeyProvider { get; set; }
}

internal sealed class LocalDatabaseFactory : IDesignTimeDbContextFactory<LocalDatabase>
{
    public LocalDatabase CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<LocalDatabase>().UseSqlite("Data Source=volvo.db").Options);
}
