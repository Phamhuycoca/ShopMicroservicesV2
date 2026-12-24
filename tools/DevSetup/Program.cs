using System.Security.Cryptography;

if (args.Length != 1)
{
    Console.Error.WriteLine("Usage: DevSetup <.env path>");
    return 1;
}
var path = Path.GetFullPath(args[0]);
if (File.Exists(path))
{
    Console.WriteLine(".env already exists. Keeping existing keys and passwords.");
    return 0;
}
using var rsa = RSA.Create(3072);
string Secret() => Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
var content = new[]
{
    "# Development credentials only; never commit this file.",
    $"JWT_PRIVATE_KEY={Convert.ToBase64String(rsa.ExportPkcs8PrivateKey())}",
    $"JWT_PUBLIC_KEY={Convert.ToBase64String(rsa.ExportSubjectPublicKeyInfo())}",
    "ADMIN_EMAIL=admin@example.com",
    $"ADMIN_PASSWORD=Aa1!{Secret()}",
    $"CATALOG_DB_PASSWORD={Secret()}",
    $"ORDERING_DB_PASSWORD={Secret()}",
    $"IDENTITY_DB_PASSWORD={Secret()}",
    $"NOTIFICATIONS_DB_PASSWORD={Secret()}",
    $"RABBIT_PASSWORD={Secret()}",
    $"REDIS_PASSWORD={Secret()}",
    "GATEWAY_PORT=8080"
};
using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write))
using (var writer = new StreamWriter(stream))
    foreach (var line in content) writer.WriteLine(line);
if (!OperatingSystem.IsWindows())
    File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
Console.WriteLine("Generated local RSA keys and development passwords in .env.");
return 0;
