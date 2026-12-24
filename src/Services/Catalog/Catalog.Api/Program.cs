using Catalog.Application;
using Catalog.Infrastructure;
using Shop.Security;
var builder = WebApplication.CreateBuilder(args);
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();
builder.Services.AddShopJwt(builder.Configuration);
builder.Services.AddCatalogData(builder.Configuration, builder.Environment);
builder.Services.AddScoped<ProductService>();
var app = builder.Build();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseAuthentication();
app.UseAuthorization();
app.MapHealthChecks("/health/live", new() { Predicate = _ => false });
app.MapHealthChecks("/health/ready", new() { Predicate = r => r.Tags.Contains("ready") });
app.MapOpenApi();
var routes = app.MapGroup("/api/catalog/products").WithTags("Products");
routes.MapGet("", async Task<IResult> (ProductService products, int? page, int? pageSize, bool? active, CancellationToken ct) =>
{
    var p = page ?? 1; var s = pageSize ?? 20;
    if (p is < 1 or > 10000 || s is < 1 or > 100)
        return Results.ValidationProblem(new Dictionary<string,string[]> { ["pagination"] = ["page 1..10000; pageSize 1..100."] });
    return Results.Ok(await products.ListAsync(p, s, active, ct));
}).Produces<ProductPage>();
routes.MapGet("/{id:guid}", async Task<IResult> (Guid id, bool? fresh, ProductService products, CancellationToken ct) =>
{
    var p = await products.GetAsync(id, fresh == true, ct);
    return p is null ? Results.NotFound() : Results.Ok(p);
}).Produces<ProductResponse>();
routes.MapPost("", async Task<IResult> (ProductRequest request, ProductService products, CancellationToken ct) =>
{
    var errors = request.Validate();
    if (errors.Count > 0) return Results.ValidationProblem(errors);
    var p = await products.CreateAsync(request, ct);
    return Results.Created($"/api/catalog/products/{p.Id}", p);
}).RequireAuthorization(JwtSecurity.AdminOnly).Produces<ProductResponse>(201);
routes.MapPut("/{id:guid}", async Task<IResult> (Guid id, ProductRequest request, ProductService products, CancellationToken ct) =>
{
    var errors = request.Validate();
    if (errors.Count > 0) return Results.ValidationProblem(errors);
    var p = await products.UpdateAsync(id, request, ct);
    return p is null ? Results.NotFound() : Results.Ok(p);
}).RequireAuthorization(JwtSecurity.AdminOnly).Produces<ProductResponse>();
routes.MapDelete("/{id:guid}", async Task<IResult> (Guid id, ProductService products, CancellationToken ct) =>
    await products.DeleteAsync(id, ct) ? Results.NoContent() : Results.NotFound())
    .RequireAuthorization(JwtSecurity.AdminOnly);
await app.Services.InitializeCatalogAsync();
app.Run();
