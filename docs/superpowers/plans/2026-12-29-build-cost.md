# 建設コスト Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 計画に置いた機械の建設コスト（資材ごとの個数）を，合計と 1 台あたりで出す．

**Architecture:** 書き出し MOD が建物ごとの `buildCost` を `dataset.json` に足す（GameReader → RawSnapshot → DatasetAssembler → DatasetDto → DatasetJsonWriter）．Core が読んで合計を計算し，アプリが右の欄と建物の一覧に出す．形式の版は 1 のまま（項目を足すだけ）．

**Tech Stack:** C#（共有ソースは net48 / netstandard2.0 でも通る書き方），WPF，xunit.v3．

**Spec:** `docs/superpowers/specs/2026-12-29-build-cost-design.md`（issue #5）

## Global Constraints

- してはいけないこと: ゲームを起動・終了・操作する／ゲームの DLL をゲームの外で実行する・逆コンパイルする／ゲームのファイルや実機のデータセットをリポジトリに入れる／`%LOCALAPPDATA%\FactoryPlanner` と `%APPDATA%\Captain of Industry` に書く／外部へ通信する（NuGet の復元は可）／ビルドした EXE を起動する／テストでモーダルの窓を出す．
- テストと見本のデータは架空のものだけ（`Sample_…`）．ゲームの ID・名前・数字・画像を入れない．
- 共有のソース（`DatasetFormat` と `Export`）は net48 で通る書き方: `record`，`init`，`required`，`Index` / `Range`，`Span`，`KeyValuePair` の分解，`System.Text.Json` を使わない．`Export` のファイルはプロジェクトの直下に置く．
- 警告 0（`TreatWarningsAsErrors`）．コメントと docstring は日本語．句読点は「，」「．」．`.cs` は UTF-8（BOM なし）．
- コミットは Task ごと．`<型>(スコープ): タイトル`，日本語，本文の末尾に `Refs #5`．`Co-Authored-By` や「Generated with」の行を付けない．push しない．
- 形式の版（`CurrentFormatVersion`）は 1 のまま．`buildCost` が無いデータは，いままでどおり読める．
- 確認のコマンド: `dotnet build FactoryPlanner.slnx`（`0 個の警告`・`0 エラー`），`dotnet test --solution FactoryPlanner.slnx --no-build`（いま 1143 件）．

## Review Focus

- `buildCost` の無いデータ（1.0.0 の MOD）: 読めて，コストは「不明」．空の配列は「ただ」で，不明とは別．
- 中身が 1 つでもおかしい建物（知らない製品，0 以下，小数，数でない，同じ製品が 2 回）: 丸ごと不明＋警告 1 件．一部だけを出さない．
- 不明な機械と分かる機械が混ざった計画: 合計は分かる分だけ，不明の台数を別に持つ．
- 台数の大きい計画: 個数は `long` で足す（`int` であふれない）．
- 手入力の箱と，データセットに無い建物の箱: 数えない．落ちない．

---

### Task 1: 形式と，書き出しの組み立て（重）

**Files:**
- Modify: `src/YuukaDev.FactoryPlanner.DatasetFormat/DatasetFields.cs`，`DatasetDto.cs`，`DatasetJsonWriter.cs`
- Modify: `src/YuukaDev.FactoryPlanner.Export/RawSnapshot.cs`，`DatasetAssembler.cs`
- Test: `tests/YuukaDev.FactoryPlanner.Core.Tests/Export/DatasetAssemblerTests.cs`（書き出しのテストがあれば，そこにも）

**Interfaces（Produces）:**
- `DatasetFields.BuildCost = "buildCost"`
- `public sealed class BuildCostItemDto { public string Product { get; set; } = ""; public long Quantity { get; set; } }`
- `BuildingDto.BuildCost`: `List<BuildCostItemDto>?`（`null` = 不明．既定は `null`）
- `RawBuilding.BuildCost`: `List<RawItem>?`（`null` = 読めなかった．既定は `null`．`RawItem.IsRate` は見ない）

- [ ] テストを先に書く:
  - `BuildCost` が `null` の建物は，JSON に `buildCost` を書かない．
  - 空のリストは `"buildCost": []` と書く．
  - 2 つの資材は `{ "product": …, "quantity": … }` の並びで，製品の ID の順（`StringComparer.Ordinal`）に書く．
  - 同じ製品が 2 回あれば，個数を足して 1 つにする．
  - 個数が 0 以下の資材が 1 つでもあれば，その建物の `BuildCost` は `null` にし，`notes` に 1 件足す．
  - `rawProducts` に無い製品を指していれば，同じく `null` ＋ `notes` に 1 件．
- [ ] `WriteBuilding` で，`workers` の次・`recipes` の前に書く．
- [ ] `ToBuilding` で組み立てる．資材の製品は，レシピの製品と同じ扱いで `products` に入るようにする（使われている製品だけを書き出す作りなら，コストの製品も「使われている」に数える．テストで確かめる）．
- [ ] ビルドとテスト → コミット `feat(format): 建物の建設コストを書き出せるようにする`

### Task 2: Core の読み込みと，見本のデータ（重）

**Files:**
- Modify: `src/YuukaDev.FactoryPlanner.Core/Datasets/Dataset.cs`，`DatasetReader.cs`
- Modify: `tests/data/sample/dataset.json`（作り物のコストを足す．1 つの建物は `buildCost` を書かず，1 つは空の配列にする）
- Test: `tests/YuukaDev.FactoryPlanner.Core.Tests/Datasets/` の読み込みのテスト

**Interfaces（Produces）:**
- `public sealed record BuildCostItem(string ProductId, long Quantity);`
- `Building` に `ImmutableArray<BuildCostItem>? BuildCost` を足す（`Workers` の次．`null` = 不明）．`Building` を作っている所（テストを含む）を全部直す．

- [ ] テストを先に書く: 無い → `null`／空 → 空の配列／正しい 2 件 → 2 件／知らない製品・0・負・小数・文字列・`product` なし・同じ製品が 2 回・配列でない値 → それぞれ `null` ＋警告 1 件（建物の ID 入り）／ほかの建物は影響を受けない．
- [ ] 読み込みを実装する．個数は 1 以上の整数で，`long` に収まるものだけ．
- [ ] 見本のデータを直し，見本を読むテストに「コストが読める」を 1 件足す．
- [ ] ビルドとテスト → コミット `feat(core): 建設コストを読み込む`

### Task 3: Core の合計（重）

**Files:**
- Modify: `src/YuukaDev.FactoryPlanner.Core/Calculation/CalcResult.cs`，`PlanCalculator.cs`
- Test: `tests/YuukaDev.FactoryPlanner.Core.Tests/Calculation/` の合計のテスト

**Interfaces（Produces）:**
- `public sealed record BuildCostRow(string ProductId, long Quantity);`
- `public sealed record BuildCostTotal(ImmutableArray<BuildCostRow> Rows, long UnknownMachines)` と，空を表す `BuildCostTotal.Empty`
- `CalcResult` に `BuildCostTotal BuildCost` を足す（`Totals` の次）．`CalcResult` を作っている所を全部直す．

- [ ] テストを先に書く:
  - 2 台 × (A 40, B 20) と 3 台 × (A 10) → A 110，B 40．
  - 並びは個数の多い順，同じなら製品の ID の順（Ordinal）．
  - コストが不明な建物 3 台 → `UnknownMachines == 3`，行には入らない．空の配列の建物は，不明に数えない．
  - 手入力の箱だけの計画・空の計画 → 行なし，不明 0．
  - `int.MaxValue` 台 × 個数 3 でも，あふれずに足せる（`long`）．
- [ ] `CountTotals` と同じ機械の並び（口が出せた箱）で数える．
- [ ] ビルドとテスト → コミット `feat(core): 建設コストの合計を計算する`

### Task 4: アプリの画面（軽）

**Files:**
- Modify: `src/YuukaDev.FactoryPlanner.App/Panels/BalanceViewModel.cs`，`Views/BalanceView.xaml`
- Modify: `src/YuukaDev.FactoryPlanner.App/Panels/LeftListRows.cs`，`RecipeListViewModel.cs`，`Views/RecipeListView.xaml`
- Modify: `src/YuukaDev.FactoryPlanner.App/Localization/Texts.cs`
- Modify: `README.md`（機能の一覧に 1 行ずつ．英語と日本語），`CHANGELOG.md`（先頭に `## Unreleased` を足す．英語と日本語）
- Test: `tests/YuukaDev.FactoryPlanner.App.Tests/` の，右の欄と一覧のテスト

**Interfaces（Consumes）:** `CalcResult.BuildCost`，`Building.BuildCost`．

- [ ] 右の欄: 「合計」の下に「建設コスト」の欄を足す．行は 絵・製品の名前・個数（`#,0` の区切り）．`UnknownMachines > 0` のときだけ注記を出す．行も不明も無いときは，欄ごと出さない．
- [ ] 文言（`Texts.cs`．日本語／英語）:
  - `right.buildcost` = 「建設コスト」／"Construction cost"
  - `right.buildcost.unknown` = 「{0} 台はコストが不明です（MOD を新しくして書き出し直すと出ます）」／"Cost unknown for {0} machine(s). Update the mod and export again."
  - 一覧のアイコンのツールチップ = 製品の名前
- [ ] 建物の一覧: `BuildingRow` に 1 台あたりのコスト（絵のパス・名前・個数の並び）を足し，レシピの数の下に，小さい絵（16px）と個数を横に並べる（`WrapPanel`）．不明・空なら，その行を出さない．並びは個数の多い順．
- [ ] テスト（後からでよい）: 右の欄の行と注記の有無，言語を変えると名前が変わる，一覧の行に出る・出ない．
- [ ] ビルドとテスト → コミット `feat(app): 建設コストを，右の欄と建物の一覧に出す`

### Task 5: MOD がゲームから読む（重．本体が実装する）

**Files:**
- Modify: `mod/FactoryPlannerExport/GameReader.cs`

**Interfaces（Consumes）:** `RawBuilding.BuildCost`，`GameReader.Item(ProductProto, long)`．

- [ ] `NewBuilding` に建設コストを渡す．`MachineProto` と `IEntityProto` の `Costs` から，資材と個数を読む（メンバーの名前は，ビルドで確かめる）．`IEntityProto` でない建物は `null`．
- [ ] 資材の製品は `Item(…)` を通す（`_products` に足すため）．
- [ ] 読むときの例外は，その建物だけ `null` にして続ける（ゲームを止めない）．
- [ ] MOD をビルドする（`dotnet build mod/FactoryPlannerExport -c Release`．警告 0）．ゲームの中での確認は，作者が行う．
- [ ] コミット `feat(mod): 建物の建設コストを書き出す`

---

## 手で確かめること（最後に作者へ渡す）

- MOD を入れ直し，ゲームで書き出し直す．突き合わせの不一致が 0 件のまま．
- 建物を 2〜3 個選び，ゲームの建設メニューの数字と，アプリの一覧の数字を見比べる（難易度の設定でコストが変わるかどうかの確認を兼ねる）．
- 右の欄の合計と，古いデータを選んだときの注記を見る．
