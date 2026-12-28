# 自動で組む（2 段目） Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 製品と月あたりの量から，工程（建物 × レシピ）を選んで，機械の台数つきのラインを出す（issue #10）．

**Architecture:** Core に，工程の一覧（`ProcessCatalog`）と，連立方程式で台数を解く `ChainSolver` を足す．入力（目標と選択）は計画に保存する．App の「ライン」のページが結果を出し，「計画に入れる」で箱と線に変える．

**Tech Stack:** C# / .NET 10，WPF，xUnit．数は `Rational`（有理数）．

**Spec:** `docs/superpowers/specs/2026-12-29-settlement-design.md` の「2 段目: 目標の量から，生産ラインを自動で組む（#10）」と，冒頭の「してはいけないこと」

## Global Constraints

- 解き方・既定の工程の選び方・出力の中身は，設計書の「入力」「解き方」「出力」のとおり．
- 電力は，仮の製品 ID `@electricity`（単位 kW）として扱う．
- 労働者と建設コストは「建てる数」（小数の台数の切り上げ）で，電力は小数の台数で数える．
- 選択の無い `*.fplan` は，これまでどおり読める．データに無い ID も消さない．
- テストのデータは架空のものだけ．コメントと docstring は日本語（「，」「．」）．ソースは UTF-8（BOM なし）．
- ビルドは警告 0．コミットは Task ごと．`<型>(スコープ): タイトル` の日本語．`Co-Authored-By` などの行を付けない．
- ゲーム・`%APPDATA%`・`%LOCALAPPDATA%\FactoryPlanner` に触らない．ビルドした EXE を起動しない．

## Review Focus

- 循環（A を作るのに B が要り，B を作るのに A が要る）で，止まらずに答えか「計算できません」が返る．
- 副産物が需要より多いとき，その製品の工程は 0 台になり，余りが「余る物」に出る（負の台数にならない）．
- 1 つの工程が 2 つの製品に割り当てられているとき，台数は多いほうに合い，もう片方は余りに出る．
- 選択に，データに無い建物・レシピが入っていても落ちない（気づきに出る．保存し直しても消えない）．
- 工程が 100 個くらいあっても，画面が固まらない（1 回の計算が 1 秒以内）．

---

### Task 1（重）: 工程の一覧と，解く部分

**Files:**
- Create: `src/YuukaDev.FactoryPlanner.Core/Chains/ChainTypes.cs`，`ProcessCatalog.cs`，`ChainSolver.cs`
- Test: `tests/YuukaDev.FactoryPlanner.Core.Tests/Chains/ProcessCatalogTests.cs`，`ChainSolverTests.cs`

**Interfaces（名前空間 `YuukaDev.FactoryPlanner.Core.Chains`）:**

```csharp
public static class ChainProducts { public const string Electricity = "@electricity"; }

/// 工程の名前．機械のレシピなら，建物の ID とレシピの ID．
public sealed record ProcessKey(string BuildingId, string RecipeId);

/// 1 台あたり月あたりの量．
public sealed record ChainRate(string ProductId, Rational PerMachine);

public sealed record ChainProcess(ProcessKey Key, ImmutableArray<ChainRate> Inputs, ImmutableArray<ChainRate> Outputs,
    int? Workers, ImmutableArray<BuildCostItem>? BuildCost, bool? IsUnlocked, bool IsMachineRecipe);

public sealed class ProcessCatalog
{
    public static ProcessCatalog FromDataset(Dataset dataset, bool unlockedOnly);
    public ProcessCatalog With(IEnumerable<ChainProcess> more);          // 3 段目で農場を足すため
    public ChainProcess? Find(ProcessKey key);                           // 「解放済みだけ」で外したものも見つかる
    public ImmutableArray<ChainProcess> Producers(string productId);     // 既定の順（設計書）で並ぶ．先頭が既定
    public ImmutableArray<ChainProcess> Consumers(string productId);     // データの中の順
}

public sealed record ChainTarget(string ProductId, Rational PerMonth);

/// 値で比べられる（中身が同じなら等しい）．
public sealed record ChainInput(ImmutableList<ChainTarget> Targets, ImmutableSortedDictionary<string, ProcessKey> Choices)
{
    public static ChainInput Empty { get; }
    public bool IsEmpty { get; }
}

public sealed record ChainFlow(string ProductId, Rational PerMonth);

public sealed record ChainStep(ChainProcess Process, Rational Machines, long Built, int Depth,
    ImmutableArray<string> AssignedProductIds, ImmutableArray<ChainFlow> Inputs, ImmutableArray<ChainFlow> Outputs);

public enum ChainIssueKind { NoProducer, UnknownChoice, Unsolvable }
public sealed record ChainIssue(ChainIssueKind Kind, string? ProductId, ProcessKey? Process);

public sealed record ChainTotals(long Built, long Workers, Rational ElectricityConsumedKw, Rational ElectricityGeneratedKw,
    BuildCostTotal BuildCost);

public sealed record ChainResult(ImmutableArray<ChainStep> Steps, ImmutableArray<ChainFlow> External,
    ImmutableArray<ChainFlow> Surplus, ChainTotals Totals, ImmutableArray<ChainIssue> Issues)
{
    public static ChainResult Empty { get; }
    public bool IsSolved { get; }   // Unsolvable の気づきが無い
}

public static class ChainSolver
{
    /// supplies は，外から入ってくる製品（4 段目で使う）．無ければ null．
    public static ChainResult Solve(ProcessCatalog catalog, ChainInput input, IReadOnlyList<ChainFlow>? supplies = null);
}
```

決めること:
- `FromDataset`: 工程の入力・出力は，`PortLookup.RecipePorts(recipe, direction, 1)` の 1 台あたりの量から作る（量の決まっていないレシピは，工程にしない）．`Recipe.ElectricityKw` が正なら入力に，`GeneratedKw` が正なら出力に，`@electricity` を足す．`IsMachineRecipe` は真．
- `Producers`/`Consumers` は，「解放済みだけ」のときは未解放（建物かレシピが `false`）を外す．`Find` は外さない．
- 同じ製品が入力と出力の両方にある工程は，差し引き（出力 − 入力）が正なら作る側，負なら使う側としてだけ候補に入れる．0 なら入れない．
- 目標に同じ製品が 2 回あれば，足し合わせる．量が 0 以下の目標は無視する．
- 選択の工程が見つからない → `UnknownChoice` を出し，その製品は選択が無いものとして扱う．選択の工程がその製品を入力にも出力にも持たない → 同じ．
- 目標の製品に候補が無い → `NoProducer`．その製品は「外から要る物」に出る．
- `Unsolvable` のとき: `Steps`・`External`・`Surplus` は空，`Totals` は 0．
- `External` に `@electricity` が出るのは，使う電力が発電より多いとき（その差）．`Totals` の電力は，工程の入出力の合計（差し引かない）．
- 0 台になった工程も `Steps` に残す（`Machines` 0，`Built` 0）．
- `Depth`: 目標の工程が 0．工程の入力・出力の先にある工程は +1．複数からたどれる工程は，いちばん深い値（循環は，最初にたどった値で止める）．供給から始まる工程は 0．
- 建設コストの合計は，`BuildCostTotal`（`Core.Calculation`．いまある型）を使う．コストが不明の工程は，`UnknownMachines` に建てる数を足す．

- [ ] テストを先に書く（一覧）: 1 台あたりの量（所要時間の換算・`IsRate`），電力の入力と出力，量の決まっていないレシピは無い，既定の順（解放 → 最初の出力 → 量 → データの順），「解放済みだけ」，`With`．
- [ ] テストを先に書く（解く）: 1 段（目標だけ）／2 段（入力を「作る」）／選択なしの入力は外から／副産物の戻し（副産物が，別の工程の入力を減らす）／副産物が需要より多い → 0 台と余り／1 工程に 2 製品 → 多いほうに合う／循環（一部を戻す．答えが出る）／解けない循環 → `Unsolvable`／「処理する」（余りを使い切る工程）／供給と処理／電力を「作る」／`NoProducer`／`UnknownChoice`／同じ製品の目標 2 つ／合計（切り上げ・労働者・電力・建設コスト）／工程 100 個の鎖が 1 秒以内．
- [ ] 実装する．
- [ ] ビルド警告 0，Core のテスト全部通る，カバレッジ 80% の閾値を通る．コミット．

### Task 2（重）: 計画への保存と，「計画に入れる」

**Files:**
- Create: `src/YuukaDev.FactoryPlanner.Core/Chains/ChainToPlan.cs`
- Modify: `src/YuukaDev.FactoryPlanner.Core/Plans/Plan.cs`，`PlanEdits.cs`，`PlanFile.cs`
- Test: `tests/YuukaDev.FactoryPlanner.Core.Tests/Chains/ChainToPlanTests.cs`，`Plans/PlanFileTests.cs`，`Plans/PlanEditsTests.cs`

**Interfaces:**
- `Plan` に `public ChainInput Chain { get; init; } = ChainInput.Empty;`（`Plan.Settlement` と同じやり方）．
- `PlanEdits.SetChain(Plan plan, ChainInput input) : Plan`（同じ内容なら同じ `plan`）．
- `PlanFile`: `chain` を，`IsEmpty` でなければ書く（形は設計書）．無ければ `Empty`．おかしい要素は，その要素だけ読み飛ばす．
- `ChainToPlan.Append(Plan plan, ChainResult result, Func<string, string>? manualTitle = null) : Plan`
  - `Built` が 1 以上の工程を箱にする．機械のレシピは `MachineNode`（台数 = `Built`），それ以外は `ManualNode`（題は `manualTitle(BuildingId)`．無ければ `BuildingId`．入出力は月あたりの量．`@electricity` は入れない）．
  - 線: 工程の入力の製品が，別の工程に「作る」で割り当てられていれば，その工程の出口から引く．「処理する」も同じ向き（余りの出口 → 処理の入口）．`PlanEdits.CanAddLink` が偽なら引かない．
  - 置く場所: X = `−Depth × 340`，Y = いまある箱のいちばん下 + 300 から，同じ深さの中で 220 ずつ下へ．箱が無ければ Y は 0 から．
  - `result.IsSolved` が偽・工程が無いときは，同じ `plan` を返す．
- `ChainAuto.MakeAll(ProcessCatalog catalog, ChainInput input, IReadOnlyList<ChainFlow>? supplies = null) : ChainInput`（`Chains/ChainAuto.cs`）
  - 「外から要る物」を量の大きい順に 1 つずつ，作る候補の先頭を選択に足して解き直す．足すと `Unsolvable` になる選択は足さない．足せるものが無くなるまで繰り返す．
  - Task 1 の実装で分かったこと: 増えない循環の製品を両方「作る」にすると解けなくなる．そのための安全策．

- [ ] テストを先に書く．`chain` の往復・無いファイル・データに無い ID が残る・おかしい要素／`SetChain`／`Append` の箱の数・台数・線・位置・手入力の箱・解けていない結果．
- [ ] 実装する．ビルド警告 0（solution 全体），Core のテスト全部通る．コミット．

### Task 3（重）: 「ライン」のページ

**Files:**
- Create: `src/YuukaDev.FactoryPlanner.App/Panels/ChainViewModel.cs`，`src/YuukaDev.FactoryPlanner.App/Views/ChainView.xaml`(+`.cs`)
- Modify: `src/YuukaDev.FactoryPlanner.App/MainWindow.xaml`，`Shell/MainViewModel.cs`，`Localization/Texts.cs`
- Test: `tests/YuukaDev.FactoryPlanner.App.Tests/Panels/ChainTests.cs`，`Views/ChainViewTests.cs`

**Interfaces:**
- Consumes: Task 1・2 の型．1 段目の「計画｜集落」の切り替え（`MainViewModel` のページの持ち方）に「ライン」を足す．
- Produces: `MainViewModel.Chain : ChainViewModel`．`ChainViewModel` は，あとで集落のページからも使えるように，「目標をどこから取るか」を差し替えられる作りにする（4 段目）．

画面は，設計書の「画面」のとおり．決めること:
- 目標の製品を選ぶ欄は，名前で絞り込めるコンボボックス（作る候補のある製品だけ）．量の欄は，確定（Enter・フォーカスが外れる）で反映．おかしい入力は元に戻す．
- 編集は全部 `State.Apply(PlanEdits.SetChain(...))`．元に戻すと画面も戻る．
- 工程の行の選択欄: その製品の `Producers`（処理なら `Consumers`）．表示は「建物の名前 · 入力の名前の列」．先頭に「外から入れる」（処理なら「そのまま余らせる」）．
- 電力（`@electricity`）の名前は文言で出す．絵は無し．単位は kW．
- 計算は，計画・データ・「解放済みだけ」・言語が変わったときにやり直す．
- 気づき（`Issues`）は，結果の上に 1 行ずつ出す．
- 「全部作る」は `ChainAuto.MakeAll` を使う．結果が `Unsolvable` のときも，目標の一覧・「全部外から」・元に戻すは使えること（結果の欄だけが「計算できません」になる）．
- 文言のキーは `chain.` で始める（日本語と英語）．

- [ ] ViewModel のテストを先に書く: 目標を足す・量を変える・消す／「作る」「外から」／候補を替える／「全部作る」「全部外から」／「計画に入れる」で箱が増えてページが移る／元に戻す／言語／気づき．
- [ ] View のテスト（いまの流儀）: 行が出る，バインドのエラーが無い，スクリーンショット 1 枚．
- [ ] 実装する．ビルド警告 0，solution 全体のテストが通る．コミット．

### Task 4（軽）: 文書

- [ ] `README.md`（機能に 1 行．英語と日本語），`CHANGELOG.md`．コミット．
