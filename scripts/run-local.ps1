param(
    [Parameter(Mandatory=$true)]
    [ValidateSet("Identity","Catalog","Ordering","Notifications","Gateway")]
    [string]$Service,
    [switch]$UseInfrastructure,
    [string]$RedisConnection = "",
    [string]$RabbitUri = ""
)
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$settings = @{}
if (!(Test-Path "$root/.env")) { throw "Run scripts/init-dev.ps1 first." }
Get-Content "$root/.env" | ForEach-Object {
    if ($_ -match '^([^#=]+)=(.*)$') { $settings[$Matches[1]] = $Matches[2] }
}
$env:Jwt__PublicKey = $settings.JWT_PUBLIC_KEY
$env:Database__Provider = "Sqlite"
Remove-Item Env:ConnectionStrings__Database -ErrorAction SilentlyContinue
Remove-Item Env:Jwt__PrivateKey -ErrorAction SilentlyContinue
Remove-Item Env:Admin__Password -ErrorAction SilentlyContinue
if ($Service -eq "Identity") {
    $env:Jwt__PrivateKey = $settings.JWT_PRIVATE_KEY
    $env:Admin__Email = $settings.ADMIN_EMAIL
    $env:Admin__Password = $settings.ADMIN_PASSWORD
}
if ($Service -eq "Catalog") {
    $env:Cache__Provider = "Memory"
    if ($UseInfrastructure) {
        if ([string]::IsNullOrWhiteSpace($RedisConnection)) { throw "Supply -RedisConnection." }
        $env:Cache__Provider = "Redis"
        $env:Cache__Connection = $RedisConnection
    }
}
if ($Service -in @("Ordering", "Notifications")) {
    $env:Messaging__Enabled = "false"
    if ($UseInfrastructure) {
        if ([string]::IsNullOrWhiteSpace($RabbitUri)) { throw "Supply -RabbitUri." }
        $env:Messaging__Enabled = "true"
        $env:Messaging__Uri = $RabbitUri
    }
}
$project = if ($Service -eq "Gateway") { "$root/src/Gateway/Gateway.Api" } else { "$root/src/Services/$Service/$Service.Api" }
dotnet run --project $project --launch-profile http
if ($LASTEXITCODE -ne 0) { throw "$Service failed." }
