# ゲームの MOD フォルダから，この MOD のフォルダを消す．書き出したデータセットは消さない．
#   -ModsDir  MOD を置いた MOD フォルダ
param(
    [string]$ModsDir = (Join-Path $env:APPDATA 'Captain of Industry\Mods')
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$dest = Join-Path $ModsDir 'FactoryPlannerExport'
if (-not (Test-Path -LiteralPath $dest -PathType Container)) {
    "置いてありません: $dest"
    return
}

# 消す前に，この MOD のフォルダであることを確かめる
if (-not $dest.EndsWith('\FactoryPlannerExport', [StringComparison]::OrdinalIgnoreCase)) {
    throw "消す対象が想定と違うので，中止します: $dest"
}

Remove-Item -LiteralPath $dest -Recurse -Force
"消しました: $dest"
'データセット（%LOCALAPPDATA%\FactoryPlanner\datasets）は消していません．'
