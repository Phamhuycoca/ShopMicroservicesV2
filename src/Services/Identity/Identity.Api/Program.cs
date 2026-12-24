using System.Security.Claims;
using System.Threading.RateLimiting;
using Identity.Application;
using Identity.Infrastructure;
using Shop.Security;
var builder = WebApplication.CreateBuilder(args);
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();
builder.Services.AddShopJwt(builder.Configuration);
builder.Services.AddIdentityData(builder.Configuration, builder.Environment);
builder.Services.AddScoped<IdentityService>();
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = 429;
    o.AddPolicy("credentials", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 30, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
});
var app = builder.Build();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
app.MapOpenApi();
app.MapHealthChecks("/health/live", new() { Predicate = _ => false });
app.MapHealthChecks("/health/ready", new() { Predicate = r => r.Tags.Contains("ready") });
var routes = app.MapGroup("/api/identity").WithTags("Identity");
routes.MapPost("/register", async Task<IResult> (Credentials request, IdentityService identity, CancellationToken ct) =>
{
    var errors = request.Validate();
    if (errors.Count > 0) return Results.ValidationProblem(errors);
    var account = await identity.RegisterAsync(request, ct);
    return account is null ? Results.Conflict(new { message = "Account could not be registered." }) :
        Results.Json(account, statusCode: 201);
}).RequireRateLimiting("credentials").Produces<AccountResponse>(201);
routes.MapPost("/login", async Task<IResult> (Credentials request, IdentityService identity, CancellationToken ct) =>
{
    if (request.Validate().Count > 0) return Results.Unauthorized();
    var token = await identity.LoginAsync(request, ct);
    return token is null ? Results.Unauthorized() : Results.Ok(token);
}).RequireRateLimiting("credentials").Produces<TokenResponse>();
routes.MapGet("/me", async Task<IResult> (ClaimsPrincipal user, IdentityService identity, CancellationToken ct) =>
{
    var account = await identity.MeAsync(user.UserId(), ct);
    return account is null ? Results.NotFound() : Results.Ok(account);
}).RequireAuthorization(JwtSecurity.SignedIn).Produces<AccountResponse>();
// Resolve issuer now so a missing/mismatched private key prevents startup.
_ = app.Services.GetRequiredService<ITokenIssuer>();
await app.Services.InitializeIdentityAsync();
app.Run();
