# ゲームの MOD フォルダから，この MOD のフォルダを消す．書き出したデータセットは消さない．
#   -ModsDir  MOD を置いた MOD フォルダ．相対パスは，今のフォルダから見る
param(
    [string]$ModsDir = (Join-Path $env:APPDATA 'Captain of Industry\Mods')
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

# 空は「今のフォルダ」に解決されてしまうので，先に断る
if ([string]::IsNullOrWhiteSpace($ModsDir)) {
    throw '-ModsDir が空です．何も消さずに終わります．'
}
$ModsDir = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($ModsDir)

$dest = Join-Path $ModsDir 'FactoryPlannerExport'
if (-not (Test-Path -LiteralPath $dest -PathType Container)) {
    "置いてありません: $dest"
    return
}

# 消す前に，この MOD のフォルダであることを確かめる
if (-not $dest.EndsWith('\FactoryPlannerExport', [StringComparison]::OrdinalIgnoreCase)) {
    throw "消す対象が想定と違うので，中止します: $dest"
}

# 名前が同じでも，MOD のソースのフォルダ（mod\FactoryPlannerExport）は消さない
if (@(Get-ChildItem -LiteralPath $dest -Filter '*.csproj' -Recurse -Force).Count -gt 0) {
    throw "置き先が MOD のソースのフォルダを指しています（*.csproj があります）．何も消さずに中止します: $dest"
}

Remove-Item -LiteralPath $dest -Recurse -Force
"消しました: $dest"
'データセット（%LOCALAPPDATA%\FactoryPlanner\datasets）は消していません．'
