# MOD をビルドして，ゲームの MOD フォルダに置く．
#   -SkipBuild  ビルドせずに，今ある DLL を置く
#   -ModsDir    置き先の MOD フォルダ（無ければ，何も作らずに終わる）．相対パスは，今のフォルダから見る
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

# 空は「今のフォルダ」に解決されてしまうので，先に断る
if ([string]::IsNullOrWhiteSpace($ModsDir)) {
    throw '-ModsDir が空です．何も作らずに終わります．'
}
$ModsDir = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($ModsDir)

if (-not (Test-Path -LiteralPath $ModsDir -PathType Container)) {
    throw "MOD フォルダがありません．何も作らずに終わります: $ModsDir"
}

# MOD のソースのフォルダ（mod\FactoryPlannerExport）を指していたら，ビルドもコピーもしない
$dest = Join-Path $ModsDir 'FactoryPlannerExport'
if ((Test-Path -LiteralPath $dest -PathType Container) -and
    @(Get-ChildItem -LiteralPath $dest -Filter '*.csproj' -Recurse -Force).Count -gt 0) {
    throw "置き先が MOD のソースのフォルダを指しています（*.csproj があります）．何も置かずに中止します: $dest"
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
