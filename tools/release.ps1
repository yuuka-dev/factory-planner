# 配るファイル（アプリの zip と，書き出し MOD の zip）を作る．作るだけで，どこにも送らない．
#   出力: artifacts\release\FactoryPlanner-v<版>-win-x64.zip   FactoryPlanner.exe，LICENSE.txt，THIRD-PARTY-NOTICES.md
#         artifacts\release\FactoryPlannerExport-v<版>.zip     FactoryPlannerExport\（DLL と manifest.json），LICENSE.txt
#   -Version     作るつもりの版（例: 0.1.0，v0.1.0，v0.1.0-rc1）．タグの名前をそのまま渡せる．
#                「-」より前が Directory.Build.props の版と違えば，何も作らずに終わる．省くと，Directory.Build.props の版を使う
#   -Target      All（既定．両方），App（アプリだけ．GitHub Actions はこれを使う），Mod（MOD だけ）
#   -AllowDirty  コミットしていない変更があっても作る（試すとき用．配るものには使わない）
# MOD のビルドには，本体の DLL の場所（mod\FactoryPlannerExport\Local.props）が要る．だから MOD の zip は，手元でしか作れない．
# 本体のファイルは，zip に入れない（入れるファイルは，下で名前を決め打ちしている）．
param(
    [string]$Version,
    [ValidateSet('All', 'App', 'Mod')][string]$Target = 'All',
    [switch]$AllowDirty
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$repoRoot = Split-Path -Parent $PSScriptRoot
$modDir = Join-Path $repoRoot 'mod\FactoryPlannerExport'
$outDir = Join-Path $repoRoot 'artifacts\release'
$stageDir = Join-Path $outDir 'stage'
# アプリは，ふだんの出力先（artifacts\FactoryPlanner）とは別の所へ発行する（そこの EXE を起動中でも作れるように）
$publishDir = Join-Path $stageDir 'publish'

# ファイルの中に，文字列があるか（UTF-8 と UTF-16 の両方で探す）
function Test-FileContainsText([string]$path, [string]$text) {
    $content = [Text.Encoding]::Latin1.GetString([IO.File]::ReadAllBytes($path))
    $wide = ($text.ToCharArray() -join "`0") + "`0"
    $content.Contains($text) -or $content.Contains($wide)
}

# フォルダの中のファイルが，決めたものだけか（相対パスで比べる）
function Assert-FileList([string]$dir, [string[]]$expected) {
    $actual = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Force |
        ForEach-Object { [IO.Path]::GetRelativePath($dir, $_.FullName) } | Sort-Object)
    $wanted = @($expected | Sort-Object)
    if (($actual -join '|') -ne ($wanted -join '|')) {
        throw "入れるファイルが，決めたものと違います: $dir`n  今: $($actual -join ', ')`n  予定: $($wanted -join ', ')"
    }
}

# この PC のユーザーのフォルダの場所が入っていたら，止める
function Assert-NoUserPath([string]$binary) {
    if (Test-FileContainsText $binary ':\Users\') {
        throw "ユーザーのフォルダの場所が入っています．配らないでください: $binary"
    }
}

# --- 版を確かめる（違っていたら，何も作らない） ---
[xml]$props = Get-Content -LiteralPath (Join-Path $repoRoot 'Directory.Build.props') -Raw
$appVersion = [string]$props.Project.PropertyGroup.Version
if ([string]::IsNullOrWhiteSpace($appVersion)) {
    throw 'Directory.Build.props に Version がありません．'
}
$modVersion = [string](Get-Content -LiteralPath (Join-Path $modDir 'manifest.json') -Raw | ConvertFrom-Json).version
if ($modVersion -ne $appVersion) {
    throw "版がそろっていません．Directory.Build.props: $appVersion / manifest.json: $modVersion"
}
# zip の名前に使う版．v0.1.0-rc1 のような試しの版は，「-」より前を比べる
$label = $appVersion
if (-not [string]::IsNullOrWhiteSpace($Version)) {
    $label = $Version.Trim() -replace '^v', ''
    if (($label -split '-', 2)[0] -ne $appVersion) {
        throw "指定した版（$Version）が，Directory.Build.props の版（$appVersion）と違います．"
    }
    if ($label -notmatch '^[0-9A-Za-z.\-]+$') {
        throw "版に使えない文字があります: $Version"
    }
}

$zips = @()
Push-Location -LiteralPath $repoRoot
try {
    # --- コミットしていない変更が混ざらないようにする ---
    $changes = @(git status --porcelain)
    if ($LASTEXITCODE -ne 0) {
        throw 'git status に失敗しました．'
    }
    if ($changes.Count -gt 0 -and -not $AllowDirty) {
        throw "コミットしていない変更があります（$($changes.Count) 件）．コミットしてから実行してください．試すだけなら -AllowDirty を付けます．"
    }

    # --- 前の出力を消す（artifacts\release は，このスクリプトだけが使う） ---
    if (Test-Path -LiteralPath $outDir) {
        Remove-Item -LiteralPath $outDir -Recurse -Force
    }
    New-Item -ItemType Directory -Force -Path $stageDir | Out-Null

    if ($Target -in 'All', 'App') {
        & (Join-Path $PSScriptRoot 'publish.ps1') -Output $publishDir

        $appStage = Join-Path $stageDir 'app'
        New-Item -ItemType Directory -Force -Path $appStage | Out-Null
        Copy-Item -LiteralPath (Join-Path $publishDir 'FactoryPlanner.exe') -Destination $appStage
        Copy-Item -LiteralPath (Join-Path $repoRoot 'LICENSE') -Destination (Join-Path $appStage 'LICENSE.txt')
        Copy-Item -LiteralPath (Join-Path $repoRoot 'THIRD-PARTY-NOTICES.md') -Destination $appStage
        Assert-FileList $appStage @('FactoryPlanner.exe', 'LICENSE.txt', 'THIRD-PARTY-NOTICES.md')
        Assert-NoUserPath (Join-Path $appStage 'FactoryPlanner.exe')

        $appZip = Join-Path $outDir "FactoryPlanner-v$label-win-x64.zip"
        Compress-Archive -Path (Join-Path $appStage '*') -DestinationPath $appZip
        $zips += $appZip
    }

    if ($Target -in 'All', 'Mod') {
        # PathMap: ビルドした PC のフォルダの場所が，DLL に残らないようにする（publish.ps1 と同じ）
        dotnet build (Join-Path $modDir 'FactoryPlannerExport.csproj') -c Release "-p:PathMap=$repoRoot\=/_/"
        if ($LASTEXITCODE -ne 0) {
            throw 'MOD のビルドに失敗しました．'
        }

        $modStage = Join-Path $stageDir 'mod'
        $modStageFolder = Join-Path $modStage 'FactoryPlannerExport'
        New-Item -ItemType Directory -Force -Path $modStageFolder | Out-Null
        Copy-Item -LiteralPath (Join-Path $modDir 'bin\Release\net48\FactoryPlannerExport.dll') -Destination $modStageFolder
        Copy-Item -LiteralPath (Join-Path $modDir 'manifest.json') -Destination $modStageFolder
        Copy-Item -LiteralPath (Join-Path $repoRoot 'LICENSE') -Destination (Join-Path $modStage 'LICENSE.txt')
        Assert-FileList $modStage @('FactoryPlannerExport\FactoryPlannerExport.dll', 'FactoryPlannerExport\manifest.json', 'LICENSE.txt')
        Assert-NoUserPath (Join-Path $modStageFolder 'FactoryPlannerExport.dll')

        $modZip = Join-Path $outDir "FactoryPlannerExport-v$label.zip"
        Compress-Archive -Path (Join-Path $modStage '*') -DestinationPath $modZip
        $zips += $modZip
    }

    Remove-Item -LiteralPath $stageDir -Recurse -Force
}
finally {
    Pop-Location
}

"作りました（$outDir）:"
foreach ($zip in $zips) {
    $file = Get-Item -LiteralPath $zip
    '  {0}（{1:N0} バイト）' -f $file.Name, $file.Length
    '    SHA256 {0}' -f (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
}
''
'どこにも送っていません．配る手順は docs\releasing.md を見てください．'
