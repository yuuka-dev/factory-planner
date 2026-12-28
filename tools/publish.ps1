# アプリを，1 つの EXE にして発行する（.NET は同梱しない．動かす PC には .NET 11 Desktop Runtime が要る）．
#   出力: artifacts\FactoryPlanner\FactoryPlanner.exe（artifacts\ は追跡しない）
#   -Output  出力先のフォルダ．相対パスは，リポジトリの根から見る
param(
    [string]$Output = 'artifacts\FactoryPlanner'
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$repoRoot = Split-Path -Parent $PSScriptRoot
$project = 'src\YuukaDev.FactoryPlanner.App\YuukaDev.FactoryPlanner.App.csproj'
if ([string]::IsNullOrWhiteSpace($Output)) {
    throw '-Output が空です．'
}
$outputDir = [IO.Path]::GetFullPath($Output, $repoRoot)

# どこから呼ばれても，リポジトリの根で動かす（global.json と Directory.Build.props を読ませるため）
Push-Location -LiteralPath $repoRoot
try {
    # PathMap: ビルドした PC のフォルダの場所が，EXE に残らないようにする（エラーの行番号は残る）
    dotnet publish $project -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:DebugType=embedded "-p:PathMap=$repoRoot\=/_/" -o $outputDir
    if ($LASTEXITCODE -ne 0) {
        throw '発行に失敗しました．'
    }
}
finally {
    Pop-Location
}

$exe = Join-Path $outputDir 'FactoryPlanner.exe'
if (-not (Test-Path -LiteralPath $exe -PathType Leaf)) {
    throw "EXE がありません: $exe"
}

$megabytes = (Get-Item -LiteralPath $exe).Length / 1MB
'発行しました: {0}（{1:N1} MB）' -f $exe, $megabytes
