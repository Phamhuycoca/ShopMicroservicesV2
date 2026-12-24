using Gateway.Api.Infrastructure;
using Shop.Security;
var builder = WebApplication.CreateBuilder(args);
builder.Services.AddProblemDetails();
builder.Services.AddShopJwt(builder.Configuration);
builder.Services.AddReverseProxy().LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"));
builder.Services.AddHttpClient("readiness", c => c.Timeout = TimeSpan.FromSeconds(3));
builder.Services.AddHealthChecks().AddCheck<DownstreamHealthCheck>("downstream", tags: ["ready"]);
var app = builder.Build();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseAuthentication();
app.UseAuthorization();
app.MapGet("/", () => Results.Ok(new
{
    service = "Gateway.Api",
    auth = "/api/identity/login",
    catalog = "/api/catalog/products",
    orders = "/api/orders",
    notifications = "/api/notifications",
    documentation = new[] { "/openapi/identity.json", "/openapi/catalog.json", "/openapi/ordering.json", "/openapi/notifications.json" },
    readiness = "/health/ready"
}));
app.MapHealthChecks("/health/live", new() { Predicate = _ => false });
app.MapHealthChecks("/health/ready", new() { Predicate = r => r.Tags.Contains("ready") });
app.MapReverseProxy();
app.Run();
