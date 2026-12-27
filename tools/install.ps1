# MOD をビルドして，ゲームの MOD フォルダに置く．
#   -SkipBuild  ビルドせずに，今ある DLL を置く
#   -ModsDir    置き先の MOD フォルダ（無ければ，何も作らずに終わる）
param(
    [switch]$SkipBuild,
    [string]$ModsDir = (Join-Path $env:APPDATA 'Captain of Industry\Mods')
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$repoRoot = Split-Path -Parent $PSScriptRoot
$modDir = Join-Path $repoRoot 'mod\FactoryPlannerExport'
$dll = Join-Path $modDir 'bin\Release\net48\FactoryPlannerExport.dll'
$manifest = Join-Path $modDir 'manifest.json'

if (-not (Test-Path -LiteralPath $ModsDir -PathType Container)) {
    throw "MOD フォルダがありません．何も作らずに終わります: $ModsDir"
}

if (-not $SkipBuild) {
    dotnet build (Join-Path $modDir 'FactoryPlannerExport.csproj') -c Release
    if ($LASTEXITCODE -ne 0) {
        throw 'ビルドに失敗しました．'
    }
}

if (-not (Test-Path -LiteralPath $dll -PathType Leaf)) {
    throw "DLL がありません．何も置かずに終わります: $dll"
}

$dest = Join-Path $ModsDir 'FactoryPlannerExport'
New-Item -ItemType Directory -Force -Path $dest | Out-Null
Copy-Item -LiteralPath $dll -Destination $dest -Force
Copy-Item -LiteralPath $manifest -Destination $dest -Force

"置いたファイル（$dest）:"
'  FactoryPlannerExport.dll'
'  manifest.json'
''
'次にすること:'
'  1. ゲームを起動し直す．'
'  2. セーブを読み込むとき，MOD の一覧で「Factory Planner Export」を有効にする．'
''
'書き出し先: %LOCALAPPDATA%\FactoryPlanner\datasets'
