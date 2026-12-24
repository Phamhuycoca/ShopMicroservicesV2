using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace Shop.Security;

public static class JwtSecurity
{
    public const string Admin = "Admin";
    public const string Customer = "Customer";
    public const string SignedIn = "SignedIn";
    public const string AdminOnly = "AdminOnly";
    public const string CustomerOnly = "CustomerOnly";

    public static RsaSecurityKey ReadPublicKey(IConfiguration c)
    {
        var bytes = Convert.FromBase64String(c["Jwt:PublicKey"] ??
            throw new InvalidOperationException("Jwt:PublicKey is missing. Run scripts/init-dev.ps1."));
        using var rsa = RSA.Create();
        rsa.ImportSubjectPublicKeyInfo(bytes, out var consumed);
        if (consumed != bytes.Length || rsa.KeySize < 2048)
            throw new InvalidOperationException("Invalid RSA public key.");
        return new RsaSecurityKey(rsa.ExportParameters(false));
    }

    public static IServiceCollection AddShopJwt(this IServiceCollection services, IConfiguration c)
    {
        var key = ReadPublicKey(c);
        var issuer = c["Jwt:Issuer"] ?? "shop-identity";
        var audience = c["Jwt:Audience"] ?? "shop-api";
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.MapInboundClaims = false;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true, ValidIssuer = issuer,
                    ValidateAudience = true, ValidAudience = audience,
                    ValidateIssuerSigningKey = true, IssuerSigningKey = key,
                    RequireSignedTokens = true, RequireExpirationTime = true,
                    ValidateLifetime = true, ClockSkew = TimeSpan.FromSeconds(30),
                    ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
                    NameClaimType = "sub", RoleClaimType = "role"
                };
            });
        services.AddAuthorization(options =>
        {
            options.AddPolicy(SignedIn, p => p.RequireAuthenticatedUser().RequireAssertion(ValidSubject));
            options.AddPolicy(AdminOnly, p => p.RequireAuthenticatedUser().RequireRole(Admin).RequireAssertion(ValidSubject));
            options.AddPolicy(CustomerOnly, p => p.RequireAuthenticatedUser().RequireRole(Customer).RequireAssertion(ValidSubject));
        });
        return services;
    }

    private static bool ValidSubject(AuthorizationHandlerContext c) =>
        Guid.TryParse(c.User.FindFirstValue("sub"), out var id) && id != Guid.Empty;
    public static Guid UserId(this ClaimsPrincipal principal) =>
        Guid.Parse(principal.FindFirstValue("sub")!);
}
