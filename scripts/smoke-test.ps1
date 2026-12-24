param([string]$BaseUrl="http://localhost:8080",[switch]$ExpectEvents,[switch]$CheckRedis)
$ErrorActionPreference="Stop"
$root=Split-Path -Parent $PSScriptRoot
$BaseUrl=$BaseUrl.TrimEnd('/')
$cfg=@{}
Get-Content "$root/.env" | ForEach-Object { if ($_ -match '^([^#=]+)=(.*)$') { $cfg[$Matches[1]]=$Matches[2] } }
function Assert-True($condition,[string]$message) { if (!$condition) {throw "Assertion failed: $message"} }
function Request([string]$method,[string]$path,$body=$null,[string]$token="") {
    $p=@{Method=$method;Uri="$BaseUrl$path";TimeoutSec=20}
    if ($null -ne $body) {$p.ContentType="application/json";$p.Body=($body|ConvertTo-Json -Depth 10 -Compress)}
    if ($token) {$p.Headers=@{Authorization="Bearer $token"}}
    Invoke-RestMethod @p
}
function Assert-Status([int]$status,[string]$method,[string]$path,$body=$null,[string]$token="") {
    try {$null=Request $method $path $body $token}
    catch {if ($null -ne $_.Exception.Response -and [int]$_.Exception.Response.StatusCode -eq $status){return};throw}
    throw "Expected HTTP $status for $method $path; request succeeded."
}
function Redis-Exists([string]$key) {
    $value=docker compose --project-directory $root -f "$root/compose.yaml" exec -T redis redis-cli EXISTS $key
    if ($LASTEXITCODE -ne 0) {throw "Redis command failed"}
    return [int]($value | Select-Object -Last 1)
}
$ready=$false
for ($i=0;$i -lt 80;$i++) {try {$null=Request "Get" "/health/ready";$ready=$true;break}catch{Start-Sleep 2}}
Assert-True $ready "All four APIs ready."
$admin=(Request "Post" "/api/identity/login" @{email=$cfg.ADMIN_EMAIL;password=$cfg.ADMIN_PASSWORD}).accessToken
$unique=[Guid]::NewGuid().ToString("N")
$password="Smoke-test!123456"
function New-Customer([string]$email) {
    $c=@{email=$email;password=$password;role="Admin"} # caller role must be ignored
    $registration=Request "Post" "/api/identity/register" $c
    Assert-True ($registration.role -eq "Customer") "Cannot choose Admin role."
    (Request "Post" "/api/identity/login" @{email=$email;password=$password}).accessToken
}
$a=New-Customer "$unique-a@example.com"
$b=New-Customer "$unique-b@example.com"
Assert-True ((Request "Get" "/api/identity/me" $null $a).role -eq "Customer") "Me endpoint"
Assert-Status 401 "Get" "/api/orders"
Assert-Status 401 "Get" "/api/orders" $null "invalid-token"
$productBody=@{name="Smoke-$unique";description="Test";price=125000;isActive=$true}
Assert-Status 403 "Post" "/api/catalog/products" $productBody $a
$productId=$null
try {
    $product=Request "Post" "/api/catalog/products" $productBody $admin
    $productId=$product.id
    $cacheKey="shop:catalog:product:v1:" + ([Guid]$productId).ToString("N")
    $cached=Request "Get" "/api/catalog/products/$productId"
    Assert-True ($cached.price -eq 125000) "Public Catalog read"
    if ($CheckRedis) {Assert-True ((Redis-Exists $cacheKey) -eq 1) "Real Redis cache key exists"}
    $payload=@{items=@(@{productId=$productId;quantity=2})}
    $order=Request "Post" "/api/orders" $payload $a
    Assert-True ($order.total -eq 250000) "Server-side price snapshot"
    Assert-Status 404 "Get" "/api/orders/$($order.id)" $null $b
    Assert-Status 404 "Post" "/api/orders/$($order.id)/cancel" $null $b
    $productBody.price=150000
    $null=Request "Put" "/api/catalog/products/$productId" $productBody $admin
    if ($CheckRedis) {Assert-True ((Redis-Exists $cacheKey) -eq 0) "Redis key invalidated on update"}
    Assert-True ((Request "Get" "/api/catalog/products/$productId").price -eq 150000) "New Catalog price"
    Assert-True ((Request "Get" "/api/orders/$($order.id)" $null $a).total -eq 250000) "Old order unchanged"
    $productBody.isActive=$false
    $null=Request "Put" "/api/catalog/products/$productId" $productBody $admin
    Assert-Status 422 "Post" "/api/orders" $payload $a
    $cancel=Request "Post" "/api/orders/$($order.id)/cancel" $null $a
    Assert-True ($cancel.status -eq "Cancelled") "Cancel"
    $null=Request "Post" "/api/orders/$($order.id)/cancel" $null $a
    if ($ExpectEvents) {
        $events=@()
        for ($i=0;$i -lt 45;$i++) {
            $rows=Request "Get" "/api/notifications" $null $a
            $events=@($rows | Where-Object {$_.orderId -eq $order.id})
            if ($events.Count -ge 2) {break}
            Start-Sleep 2
        }
        Assert-True (@($events|Where-Object {$_.type -eq "order.placed.v1"}).Count -eq 1) "Exactly one stored placed notification"
        Assert-True (@($events|Where-Object {$_.type -eq "order.cancelled.v1"}).Count -eq 1) "Exactly one stored cancelled notification"
        $otherRows=Request "Get" "/api/notifications" $null $b
        $other=@($otherRows|Where-Object {$_.orderId -eq $order.id})
        Assert-True ($other.Count -eq 0) "Notification ownership"
    }
    foreach ($s in @("identity","catalog","ordering","notifications")) {
        Assert-True ($null -ne (Request "Get" "/openapi/$s.json").openapi) "$s OpenAPI"
    }
    Write-Host "PASS: auth, ownership, Catalog, Ordering and selected infrastructure checks" -ForegroundColor Green
} finally {
    if ($productId) {try {$null=Request "Delete" "/api/catalog/products/$productId" $null $admin}catch{Write-Warning "Product cleanup failed."}}
}
