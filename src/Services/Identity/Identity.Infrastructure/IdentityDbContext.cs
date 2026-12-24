using Identity.Domain;
using Identity.Application;
using Microsoft.EntityFrameworkCore;
using Microsoft.Data.Sqlite;
using Npgsql;
namespace Identity.Infrastructure;
public sealed class IdentityDbContext(DbContextOptions<IdentityDbContext> options) : DbContext(options)
{
    public DbSet<Account> Accounts => Set<Account>();
    protected override void OnModelCreating(ModelBuilder b)
    {
        var e = b.Entity<Account>();
        e.HasKey(x => x.Id);
        e.Property(x => x.Email).HasMaxLength(254).IsRequired();
        e.Property(x => x.NormalizedEmail).HasMaxLength(254).IsRequired();
        e.HasIndex(x => x.NormalizedEmail).IsUnique();
        e.Property(x => x.Role).HasMaxLength(20).IsRequired();
        e.Property(x => x.PasswordHash).HasMaxLength(512).IsRequired();
    }
}
public sealed class AccountRepository(IdentityDbContext db) : IAccountRepository
{
    public Task<Account?> FindByEmailAsync(string email, CancellationToken ct) => db.Accounts.SingleOrDefaultAsync(x => x.NormalizedEmail == email, ct);
    public Task<Account?> FindByIdAsync(Guid id, CancellationToken ct) => db.Accounts.SingleOrDefaultAsync(x => x.Id == id, ct);
    public async Task<bool> TryAddAsync(Account account, CancellationToken ct)
    {
        db.Accounts.Add(account);
        try { await db.SaveChangesAsync(ct); return true; }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: "23505" } ||
            e.InnerException is SqliteException { SqliteExtendedErrorCode: 2067 })
        { db.Entry(account).State = EntityState.Detached; return false; }
    }
    public async Task SaveAsync(CancellationToken ct) => await db.SaveChangesAsync(ct);
}
