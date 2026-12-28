# 集落の需要（1 段目） Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 人口などを入れると，集落に要る物の月あたりの量が分かるようにする（issue #9）．

**Architecture:** 書き出し MOD が集落のデータ（需要・食料・施設・病院・住宅）を `dataset.json` の `settlement` に書き，Core が読んで計算し，App の「集落」の画面に出す．入力は計画のファイルに保存する．

**Tech Stack:** C# / .NET 10（Core・App．WPF），netstandard2.0 相当の共有ソース（DatasetFormat・Export．MOD は net48），xUnit．

**Spec:** `docs/superpowers/specs/2026-12-29-settlement-design.md`（「1 段目」の節と，その前の「してはいけないこと」）

## Global Constraints

- JSON の形・項目の決まり・組み立てで落とすものは，設計書の「データの形」のとおり．`formatVersion` は 1 のまま．
- DatasetFormat と Export のソースは net48 でもコンパイルできること: `record`・`init`・`required`・`Index`/`Range`・`Span`・KeyValuePair の分解・`System.Text.Json` を使わない．
- テストと見本のデータは架空のものだけ．ゲームの名前・数字を入れない．
- 集落の情報の無い `dataset.json` と，集落の入力の無い `*.fplan` は，これまでどおり読める．
- 開いた計画の中身を，黙って消す・書き換えない（データに無い ID も残す）．
- コメントと docstring は日本語．句読点は「，」「．」．ソースは UTF-8（BOM なし）．
- ビルドは警告 0．コミットは Task ごと．`<型>(スコープ): タイトル` の日本語．`Co-Authored-By` などの行を付けない．
- ゲーム・ゲームのフォルダ・`%APPDATA%`・`%LOCALAPPDATA%\FactoryPlanner` に触らない．ビルドした EXE を起動しない．

## Review Focus

- 食料を 1 つも選んでいない区分があるとき，人口は「選んだ食料のある区分」だけで等分される（0 で割らない）．
- 人口 0・負・とても大きい数（10 億）でも，例外にならない．
- 計画に，データに無い住宅・食料・施設の ID が入っているとき，保存し直しても ID が消えない．
- 古い `dataset.json`（`settlement` なし）で「集落」を開いても，案内が出るだけで落ちない．
- 元に戻す・やり直しが，集落の入力にも効き，未保存の印が付く．

---

### Task 1（重）: 形式と書き出し

**Files:**
- Create: `src/YuukaDev.FactoryPlanner.DatasetFormat/SettlementDto.cs`
- Modify: `src/YuukaDev.FactoryPlanner.DatasetFormat/DatasetFields.cs`，`DatasetDto.cs`，`DatasetJsonWriter.cs`
- Modify: `src/YuukaDev.FactoryPlanner.Export/DatasetAssembler.cs`
- Test: `tests/YuukaDev.FactoryPlanner.Core.Tests/Datasets/DatasetJsonWriterTests.cs`，`tests/YuukaDev.FactoryPlanner.Core.Tests/Export/DatasetAssemblerTests.cs`

**Interfaces:**
- Consumes: `RawSnapshot.Settlement : RawSettlement?`（`src/YuukaDev.FactoryPlanner.Export/RawSettlement.cs`．作成済み．変えない）
- Produces: `DatasetDto.Settlement : SettlementDto?`（null なら項目を書かない）．`SettlementDto` と，その子の DTO（設計書の JSON と 1 対 1）．項目名の定数は `DatasetFields` に足す．

- [ ] テストを先に書く（書き出し）: 集落ありの DTO → 設計書の JSON の形・並び・省く項目（`icon`・`input`・`output`・`electricityKwPerPop`・`landfill…`）．`Settlement` が null → `settlement` の項目なし．
- [ ] テストを先に書く（組み立て）: 設計書の「組み立てで落とすもの」の 1 行ごとに 1 件．落としたときに報告の行が出ること．集落で使う製品が `products` に入ること．電力の施設は `input` なしで `electricityKwPerPop` に入ること．`RawSnapshot.Settlement` が null → `DatasetDto.Settlement` は null．
- [ ] 実装する．名前（`names`）・`mod`・`icon` は，建物と同じ作り方に合わせる．
- [ ] `dotnet build FactoryPlanner.slnx` 警告 0，`dotnet test --project tests/YuukaDev.FactoryPlanner.Core.Tests` 全部通る．コミット．

### Task 2（重）: 読み込みと，データの型

**Files:**
- Create: `src/YuukaDev.FactoryPlanner.Core/Datasets/Settlement.cs`
- Modify: `src/YuukaDev.FactoryPlanner.Core/Datasets/Dataset.cs`，`DatasetReader.cs`
- Modify: `tests/data/sample/dataset.json`（作り物の集落のデータを足す）
- Test: `tests/YuukaDev.FactoryPlanner.Core.Tests/Datasets/DatasetReaderTests.cs`，`SampleDatasetTests.cs`

**Interfaces:**
- Produces（名前空間 `YuukaDev.FactoryPlanner.Core.Datasets`）:

```csharp
public enum PopNeedKind { Food, Healthcare, Other }
public sealed record PopNeed(string Id, LocalizedNames Names, PopNeedKind Kind, Rational Unity,
    Rational ConsumptionMultiplier, Rational UnityMultiplier);
public sealed record FoodCategory(string Id, LocalizedNames Names, bool HasHealthBenefit);
public sealed record Food(string ProductId, string CategoryId, Rational PerHundredPopsPerMonth, Rational Unity);
public sealed record SettlementFlow(string ProductId, Rational PerPopPerMonth);
public sealed record SettlementModule(string Id, LocalizedNames Names, string? ModId, string? Icon, bool? IsUnlocked,
    string NeedId, SettlementFlow? Input, SettlementFlow? Output, Rational ElectricityKwPerPop);
public sealed record Hospital(string Id, LocalizedNames Names, string? ModId, string? Icon, bool? IsUnlocked,
    string NeedId, ImmutableArray<string> SupplyProductIds, Rational PerHundredPopsPerMonth);
public sealed record NeedIncrease(string NeedId, Rational Percent);
public sealed record UnityIncrease(ImmutableArray<string> NeedIds, Rational Percent);
public sealed record Housing(string Id, LocalizedNames Names, string? ModId, string? Icon, bool? IsUnlocked,
    int Capacity, ImmutableArray<NeedIncrease> NeedsIncreases, ImmutableArray<UnityIncrease> UnityIncreases);
public sealed record SettlementData(ImmutableArray<PopNeed> Needs, ImmutableArray<FoodCategory> FoodCategories,
    ImmutableArray<Food> Foods, ImmutableArray<SettlementModule> Modules, ImmutableArray<Hospital> Hospitals,
    ImmutableArray<Housing> Housing, string? LandfillProductId, Rational? LandfillPerPopPerMonth);
```

- `Dataset.Settlement : SettlementData?`（`settlement` が無ければ null）．`Dataset` のコンストラクタは，いまの呼び出しが壊れないように足す（既定値つきの引数か，初期化子）．

- [ ] テストを先に書く: `settlement` なし → null．全部そろった例 → 値が合う．配列の欠け → 空として読む．おかしい要素（ID が空，製品・需要・区分が見つからない，量が負・数でない）→ その要素だけ読み飛ばし，警告が 1 件ずつ出る（ほかの要素は残る）．知らない `kind` → `Other`．倍率の欠け → 1．
- [ ] 実装する．警告の出し方は，建設コストのとき（`DatasetReader` のいまの作り）に合わせる．
- [ ] 見本のデータに，作り物の集落を足す: 需要 4 つ以上（食料・医療・ほか 2 つ．倍率が 1 でないものを 1 つ），食料の区分 2 つと食料 3 つ（片方の区分に 2 つ），施設 3 つ（出す製品のあるもの 1 つ，電力のもの 1 つ），病院 1 つ（医療品 2 つ），住宅 2 つ（増加率のあるもの 1 つ），ごみ．製品は，足りなければ `products` に足す．`SampleDatasetTests` に，読めることの確認を足す．
- [ ] ビルド警告 0，Core のテスト全部通る．コミット．

### Task 3（重）: 計算と，計画のファイル

**Files:**
- Create: `src/YuukaDev.FactoryPlanner.Core/Settlements/SettlementInput.cs`，`SettlementCalculator.cs`
- Modify: `src/YuukaDev.FactoryPlanner.Core/Plans/Plan.cs`，`PlanEdits.cs`，`PlanFile.cs`
- Test: `tests/YuukaDev.FactoryPlanner.Core.Tests/Settlements/SettlementCalculatorTests.cs`，`Plans/PlanFileTests.cs`，`Plans/PlanEditsTests.cs`

**Interfaces:**
- Consumes: Task 2 の型．
- Produces（名前空間 `YuukaDev.FactoryPlanner.Core.Settlements`）:

```csharp
/// 集落の入力．値で比べられる（中身が同じなら等しい）．
public sealed record SettlementInput(long Population, string? HousingId, ImmutableSortedSet<string> FoodProductIds,
    ImmutableSortedDictionary<string, string> ModuleByNeed, string? HospitalId, string? MedicalProductId)
{
    public static SettlementInput Empty { get; }   // 人口 0・ほかは無し
    public bool IsEmpty { get; }
}
public sealed record SettlementConsumption(string ProductId, string NeedId, Rational PerMonth);
public sealed record SettlementProduction(string ProductId, string? NeedId, Rational PerMonth);   // ごみは NeedId が null
public sealed record SettlementResult(ImmutableArray<SettlementConsumption> Consumption,
    ImmutableArray<SettlementProduction> Production, Rational ElectricityKw, ImmutableArray<string> UnknownIds)
{
    public static SettlementResult Empty { get; }
}
public static class SettlementCalculator
{
    public static SettlementResult Calculate(SettlementData data, SettlementInput input);
}
```

- `Plan` に `public SettlementInput Settlement { get; init; } = SettlementInput.Empty;` を足す（コンストラクタは変えない．`with` で引き継がれる）．
- `PlanEdits.SetSettlement(Plan plan, SettlementInput input) : Plan`（同じ内容なら，同じ `plan` を返す）．
- `PlanFile`: `settlement` を，`IsEmpty` でなければ書く: `{ "population": 0, "housing": "…", "foods": ["…"], "modules": { "需要の ID": "施設の ID" }, "hospital": "…", "medicalProduct": "…" }`（null は書かない）．無ければ `Empty` として読む．形式の版は変えない．

計算の式は，設計書の「計算（Core）」のとおり．決めること:
- 人口が 0 以下なら，結果は空（負は 0 として扱う）．
- `SettlementInput` の等しさは中身で比べる（`ImmutableSortedSet` などは既定で参照の比較なので，`Equals`/`GetHashCode` を書く）．
- 消費は「製品 × 需要」ごとに 1 行．並びは，需要の ID → 製品の ID．
- 住宅の増加率は，百分率（10 なら 1.1 倍）．住宅が無い・データに無い → 増加なし．
- データに無い ID（住宅・食料・施設・病院・医療品・需要）は数えず，`UnknownIds` に入れる（重ねない．並びは文字コード順）．
- 病院を選んで医療品が無いとき・医療品がその病院の一覧に無いとき → 数えず，その ID を `UnknownIds` に入れる（医療品が null なら何もしない）．
- ごみは，`LandfillProductId` と `LandfillPerPopPerMonth` の両方があるときだけ，`Production` に 1 行（`NeedId` は null）．

- [ ] テストを先に書く（計算）: 区分の等分（2 区分・片方に 2 食料 → 人口/2/2 と 人口/2）．食料を選んでいない区分は数に入れない．倍率と住宅の増加率が掛かる．施設の入れる量・出す量・電力．病院．ごみ．人口 0・負・10 億．何も選ばない → 空．データに無い ID → `UnknownIds`．
- [ ] テストを先に書く（計画）: `settlement` の往復．無いファイル → `Empty`．`Empty` → 項目を書かない．データに無い ID もそのまま残る．`SetSettlement` で同じ内容 → 同じインスタンス．`PlanHistory` で元に戻せる．
- [ ] 実装する．
- [ ] ビルド警告 0（App も含めて solution 全体），Core のテスト全部通る，カバレッジ 80% の閾値を通る．コミット．

### Task 4（重）: 画面

**Files:**
- Create: `src/YuukaDev.FactoryPlanner.App/Panels/SettlementViewModel.cs`，`src/YuukaDev.FactoryPlanner.App/Views/SettlementView.xaml`(+`.cs`)
- Modify: `src/YuukaDev.FactoryPlanner.App/MainWindow.xaml`，`Shell/MainViewModel.cs`，`Localization/Texts.cs`，`State/PlannerState.cs`（要れば）
- Test: `tests/YuukaDev.FactoryPlanner.App.Tests/Panels/SettlementTests.cs`，`Views/SettlementViewTests.cs`

**Interfaces:**
- Consumes: Task 2・3 の型，`PlannerState`（`Plan`・`Dataset`・`Apply`・`Refreshed`・`ProductName`・`ProductIconPath`），`PlanEdits.SetSettlement`．
- Produces: `MainViewModel.Settlement : SettlementViewModel`，`MainViewModel.IsSettlementPage : bool`（中央の切り替え）．

画面は，設計書の「画面」のとおり．決めること:
- 中央の欄の上に「計画｜集落」の切り替え（`x:Name="PageTabs"`）．「集落」のときは，箱と線の編集の代わりに `SettlementView` を出す（左と右の欄はそのまま）．切り替えは計画に保存しない．
- 入力を変えるたびに `State.Apply(PlanEdits.SetSettlement(...))`．元に戻すと，画面の入力も戻る．
- 人口の欄は，確定（Enter・フォーカスが外れる）で反映．数でない・負は，元の値に戻す．上限は 1,000,000,000．
- 食料は区分ごとに見出しを付けて並べる．需要は，食料以外を 1 行ずつ（チェック + 施設の選択．施設が 1 つなら選択は出さない）．医療は，病院と医療品の選択．
- 結果は，「食料」「水・電力など」（食料・医療以外の需要と電力）「医療」「出てくる物」の順．量の書き方は，右の欄の収支と同じ（`AmountText`）．行が無い区分は出さない．
- 解放していないものには「未解放」の印．データに無い ID は「不明: ID」として行に残し，外せるようにする．
- データに集落の情報が無いときは，入力を出さず，案内の文だけを出す．
- 文言は `Texts.cs` に日本語と英語．キーは `settlement.` で始める．

- [ ] ViewModel のテストを先に書く: 入力を変えると計画と結果が変わる／元に戻すと入力が戻る／言語を変えると名前が変わる／集落の情報なしの案内／データに無い ID の行／人口の欄のおかしい入力．
- [ ] View のテスト（いまの `BalanceViewTests`・`ViewHost` の流儀）: 切り替えで出る・消える，結果の行が出る，バインドのエラーが無い．スクリーンショットを `WindowShot` で 1 枚残す．
- [ ] 実装する．モーダルの窓を出さない．
- [ ] ビルド警告 0，solution 全体のテストが通る．コミット．

### Task 5（軽）: 文書

**Files:**
- Modify: `README.md`（機能の一覧に 1 行ずつ．英語と日本語），`CHANGELOG.md`（次の版の節），`docs/superpowers/specs/2026-12-29-settlement-design.md`（実機で確かめた結果）

- [ ] 文書を直す．新しいテストは要らない．コミット．

---

## 申し送り

- MOD の読み取り（`mod/FactoryPlannerExport/GameReader.cs` の「集落」の節）と `RawSettlement.cs` は，計画の前に本体が書いた（ゲームの型はコンパイルで確かめた．実機ではまだ動かしていない）．
- 実機の確認（作者）: MOD の入れ直し → 書き出し → 集落の画面の月あたりの消費と見比べる．
