using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Notifications.Domain;
using Notifications.Application;
using Npgsql;
namespace Notifications.Infrastructure;
public sealed class NotificationsDbContext(DbContextOptions<NotificationsDbContext> options) : DbContext(options)
{
    public DbSet<Notification> Notifications => Set<Notification>();
    protected override void OnModelCreating(ModelBuilder b)
    {
        var e = b.Entity<Notification>();
        e.HasKey(x => x.EventId);
        e.Property(x => x.Type).HasMaxLength(100);
        e.Property(x => x.Currency).HasMaxLength(3);
        e.Property(x => x.Total).HasPrecision(18,0);
        e.HasIndex(x => new { x.CustomerId, x.OccurredUtc });
    }
}
public sealed class NotificationRepository(NotificationsDbContext db) : INotificationRepository
{
    public async Task<bool> TryAddAsync(Notification n, CancellationToken ct)
    {
        db.Notifications.Add(n);
        try { await db.SaveChangesAsync(ct); return true; }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: "23505" } ||
            ex.InnerException is SqliteException { SqliteExtendedErrorCode: 1555 or 2067 })
        { db.Entry(n).State = EntityState.Detached; return false; }
    }
    public async Task<IReadOnlyList<NotificationResponse>> ListAsync(Guid customerId, int page, int size, CancellationToken ct)
        => await db.Notifications.AsNoTracking().Where(x => x.CustomerId == customerId)
            .OrderByDescending(x => x.OccurredUtc).ThenBy(x => x.EventId).Skip((page-1)*size).Take(size)
            .Select(x => new NotificationResponse(x.EventId,x.OrderId,x.Type,x.Total,x.Currency,x.OccurredUtc)).ToListAsync(ct);
}
