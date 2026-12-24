using System.Net;
using System.Net.Http.Json;
using Ordering.Application;
using Ordering.Infrastructure;
using Xunit;
namespace Shop.Tests;
public sealed class CatalogClientTests
{
    [Fact] public async Task Client_requests_fresh_price()
    {
        var product = new CatalogProduct(Guid.NewGuid(),"Mouse",350000m,"VND",true);
        using var http = Client(new(HttpStatusCode.OK){Content=JsonContent.Create(product)});
        Assert.Equal(product,await new CatalogClient(http).GetProductAsync(product.Id,CancellationToken.None));
    }
    [Fact] public async Task Client_translates_outage()
    {
        using var http=Client(new(HttpStatusCode.ServiceUnavailable));
        await Assert.ThrowsAsync<CatalogUnavailableException>(()=>new CatalogClient(http).GetProductAsync(Guid.NewGuid(),CancellationToken.None));
    }
    private static HttpClient Client(HttpResponseMessage r) => new(new Handler(r)){BaseAddress=new Uri("http://catalog.test/")};
    private sealed class Handler(HttpResponseMessage r):HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
        {
            Assert.Equal("?fresh=true",request.RequestUri!.Query);
            return Task.FromResult(r);
        }
    }
}
