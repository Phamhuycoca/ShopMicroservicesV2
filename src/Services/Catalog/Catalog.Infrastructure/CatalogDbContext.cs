using Catalog.Domain;
using Catalog.Application;
using Microsoft.EntityFrameworkCore;
namespace Catalog.Infrastructure;
public sealed class CatalogDbContext(DbContextOptions<CatalogDbContext> options) : DbContext(options)
{
    public DbSet<Product> Products => Set<Product>();
    protected override void OnModelCreating(ModelBuilder b)
    {
        var e = b.Entity<Product>();
        e.HasKey(p => p.Id);
        e.Property(p => p.Name).HasMaxLength(120).IsRequired();
        e.Property(p => p.Description).HasMaxLength(1000);
        e.Property(p => p.Price).HasPrecision(18, 0);
        e.HasIndex(p => p.Name);
    }
}
public sealed class ProductRepository(CatalogDbContext db) : IProductRepository
{
    public async Task<ProductPage> ListAsync(int page, int size, bool? active, CancellationToken ct)
    {
        var q = db.Products.AsNoTracking();
        if (active.HasValue) q = q.Where(x => x.IsActive == active.Value);
        var total = await q.CountAsync(ct);
        var rows = await q.OrderBy(x => x.Name).ThenBy(x => x.Id).Skip((page-1)*size).Take(size).ToListAsync(ct);
        return new(page, size, total, rows.Select(ProductResponse.From).ToList());
    }
    public Task<Product?> GetAsync(Guid id, CancellationToken ct) => db.Products.SingleOrDefaultAsync(p => p.Id == id, ct);
    public async Task AddAsync(Product p, CancellationToken ct) { db.Products.Add(p); await db.SaveChangesAsync(ct); }
    public async Task SaveAsync(CancellationToken ct) => await db.SaveChangesAsync(ct);
    public async Task DeleteAsync(Product p, CancellationToken ct) { db.Products.Remove(p); await db.SaveChangesAsync(ct); }
}
