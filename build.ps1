# 编译 枢机 v2（QuantPivot）
# 用法： powershell -ExecutionPolicy Bypass -File build.ps1
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $csc)) { throw "csc.exe not found: $csc" }

$sources = @(
    (Join-Path $root 'src\QuantPivot.cs'),
    (Join-Path $root 'src\QuantPivotV2Data.cs'),
    (Join-Path $root 'src\QuantPivotV2Theme.cs'),
    (Join-Path $root 'src\QuantPivotV2Dialogs.cs'),
    (Join-Path $root 'src\QuantPivotV2Ui.cs'),
    (Join-Path $root 'src\QuantPivotV21Data.cs'),
    (Join-Path $root 'src\QuantPivotV21Dialogs.cs'),
    (Join-Path $root 'src\QuantPivotV21Ui.cs'),
    (Join-Path $root 'src\QuantPivotV22Data.cs'),
    (Join-Path $root 'src\QuantPivotV22Plan.cs'),
    (Join-Path $root 'src\QuantPivotV22Chart.cs'),
    (Join-Path $root 'src\QuantPivotV22Ui.cs'),
    (Join-Path $root 'src\QuantPivotV22PlanUi.cs'),
    (Join-Path $root 'src\QuantPivotV23Limit.cs'),
    (Join-Path $root 'src\QuantPivotV3Risk.cs'),
    (Join-Path $root 'src\QuantPivotV3Ledger.cs'),
    (Join-Path $root 'src\QuantPivotV3Recommend.cs'),
    (Join-Path $root 'src\QuantPivotV3Recovery.cs'),
    (Join-Path $root 'src\QuantPivotV3RecoveryUi.cs'),
    (Join-Path $root 'src\QuantPivotV4Sync.cs'),
    (Join-Path $root 'src\QuantPivotV4Features.cs'),
    (Join-Path $root 'src\QuantPivotV36Insights.cs'),
    (Join-Path $root 'src\QuantPivotV37Data.cs'),
    (Join-Path $root 'src\QuantPivotV4Guide.cs'),
    (Join-Path $root 'src\QuantPivotV4Paper.cs'),
    (Join-Path $root 'src\QuantPivotV4GuideUi.cs'),
    (Join-Path $root 'src\QuantPivotV4PaperUi.cs'),
    (Join-Path $root 'src\QuantPivotV41Factors.cs'),
    (Join-Path $root 'src\QuantPivotV41CrossCheck.cs'),
    (Join-Path $root 'src\QuantPivotV41Sources.cs'),
    (Join-Path $root 'src\QuantPivotV41Ui.cs'),
    (Join-Path $root 'src\QuantPivotV41SelfTest.cs'),
    (Join-Path $root 'src\QuantPivotV42Data.cs'),
    (Join-Path $root 'src\QuantPivotV42Evidence.cs'),
    (Join-Path $root 'src\QuantPivotV42Validation.cs'),
    (Join-Path $root 'src\QuantPivotV42SelfTest.cs'),
    (Join-Path $root 'src\QuantPivotV43Factors.cs'),
    (Join-Path $root 'src\QuantPivotV43Sentiment.cs'),
    (Join-Path $root 'src\QuantPivotV43Monitor.cs'),
    (Join-Path $root 'src\QuantPivotV43SelfTest.cs'),
    (Join-Path $root 'src\QuantPivotV44Research.cs'),
    (Join-Path $root 'src\QuantPivotV44SelfTest.cs')
)
$icon = Join-Path $root 'assets\app_icon.ico'
$dist = Join-Path $root 'dist'
New-Item -ItemType Directory -Force -Path $dist | Out-Null
# 先用 ASCII 名编译（csc 的 /out 参数对中文路径会按 ANSI 解码导致乱码），再用 PowerShell 改名
$tmpOut = Join-Path $dist 'QuantPivot.build.exe'
$finalOut = Join-Path $dist 'QuantPivot.exe'

$cscArgs = @('/nologo', '/codepage:65001', '/target:winexe', '/optimize+', "/out:$tmpOut",
    '/r:System.Windows.Forms.dll', '/r:System.Drawing.dll', '/r:System.Web.Extensions.dll', '/r:System.Security.dll', '/r:System.Core.dll')
if (Test-Path -LiteralPath $icon) { $cscArgs += "/win32icon:$icon" }
$cscArgs += $sources

& $csc @cscArgs
if ($LASTEXITCODE -ne 0) { throw "compile failed exit=$LASTEXITCODE" }
if (Test-Path -LiteralPath $finalOut) { Remove-Item -LiteralPath $finalOut -Force }
Move-Item -LiteralPath $tmpOut -Destination $finalOut -Force
Write-Output "OK"
Get-Item -LiteralPath $finalOut | Select-Object Length, LastWriteTime
