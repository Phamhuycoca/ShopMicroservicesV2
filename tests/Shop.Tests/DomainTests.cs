using Catalog.Domain;
using Catalog.Application;
using Ordering.Domain;
using Ordering.Application;
using Xunit;
namespace Shop.Tests;
public sealed class DomainTests
{
    [Fact] public void Product_normalizes_name()
    {
        var product = new Product("  Mouse  ", "  ", 350000m);
        Assert.Equal("Mouse", product.Name); Assert.Null(product.Description);
    }
    [Theory] [InlineData(0)] [InlineData(-5)] [InlineData(1.5)]
    public void Product_rejects_bad_price(double price) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new Product("Mouse", null, (decimal)price));
    [Fact] public void Order_snapshots_prices_and_cancels_once()
    {
        var customer = Guid.NewGuid();
        var order = Order.Place(customer,[new(Guid.NewGuid(),"Keyboard",890000m,2),new(Guid.NewGuid(),"Mouse",350000m,1)]);
        Assert.Equal(customer,order.CustomerId); Assert.Equal(2130000m,order.Total);
        Assert.True(order.Cancel()); Assert.False(order.Cancel());
        Assert.Equal(OrderStatus.Cancelled,order.Status); Assert.Equal(2,order.Version);
    }
    [Fact] public void Order_rejects_duplicate_products()
    {
        var id = Guid.NewGuid();
        Assert.Throws<ArgumentException>(() => Order.Place(Guid.NewGuid(),[new(id,"A",10m,1),new(id,"A",10m,2)]));
    }
    [Fact] public void Order_rejects_null_item() =>
        Assert.Contains("items",new PlaceOrderRequest([null]).Validate().Keys);
    [Fact] public void Product_request_collects_errors() =>
        Assert.Contains("price",new ProductRequest("A",null,0m).Validate().Keys);
}
