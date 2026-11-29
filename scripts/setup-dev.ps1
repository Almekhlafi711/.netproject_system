<#
.SYNOPSIS
  تهيئة بيئة التطوير لأول مرة: ضبط الأسرار المحلية (user-secrets) بقيم عشوائية قوية.

.DESCRIPTION
  الأسرار لا تُكتب أبداً في ملفات المستودع. هذا السكربت يحفظها في مخزن user-secrets الخاص
  بحسابك على هذا الجهاز فقط (%APPDATA%\Microsoft\UserSecrets).

.EXAMPLE
  ./scripts/setup-dev.ps1
  ./scripts/setup-dev.ps1 -SqlServer ".\SQLEXPRESS" -AdminPassword "MyStrongPass123"
#>
param(
    [string]$SqlServer = ".",
    [string]$Database = "SmartRep",
    [string]$AdminPassword,
    [string]$DemoPassword
)

$ErrorActionPreference = "Stop"
$api = Join-Path $PSScriptRoot "..\backend\src\Host\SmartRep.Api"

function New-Secret([int]$bytes = 48) {
    $buffer = New-Object byte[] $bytes
    # Create().GetBytes يعمل في Windows PowerShell 5.1 و PowerShell 7 معاً
    $rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
    $rng.GetBytes($buffer)
    $rng.Dispose()
    return [Convert]::ToBase64String($buffer)
}

function New-Password {
    # كلمة مرور تحقق سياسة النظام: 10 أحرف على الأقل، صغيرة + رقم
    return "Dev-" + ([guid]::NewGuid().ToString("N").Substring(0, 10)) + "a1"
}

if (-not $AdminPassword) { $AdminPassword = New-Password }
if (-not $DemoPassword) { $DemoPassword = New-Password }

$connection = "Server=$SqlServer;Database=$Database;Trusted_Connection=True;TrustServerCertificate=True;MultipleActiveResultSets=False"

dotnet user-secrets set "ConnectionStrings:Database" $connection --project $api | Out-Null
dotnet user-secrets set "Jwt:SigningKey" (New-Secret) --project $api | Out-Null
dotnet user-secrets set "Seed:AdminPassword" $AdminPassword --project $api | Out-Null
dotnet user-secrets set "Seed:DemoPassword" $DemoPassword --project $api | Out-Null

# شهادة HTTPS المحلية للتطوير
dotnet dev-certs https --trust | Out-Null

Write-Host ""
Write-Host "تم ضبط الأسرار المحلية بنجاح." -ForegroundColor Green
Write-Host "  القاعدة       : $SqlServer / $Database"
Write-Host "  admin         : $AdminPassword"
Write-Host "  gm, finance, salesmgr, itadmin : $DemoPassword"
Write-Host ""
Write-Host "احفظ كلمات المرور أعلاه. للتشغيل:" -ForegroundColor Yellow
Write-Host "  cd backend; dotnet run --project src/Host/SmartRep.Api --launch-profile https"
