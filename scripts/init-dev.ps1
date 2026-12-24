$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
dotnet run --project "$root/tools/DevSetup" -- "$root/.env"
if ($LASTEXITCODE -ne 0) { throw "DevSetup failed." }
