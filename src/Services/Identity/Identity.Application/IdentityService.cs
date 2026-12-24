using System.ComponentModel.DataAnnotations;
using Identity.Domain;
namespace Identity.Application;

public sealed record Credentials(string? Email, string? Password)
{
    public Dictionary<string, string[]> Validate()
    {
        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(Email) || Email.Trim().Length > 254 || !new EmailAddressAttribute().IsValid(Email.Trim()))
            errors["email"] = ["A valid email is required."];
        if (Password is null || Password.Length is < 12 or > 128)
            errors["password"] = ["Password must contain 12 to 128 characters."];
        return errors;
    }
}
public sealed record AccountResponse(Guid Id, string Email, string Role)
{
    public static AccountResponse From(Account a) => new(a.Id, a.Email, a.Role);
}
public sealed record TokenResponse(string AccessToken, string TokenType, int ExpiresIn, AccountResponse User);
public interface IAccountRepository
{
    Task<Account?> FindByEmailAsync(string normalizedEmail, CancellationToken ct);
    Task<Account?> FindByIdAsync(Guid id, CancellationToken ct);
    Task<bool> TryAddAsync(Account account, CancellationToken ct);
    Task SaveAsync(CancellationToken ct);
}
public enum PasswordCheck { Failed, Success, Rehash }
public interface IPasswordService
{
    string Hash(Account account, string password);
    PasswordCheck Verify(Account account, string password);
    void VerifyUnknown(string password);
}
public interface ITokenIssuer { TokenResponse Issue(Account account); }

public sealed class IdentityService(IAccountRepository accounts, IPasswordService passwords, ITokenIssuer tokens)
{
    public async Task<AccountResponse?> RegisterAsync(Credentials request, CancellationToken ct)
    {
        var account = new Account(request.Email!, "Customer"); // Role cannot be supplied by a caller.
        account.SetPasswordHash(passwords.Hash(account, request.Password!));
        return await accounts.TryAddAsync(account, ct) ? AccountResponse.From(account) : null;
    }
    public async Task<TokenResponse?> LoginAsync(Credentials request, CancellationToken ct)
    {
        var account = await accounts.FindByEmailAsync(Account.Normalize(request.Email!), ct);
        if (account is null) { passwords.VerifyUnknown(request.Password!); return null; }
        var result = passwords.Verify(account, request.Password!);
        if (result == PasswordCheck.Failed) return null;
        if (result == PasswordCheck.Rehash)
        {
            account.SetPasswordHash(passwords.Hash(account, request.Password!));
            await accounts.SaveAsync(ct);
        }
        return tokens.Issue(account);
    }
    public async Task<AccountResponse?> MeAsync(Guid id, CancellationToken ct)
    {
        var account = await accounts.FindByIdAsync(id, ct);
        return account is null ? null : AccountResponse.From(account);
    }
}
