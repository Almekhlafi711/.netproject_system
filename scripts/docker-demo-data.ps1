<#
.SYNOPSIS
  يزرع بيانات العرض (الشركة التجريبية الكاملة) في قاعدة Docker، من الجهاز بأداة SmartRep.DemoData نفسها (F0.2).

.DESCRIPTION
  يحتاج: .NET SDK 10، وتشغيل compose (docker compose up -d)، وملف .env (scripts/docker-env.ps1).
  آمن للتكرار. للعرض الكامل (بتاريخ سعر الوقود) شغّله على قاعدة جديدة: docker compose down -v ثم up ثم هذا السكربت.
#>
$ErrorActionPreference = "Stop"
$root = Join-Path $PSScriptRoot ".."

$vars = @{}
Get-Content (Join-Path $root ".env") | Where-Object { $_ -match '^\s*([A-Z_]+)=(.*)$' } | ForEach-Object {
    $vars[$Matches[1]] = $Matches[2].Trim()
}
if (-not $vars["SMARTREP_DEMO_PASSWORD"]) { Write-Error "اضبط SMARTREP_DEMO_PASSWORD في .env" }

function Get-Var([string]$name, [string]$default) { if ($vars[$name]) { $vars[$name] } else { $default } }

$key = $vars["SMARTREP_SIMULATOR_API_KEY"]
$sqlPort = Get-Var "SMARTREP_SQL_PORT" "1433"
$database = Get-Var "SMARTREP_DATABASE" "SmartRep"
$env:ConnectionStrings__Database = "Server=localhost,$sqlPort;Database=$database;User Id=sa;Password=$($vars['SMARTREP_SQL_PASSWORD']);TrustServerCertificate=True"
$env:Jwt__SigningKey = $vars["SMARTREP_JWT_SIGNING_KEY"]
$env:Seed__AdminPassword = $vars["SMARTREP_ADMIN_PASSWORD"]
$env:Seed__DemoPassword = $vars["SMARTREP_DEMO_PASSWORD"]

# الأداة تعمل على الجهاز، فتصل المحاكي من منفذه المنشور لا من اسمه داخل شبكة compose
$sim = "http://localhost:$(Get-Var 'SMARTREP_SIMULATOR_PORT' '5201')"
$env:Erp__BaseUrl = "$sim/"
$env:Erp__ApiKey = $key
foreach ($system in "hr", "accounting", "inventory", "crm", "sales") {
    Set-Item "env:CompanySystems__${system}__BaseUrl" "$sim/$system/v1/"
    Set-Item "env:CompanySystems__${system}__ApiKey" $key
}

dotnet run --project (Join-Path $root "backend/src/Tools/SmartRep.DemoData") -c Release
