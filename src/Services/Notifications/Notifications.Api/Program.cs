using System.Security.Claims;
using Notifications.Application;
using Notifications.Infrastructure;
using Shop.Security;
var builder = WebApplication.CreateBuilder(args);
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();
builder.Services.AddShopJwt(builder.Configuration);
builder.Services.AddNotificationsData(builder.Configuration, builder.Environment);
builder.Services.AddScoped<NotificationService>();
var app = builder.Build();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseAuthentication();
app.UseAuthorization();
app.MapOpenApi();
app.MapHealthChecks("/health/live", new() { Predicate = _ => false });
app.MapHealthChecks("/health/ready", new() { Predicate = r => r.Tags.Contains("ready") });
app.MapGet("/api/notifications", async Task<IResult> (ClaimsPrincipal user, NotificationService notifications, int? page, int? pageSize, CancellationToken ct) =>
{
    var p = page ?? 1; var s = pageSize ?? 20;
    if (p is < 1 or > 10000 || s is < 1 or > 100)
        return Results.ValidationProblem(new Dictionary<string,string[]> { ["pagination"] = ["page 1..10000; pageSize 1..100."] });
    return Results.Ok(await notifications.ListAsync(user.UserId(), p, s, ct));
}).RequireAuthorization(JwtSecurity.CustomerOnly).Produces<IReadOnlyList<NotificationResponse>>();
await app.Services.InitializeNotificationsAsync();
app.Run();
