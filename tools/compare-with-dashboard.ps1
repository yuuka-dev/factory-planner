# MOD が書き出した dataset.json を，FactoryDashboard が返すレシピの一覧と突き合わせる．
# 不一致が 0 件なら終了コード 0，1 件以上なら 1．
# 相手の機械，dataset.json の建物，両方にある機械のどれかが 0 種類なら，合否を出さずに終了コード 1．
#   -DatasetPath        突き合わせる dataset.json
#   -DashboardJsonPath  相手の一覧を保存した JSON．指定すると，URL からは取らない
#   -DashboardUrl       相手の一覧の URL．このパソコンの中（127.0.0.1 / localhost / [::1]）だけ
param(
    [Parameter(Mandatory)][string]$DatasetPath,
    [string]$DashboardJsonPath,
    [string]$DashboardUrl = 'http://127.0.0.1:3073/api/mods/FactoryDashboard/recipes'
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

# キーの大文字と小文字を区別する辞書（PowerShell のハッシュテーブルは区別しないので使わない）
function New-OrdinalMap {
    [System.Collections.Generic.Dictionary[string, object]]::new([StringComparer]::Ordinal)
}

# id で引けるようにする
function ConvertTo-IdMap($entries) {
    $map = New-OrdinalMap
    foreach ($entry in $entries) {
        $map[$entry.id] = $entry
    }
    $map
}

# 製品ごとの量の合計．量が null のものが 1 つでもあれば，その製品の合計は null
function Get-ProductTotals($items) {
    $totals = New-OrdinalMap
    foreach ($item in $items) {
        if (-not $totals.ContainsKey($item.product)) {
            $totals[$item.product] = $item.quantity
        } elseif ($null -eq $totals[$item.product] -or $null -eq $item.quantity) {
            $totals[$item.product] = $null
        } else {
            $totals[$item.product] += $item.quantity
        }
    }
    $totals
}

# 比べるための量の文字．その側に製品が無ければ「無し」
function Format-Quantity($totals, [string]$product) {
    if (-not $totals.ContainsKey($product)) {
        '無し'
    } elseif ($null -eq $totals[$product]) {
        'null'
    } else {
        # 12 と 12.0 を同じに見るために，数の型をそろえてから文字にする
        [string][decimal][double]$totals[$product]
    }
}

function Read-JsonFile([string]$path) {
    Get-Content -LiteralPath $path -Raw -Encoding UTF8 | ConvertFrom-Json
}

$dataset = Read-JsonFile $DatasetPath

if ($DashboardJsonPath) {
    $dashboard = Read-JsonFile $DashboardJsonPath
} else {
    # 外部へは通信しない．[::1] は，Windows PowerShell 5.1 では省略しない形で返る
    $localHosts = '127.0.0.1', 'localhost', '[::1]', '[0000:0000:0000:0000:0000:0000:0000:0001]'
    $uri = [Uri]$DashboardUrl
    if (-not $uri.IsAbsoluteUri -or $uri.Host -notin $localHosts) {
        throw "このパソコンの中の URL ではないので，取らずに終わります: $DashboardUrl"
    }
    # 転送は追わない．プロキシも通さない（5.1 には -NoProxy が無いが，このパソコンの中の宛先にはプロキシを使わない）
    $request = @{ Uri = $uri; UseBasicParsing = $true; MaximumRedirection = 0 }
    if ($PSVersionTable.PSVersion.Major -ge 6) {
        $request.NoProxy = $true
    }
    $response = Invoke-WebRequest @request
    $dashboard = [Text.Encoding]::UTF8.GetString($response.RawContentStream.ToArray()) | ConvertFrom-Json
}

# 空の入力は「不一致 0 件」の合格に見えるので，突き合わせずにエラーにする（null も 0 種類と数える）
if (@($dashboard.machines | Where-Object { $null -ne $_ }).Count -eq 0) {
    '相手の機械が 0 種類です．ゲームでセーブを読み込んでから，やり直してください．'
    exit 1
}
if (@($dataset.buildings | Where-Object { $null -ne $_ }).Count -eq 0) {
    'dataset.json の建物が 0 種類です．'
    exit 1
}

$mismatches = [System.Collections.Generic.List[string]]::new()
$unsure = [System.Collections.Generic.List[string]]::new()
$buildings = ConvertTo-IdMap $dataset.buildings
$machineIds = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
$machineCount = 0
$recipeCount = 0

foreach ($machine in $dashboard.machines) {
    [void]$machineIds.Add($machine.id)

    if (-not $buildings.ContainsKey($machine.id)) {
        if (@($machine.recipes | Where-Object { $null -ne $_ }).Count -eq 0) {
            # 相手は全部の機械を返すが，レシピの無い建物は決まりで dataset.json に入らないので，不一致にはしない
            $unsure.Add("確認が要る: 機械 $($machine.id): dataset.json に建物がありません（相手のレシピが 0 件）")
        } elseif ($machine.isUnlocked) {
            $mismatches.Add("不一致: 機械 $($machine.id): dataset.json に建物がありません（相手では解放済み）")
        } else {
            # 使えなくなった機械は dataset.json に入らないので，不一致にはしない
            $unsure.Add("確認が要る: 機械 $($machine.id): dataset.json に建物がありません（相手では未解放）")
        }
        continue
    }

    $machineCount++
    $building = $buildings[$machine.id]
    if ($machine.isUnlocked -ne $building.isUnlocked) {
        $mismatches.Add("不一致: 機械 $($machine.id): isUnlocked が違います（相手 $($machine.isUnlocked)，dataset.json $($building.isUnlocked)）")
    }
    $recipes = ConvertTo-IdMap $building.recipes
    $recipeIds = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)   # 相手の，付け替えた後の ID
    $renamedCount = 0

    foreach ($theirs in $machine.recipes) {
        # dataset.json を組み立てる側（DatasetAssembler）と同じ付け替え:
        # ID が空なら建物の ID．同じ建物の中で重なったら，使っていない ~2，~3… を順に当てる
        $theirId = [string]$theirs.id
        $baseId = if ($theirId.Length -gt 0) { $theirId } else { [string]$machine.id }
        $pairId = $baseId
        for ($number = 2; -not $recipeIds.Add($pairId); $number++) {
            $pairId = "${baseId}~$number"
        }
        if ($pairId -cne $theirId) {
            $renamedCount++
        }

        $label = "不一致: 機械 $($machine.id)，レシピ ${pairId}:"
        if (-not $recipes.ContainsKey($pairId)) {
            $mismatches.Add("$label dataset.json にレシピがありません")
            continue
        }

        $recipeCount++
        $ours = $recipes[$pairId]
        if ($theirs.durationTicks -ne $ours.durationTicks) {
            $mismatches.Add("$label durationTicks が違います（相手 $($theirs.durationTicks)，dataset.json $($ours.durationTicks)）")
        }
        if ($theirs.destroyReason -cne $ours.destroyReason) {
            $mismatches.Add("$label destroyReason が違います（相手 $($theirs.destroyReason)，dataset.json $($ours.destroyReason)）")
        }
        if ($theirs.isUnlocked -ne $ours.isUnlocked) {
            $mismatches.Add("$label isUnlocked が違います（相手 $($theirs.isUnlocked)，dataset.json $($ours.isUnlocked)）")
        }

        foreach ($side in 'inputs', 'outputs') {
            $theirTotals = Get-ProductTotals $theirs.$side
            $ourTotals = Get-ProductTotals $ours.$side
            $products = @($theirTotals.Keys) + @($ourTotals.Keys | Where-Object { -not $theirTotals.ContainsKey($_) })
            foreach ($product in $products) {
                $theirQuantity = Format-Quantity $theirTotals $product
                $ourQuantity = Format-Quantity $ourTotals $product
                if ($theirQuantity -cne $ourQuantity) {
                    $mismatches.Add("$label $side の $product の量が違います（相手 $theirQuantity，dataset.json $ourQuantity）")
                }
            }
        }
    }

    foreach ($id in $recipes.Keys) {
        if (-not $recipeIds.Contains($id)) {
            $mismatches.Add("不一致: 機械 $($machine.id)，レシピ ${id}: 相手にレシピがありません")
        }
    }

    if ($renamedCount -gt 0) {
        $unsure.Add("確認が要る: 機械 $($machine.id): 相手のレシピの ID を付け替えて比べました（$renamedCount 件）")
    }
}

# 何も比べていないのに合格に見えないようにする
if ($machineCount -eq 0) {
    '両方にある機械が 0 種類です．dataset.json と相手が，同じセーブのものかを確かめてください．'
    exit 1
}

$mismatches
$unsure
$datasetOnlyCount = @($buildings.Keys | Where-Object { -not $machineIds.Contains($_) }).Count
"相手に無い建物（発電まわり）: $datasetOnlyCount 種類"
"機械 $machineCount 種類，レシピ $recipeCount 件を比べました．不一致 $($mismatches.Count) 件，確認が要るもの $($unsure.Count) 件．"

if ($mismatches.Count -gt 0) {
    exit 1
}
exit 0
