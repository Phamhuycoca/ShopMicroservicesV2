using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Ordering.Domain;
using Ordering.Application;
using Shop.Contracts;
namespace Ordering.Infrastructure;

public sealed class OutboxMessage
{
    private OutboxMessage() { }
    public OutboxMessage(OrderEvent e)
    {
        Id = e.EventId; Type = e.Type; Payload = JsonSerializer.Serialize(e); CreatedUtc = e.OccurredUtc;
    }
    public Guid Id { get; private set; }
    public string Type { get; private set; } = "";
    public string Payload { get; private set; } = "";
    public DateTime CreatedUtc { get; private set; }
    public DateTime? PublishedUtc { get; private set; }
    public void MarkPublished() => PublishedUtc = DateTime.UtcNow;
}
public sealed class OrderingDbContext(DbContextOptions<OrderingDbContext> options) : DbContext(options)
{
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OutboxMessage> Outbox => Set<OutboxMessage>();
    protected override void OnModelCreating(ModelBuilder b)
    {
        var order = b.Entity<Order>();
        order.HasKey(x => x.Id);
        order.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        order.Property(x => x.Version).IsConcurrencyToken();
        order.Property(x => x.Total).HasPrecision(18,0);
        order.HasIndex(x => new { x.CustomerId, x.CreatedUtc });
        order.HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Cascade);
        var line = b.Entity<OrderLine>();
        line.HasKey(x => x.Id); line.Property(x => x.ProductName).HasMaxLength(120);
        line.Property(x => x.UnitPrice).HasPrecision(18,0);
        line.HasIndex(x => new { x.OrderId, x.ProductId }).IsUnique();
        var outbox = b.Entity<OutboxMessage>();
        outbox.HasKey(x => x.Id); outbox.Property(x => x.Type).HasMaxLength(100);
        outbox.HasIndex(x => new { x.PublishedUtc, x.CreatedUtc });
    }
}
public sealed class OrderRepository(OrderingDbContext db) : IOrderRepository
{
    public async Task<OrderPage> ListAsync(Guid customerId, int page, int size, CancellationToken ct)
    {
        var q = db.Orders.AsNoTracking().Where(x => x.CustomerId == customerId);
        var total = await q.CountAsync(ct);
        var rows = await q.OrderByDescending(x => x.CreatedUtc).ThenBy(x => x.Id).Skip((page-1)*size).Take(size).Include(o => o.Lines).ToListAsync(ct);
        return new(page, size, total, rows.Select(OrderResponse.From).ToList());
    }
    public Task<Order?> FindAsync(Guid customerId, Guid id, CancellationToken ct) =>
        db.Orders.Include(o => o.Lines).SingleOrDefaultAsync(o => o.Id == id && o.CustomerId == customerId, ct);
    public async Task AddAsync(Order order, OrderEvent e, CancellationToken ct)
    {
        db.Orders.Add(order); db.Outbox.Add(new(e));
        await db.SaveChangesAsync(ct); // EF transaction commits order + event atomically.
    }
    public async Task SaveCancellationAsync(Order order, OrderEvent e, CancellationToken ct)
    {
        db.Outbox.Add(new(e));
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException ex) { throw new OrderConflictException(ex); }
    }
}
