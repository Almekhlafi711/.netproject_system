<#
.SYNOPSIS
  ينشئ ملف .env في جذر المستودع بأسرار عشوائية قوية للتشغيل بـ Docker (F0.2). لا يُرفع (.gitignore).

.EXAMPLE
  ./scripts/docker-env.ps1
  ./scripts/docker-env.ps1 -Force   # يستبدله (القاعدة القائمة تبقى بكلمة مرور sa القديمة: احذف حجمها أولاً)
#>
param([switch]$Force)

$ErrorActionPreference = "Stop"
$envFile = Join-Path $PSScriptRoot "..\.env"

if ((Test-Path $envFile) -and -not $Force) {
    Write-Error ".env موجود مسبقاً: $envFile (استخدم -Force لاستبداله)"
}

function New-Random([int]$length) {
    # أحرف وأرقام فقط: آمنة داخل سلسلة الاتصال وملف .env دون تنصيص. Create().GetBytes يعمل في PowerShell 5.1 و7
    $alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789"
    $bytes = New-Object byte[] $length
    $rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
    $rng.GetBytes($bytes)
    $rng.Dispose()
    return -join ($bytes | ForEach-Object { $alphabet[$_ % $alphabet.Length] })
}

$adminPassword = "Adm-" + (New-Random 12) + "a1"
$demoPassword = "Demo-" + (New-Random 12) + "a1"

@(
    "SMARTREP_SQL_PASSWORD=Sql_$(New-Random 24)_9a"
    "SMARTREP_JWT_SIGNING_KEY=$(New-Random 64)"
    "SMARTREP_ADMIN_PASSWORD=$adminPassword"
    "SMARTREP_SIMULATOR_API_KEY=$(New-Random 32)"
    "SMARTREP_DEMO_PASSWORD=$demoPassword"
) | Set-Content -Path $envFile -Encoding ascii

Write-Host "أُنشئ $envFile" -ForegroundColor Green
Write-Host "  admin : $adminPassword"
Write-Host "  المستخدمون التجريبيون (بعد scripts/docker-demo-data.ps1): $demoPassword"
Write-Host "التشغيل: docker compose up -d --build" -ForegroundColor Yellow
