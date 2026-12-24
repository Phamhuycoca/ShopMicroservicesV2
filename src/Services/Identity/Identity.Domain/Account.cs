namespace Identity.Domain;
public sealed class Account
{
    private Account() { }
    public Account(string email, string role)
    {
        Id = Guid.NewGuid();
        Email = email.Trim();
        NormalizedEmail = Normalize(Email);
        Role = role is "Customer" or "Admin" ? role : throw new ArgumentException("Invalid role.");
    }
    public Guid Id { get; private set; }
    public string Email { get; private set; } = "";
    public string NormalizedEmail { get; private set; } = "";
    public string Role { get; private set; } = "";
    public string PasswordHash { get; private set; } = "";
    public void SetPasswordHash(string hash) => PasswordHash = hash;
    public static string Normalize(string email) => email.Trim().ToUpperInvariant();
}
