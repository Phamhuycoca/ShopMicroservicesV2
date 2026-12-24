using System.IdentityModel.Tokens.Jwt;
using System.Security.Cryptography;
using Catalog.Application;
using Catalog.Domain;
using Identity.Domain;
using Identity.Infrastructure;
using Identity.Application;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;
using Notifications.Domain;
using Notifications.Infrastructure;
using Ordering.Domain;
using Ordering.Infrastructure;
using Shop.Contracts;
using Shop.Security;
using Xunit;
namespace Shop.Tests;
public sealed class IntegrationTests
{
    [Fact] public async Task Order_and_outbox_are_persisted_together_and_scoped_by_owner()
    {
        await using var connection=new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options=new DbContextOptionsBuilder<OrderingDbContext>().UseSqlite(connection).Options;
        await using var db=new OrderingDbContext(options);
        await db.Database.EnsureCreatedAsync();
        var owner=Guid.NewGuid();
        var order=Order.Place(owner,[new(Guid.NewGuid(),"Test",100m,2)]);
        var e=new OrderEvent(Guid.NewGuid(),OrderEvent.Placed,order.Id,owner,order.Total,"VND",DateTime.UtcNow);
        var repo=new OrderRepository(db);
        await repo.AddAsync(order,e,CancellationToken.None);
        Assert.Equal(1,await db.Orders.CountAsync());
        Assert.Equal(1,await db.Outbox.CountAsync());
        Assert.Null(await repo.FindAsync(Guid.NewGuid(),order.Id,CancellationToken.None));
        Assert.NotNull(await repo.FindAsync(owner,order.Id,CancellationToken.None));
    }
    [Fact] public async Task Duplicate_notification_is_recognized_by_persistent_inbox_key()
    {
        await using var connection=new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options=new DbContextOptionsBuilder<NotificationsDbContext>().UseSqlite(connection).Options;
        var eventId=Guid.NewGuid();var owner=Guid.NewGuid();var order=Guid.NewGuid();
        Notification Make()=>new(eventId,owner,order,OrderEvent.Placed,10m,"VND",DateTime.UtcNow);
        await using (var db=new NotificationsDbContext(options))
        {
            await db.Database.EnsureCreatedAsync();
            Assert.True(await new NotificationRepository(db).TryAddAsync(Make(),CancellationToken.None));
        }
        await using (var db=new NotificationsDbContext(options))
        {
            Assert.False(await new NotificationRepository(db).TryAddAsync(Make(),CancellationToken.None));
            Assert.Equal(1,await db.Notifications.CountAsync());
        }
    }
    [Fact] public void Password_hash_is_not_plaintext_and_verifies()
    {
        var account=new Account("a@example.com","Customer");
        var passwords=new IdentityPasswordService();
        account.SetPasswordHash(passwords.Hash(account,"long-development-password"));
        Assert.NotEqual("long-development-password",account.PasswordHash);
        Assert.Equal(PasswordCheck.Success,passwords.Verify(account,"long-development-password"));
        Assert.Equal(PasswordCheck.Failed,passwords.Verify(account,"wrong"));
    }
    [Fact] public void Jwt_has_valid_signature_and_claims()
    {
        using var rsa=RSA.Create(2048);
        var configuration=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>
        {
            ["Jwt:PrivateKey"]=Convert.ToBase64String(rsa.ExportPkcs8PrivateKey()),
            ["Jwt:PublicKey"]=Convert.ToBase64String(rsa.ExportSubjectPublicKeyInfo())
        }).Build();
        var account=new Account("a@example.com","Customer");
        var token=new RsaTokenIssuer(configuration).Issue(account);
        var p=new TokenValidationParameters
        {
            ValidateIssuer=true,ValidIssuer="shop-identity",ValidateAudience=true,ValidAudience="shop-api",
            ValidateLifetime=true,ValidateIssuerSigningKey=true,IssuerSigningKey=JwtSecurity.ReadPublicKey(configuration),
            ValidAlgorithms=[SecurityAlgorithms.RsaSha256],RoleClaimType="role"
        };
        var handler=new JwtSecurityTokenHandler{MapInboundClaims=false};
        var user=handler.ValidateToken(token.AccessToken,p,out _);
        Assert.Equal(account.Id.ToString(),user.FindFirst("sub")!.Value);
        Assert.True(user.IsInRole("Customer"));Assert.False(user.IsInRole("Admin"));
        p.ValidAudience="wrong";
        Assert.Throws<SecurityTokenInvalidAudienceException>(()=>handler.ValidateToken(token.AccessToken,p,out _));
    }
    [Fact] public async Task Cache_hit_and_fresh_read_and_invalidation()
    {
        var repo=new FakeRepo();var cache=new FakeCache();var service=new ProductService(repo,cache);
        var id=repo.Product.Id;
        var first=await service.GetAsync(id,false,CancellationToken.None);
        Assert.Equal(1,repo.Reads);
        Assert.Equal(first,await service.GetAsync(id,false,CancellationToken.None));
        Assert.Equal(1,repo.Reads);
        await service.GetAsync(id,true,CancellationToken.None);Assert.Equal(2,repo.Reads);
        await service.UpdateAsync(id,new ProductRequest("Updated",null,200m),CancellationToken.None);
        Assert.Null(cache.Cached);
        Assert.Equal(200m,(await service.GetAsync(id,false,CancellationToken.None))!.Price);
    }
    private sealed class FakeRepo:IProductRepository
    {
        public Product Product {get;}=new("Test",null,100m);
        public int Reads {get;private set;}
        public Task<Product?> GetAsync(Guid id,CancellationToken ct){Reads++;return Task.FromResult<Product?>(Product);}
        public Task<ProductPage> ListAsync(int p,int s,bool? a,CancellationToken ct)=>throw new NotImplementedException();
        public Task AddAsync(Product p,CancellationToken ct)=>Task.CompletedTask;
        public Task SaveAsync(CancellationToken ct)=>Task.CompletedTask;
        public Task DeleteAsync(Product p,CancellationToken ct)=>Task.CompletedTask;
    }
    private sealed class FakeCache:IProductCache
    {
        public ProductResponse? Cached {get;private set;}
        public Task<ProductResponse?> GetAsync(Guid id,CancellationToken ct)=>Task.FromResult(Cached);
        public Task PutAsync(ProductResponse product,CancellationToken ct){Cached=product;return Task.CompletedTask;}
        public Task InvalidateAsync(Guid id,CancellationToken ct){Cached=null;return Task.CompletedTask;}
    }
}
