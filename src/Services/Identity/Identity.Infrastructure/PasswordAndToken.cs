using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using Identity.Application;
using Identity.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Shop.Security;
namespace Identity.Infrastructure;

public sealed class IdentityPasswordService : IPasswordService
{
    private readonly PasswordHasher<Account> _hasher = new(Options.Create(new PasswordHasherOptions { IterationCount = 220_000 }));
    private readonly Account _dummy = new("nobody@example.invalid", "Customer");
    public IdentityPasswordService() => _dummy.SetPasswordHash(_hasher.HashPassword(_dummy, Convert.ToHexString(RandomNumberGenerator.GetBytes(32))));
    public string Hash(Account account, string password) => _hasher.HashPassword(account, password);
    public PasswordCheck Verify(Account account, string password) => _hasher.VerifyHashedPassword(account, account.PasswordHash, password) switch
    {
        PasswordVerificationResult.Success => PasswordCheck.Success,
        PasswordVerificationResult.SuccessRehashNeeded => PasswordCheck.Rehash,
        _ => PasswordCheck.Failed
    };
    public void VerifyUnknown(string password) => _ = Verify(_dummy, password);
}

public sealed class RsaTokenIssuer : ITokenIssuer
{
    private readonly SigningCredentials _credentials;
    private readonly string _issuer;
    private readonly string _audience;
    public RsaTokenIssuer(IConfiguration c)
    {
        var bytes = Convert.FromBase64String(c["Jwt:PrivateKey"] ?? throw new InvalidOperationException("Private signing key missing."));
        using var rsa = RSA.Create();
        rsa.ImportPkcs8PrivateKey(bytes, out var consumed);
        if (consumed != bytes.Length || rsa.KeySize < 2048)
            throw new InvalidOperationException("Invalid RSA private key.");
        if (!rsa.ExportSubjectPublicKeyInfo().SequenceEqual(Convert.FromBase64String(c["Jwt:PublicKey"]!)))
            throw new InvalidOperationException("JWT keypair does not match.");
        _credentials = new SigningCredentials(new RsaSecurityKey(rsa.ExportParameters(true)), SecurityAlgorithms.RsaSha256);
        _issuer = c["Jwt:Issuer"] ?? "shop-identity";
        _audience = c["Jwt:Audience"] ?? "shop-api";
    }
    public TokenResponse Issue(Account account)
    {
        var now = DateTime.UtcNow;
        var claims = new[]
        {
            new Claim("sub", account.Id.ToString()), new Claim("email", account.Email),
            new Claim("role", account.Role), new Claim("jti", Guid.NewGuid().ToString()),
            new Claim("iat", new DateTimeOffset(now).ToUnixTimeSeconds().ToString(), ClaimValueTypes.Integer64)
        };
        var jwt = new JwtSecurityToken(_issuer, _audience, claims, now, now.AddMinutes(15), _credentials);
        return new(new JwtSecurityTokenHandler().WriteToken(jwt), "Bearer", 900, AccountResponse.From(account));
    }
}
