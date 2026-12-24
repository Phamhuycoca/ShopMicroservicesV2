using System.Security.Claims;
using Ordering.Application;
using Ordering.Infrastructure;
using Shop.Security;
var builder = WebApplication.CreateBuilder(args);
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();
builder.Services.AddShopJwt(builder.Configuration);
builder.Services.AddOrderingData(builder.Configuration, builder.Environment);
builder.Services.AddScoped<OrderService>();
var app = builder.Build();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseAuthentication();
app.UseAuthorization();
app.MapOpenApi();
app.MapHealthChecks("/health/live", new() { Predicate = _ => false });
app.MapHealthChecks("/health/ready", new() { Predicate = r => r.Tags.Contains("ready") });
var routes = app.MapGroup("/api/orders").WithTags("Orders").RequireAuthorization(JwtSecurity.CustomerOnly);
routes.MapGet("", async Task<IResult> (ClaimsPrincipal user, OrderService orders, int? page, int? pageSize, CancellationToken ct) =>
{
    var p = page ?? 1; var s = pageSize ?? 20;
    if (p is < 1 or > 10000 || s is < 1 or > 100)
        return Results.ValidationProblem(new Dictionary<string,string[]> { ["pagination"] = ["page 1..10000; pageSize 1..100."] });
    return Results.Ok(await orders.ListAsync(user.UserId(), p, s, ct));
}).Produces<OrderPage>();
routes.MapGet("/{id:guid}", async Task<IResult> (Guid id, ClaimsPrincipal user, OrderService orders, CancellationToken ct) =>
{
    var order = await orders.GetAsync(user.UserId(), id, ct);
    return order is null ? Results.NotFound() : Results.Ok(order);
}).Produces<OrderResponse>();
routes.MapPost("", async Task<IResult> (PlaceOrderRequest request, ClaimsPrincipal user, OrderService orders, CancellationToken ct) =>
{
    var errors = request.Validate();
    if (errors.Count > 0) return Results.ValidationProblem(errors);
    try
    {
        var order = await orders.PlaceAsync(user.UserId(), request, ct);
        return Results.Created($"/api/orders/{order.Id}", order);
    }
    catch (ProductUnavailableException ex)
    { return Results.Problem(statusCode: 422, title: "Product unavailable", detail: ex.Message); }
    catch (CatalogUnavailableException)
    { return Results.Problem(statusCode: 503, title: "Catalog unavailable"); }
}).Produces<OrderResponse>(201);
routes.MapPost("/{id:guid}/cancel", async Task<IResult> (Guid id, ClaimsPrincipal user, OrderService orders, CancellationToken ct) =>
{
    try
    {
        var order = await orders.CancelAsync(user.UserId(), id, ct);
        return order is null ? Results.NotFound() : Results.Ok(order);
    }
    catch (OrderConflictException)
    { return Results.Problem(statusCode: 409, title: "Order changed; reload and retry."); }
}).Produces<OrderResponse>();
await app.Services.InitializeOrderingAsync();
app.Run();
