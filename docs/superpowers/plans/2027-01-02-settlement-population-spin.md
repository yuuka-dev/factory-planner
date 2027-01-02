# 集落の人口の既定と上下ボタン Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 「集落」のページの人口の既定を，書き出したときのゲームの人口にし，台数と人口の欄に上下のボタンを付ける．

**Architecture:** MOD が `settlement.currentPopulation` を書き，Core の読み手が `SettlementData.CurrentPopulation` に入れる（ごみの製品 `landfillProduct` と同じ通り道）．App は，計画の集落の入力が空の間だけ，人口を既定にした「使う入力」を画面で使う（計画には書かない）．上下の計算は，画面を知らない純粋な関数にして，ボタンは命令を呼ぶだけにする．

**Tech Stack:** C#（.NET 11），WPF，xunit.v3．MOD は net48．

**Spec:** `docs/superpowers/specs/2027-01-02-settlement-population-spin-design.md`（issue #30）．ふるまいの決まりは，設計書が正．

## Global Constraints

- してはいけないこと: 集落のページを開いただけで計画を変える（未保存の印，履歴）／データセットの形式の版を上げる／ほかの数字の欄にボタンを付ける．
- してはいけないこと（作業の決まり）: `%LOCALAPPDATA%\FactoryPlanner` に書く／外部へ通信する（NuGet の復元は可）／ビルドした EXE を起動する／`tools\install.ps1` を動かす／ゲームを起動する／テストでモーダルの窓を出す／ゲームの ID・名前・数字・画像をテストや見本に入れる（見本は `Sample_…` だけ）／本体の DLL を逆コンパイルする（名前と引数は，コンパイルの結果で確かめる）．
- 警告 0（`TreatWarningsAsErrors`）．コメントと docstring は日本語．句読点は「，」「．」．`.cs` と `.xaml` は UTF-8（BOM なし）．
- 画面の文言は `Localization/Texts.cs` だけに置く（日本語と英語）．色は，テーマのブラシ（`DynamicResource`）だけを使う．
- ブランチは `feature/30-settlement-population-spin`．コミットは Task ごと．`<型>(スコープ): タイトル`，日本語，本文の末尾に `Refs #30`．`Co-Authored-By` や「Generated with」の行を付けない．push しない．
- 版は上げない．
- 確認のコマンド: `dotnet build FactoryPlanner.slnx`（警告 0・エラー 0），`dotnet test --solution FactoryPlanner.slnx --no-build`（全部通る）．MOD は `dotnet build mod\FactoryPlannerExport\FactoryPlannerExport.csproj`（本体の DLL は，この PC にある）．
- Task の重さ: 「重」はテストを先に書く．「軽」は後から．
- レビュー: Task が 3 つなので，最後のブランチ全体の 1 回だけ．

## Review Focus

1. **古いデータセット（`currentPopulation` が無い）**: いまと同じ動き（人口 0）．読み手は警告を出さない．
2. **`currentPopulation` が負・小数・文字・桁外れ**: 無いものとして扱い，読み込みは続ける（警告を 1 つ）．`AmountText.MaxPopulation` を超える値は，その上限に丸める．
3. **使う入力のまま，人口のほかを変える**（住宅や食料）: 計画に入る入力に，既定の人口も入っている．
4. **タブの切り替え・元に戻す・データセットの入れ替え**: 欄の表示が，そのときの使う入力に合う（前のタブの数字が残らない）．
5. **上限・下限での上下**: 計画を変えず，履歴も増やさない．

---

### Task 1: 今の人口を書き出して読む（MOD・形式・Core）【軽】

**Files:**
- Modify: `src/YuukaDev.FactoryPlanner.DatasetFormat/DatasetFields.cs`，`SettlementDto.cs`，`DatasetJsonWriter.cs`
- Modify: `src/YuukaDev.FactoryPlanner.Export/RawSettlement.cs`，`DatasetAssembler.Settlement.cs`
- Modify: `mod/FactoryPlannerExport/GameReader.cs`（`ReadLandfill` の並びに，読む段を 1 つ足す）
- Modify: `src/YuukaDev.FactoryPlanner.Core/Datasets/Settlement.cs`，`DatasetReader.Settlement.cs`
- Test: いまある，集落の書き出しと読み込みのテストに足す（`landfillProduct` のテストの隣）

**Interfaces:**
- Produces: `DatasetFields.CurrentPopulation = "currentPopulation"`／`SettlementDto.CurrentPopulation : long?`／`RawSettlement.CurrentPopulation : long?`／`SettlementData.CurrentPopulation : long?`（無ければ null．0 以上，`1_000_000_000` 以下）．

- [ ] **Step 1:** `landfillProduct` が RawSettlement → SettlementDto → JSON → `SettlementData` と通る道を読み，同じ形で `currentPopulation` を足す．null のときは JSON に書かない．
- [ ] **Step 2:** 読み手: 0 以上の整数だけを受ける．上限を超えたら上限にする．負・小数・数でない値は null にして，警告を 1 つ足す．項目が無ければ，警告なしで null．
- [ ] **Step 3:** MOD: `SettlementsManager.GetTotalPopulation()` の値を入れる段（`Step("集落の今の人口", …)`）を足す．`SettlementsManager` は `DependencyResolver` から取る（取れなければ，その段だけ失敗として報告し，ほかは続ける．いまの `Step` の作りに合わせる）．戻り値の型は，コンパイルで確かめる．
- [ ] **Step 4:** テスト: 書く（null は書かない・値は書く），読む（Review Focus の 1・2 の全部）．
- [ ] **Step 5:** `dotnet build FactoryPlanner.slnx`，MOD のビルド，テスト．コミット `feat(dataset): 書き出したときの人口を，データセットに入れる`．

### Task 2: 集落のページが，今の人口を既定に使う（App）【重】

**Files:**
- Create: `src/YuukaDev.FactoryPlanner.Core/Settlements/SettlementDefaults.cs`
- Modify: `src/YuukaDev.FactoryPlanner.App/Panels/SettlementViewModel.cs`
- Test: `tests/YuukaDev.FactoryPlanner.Core.Tests`（`SettlementDefaults`），`tests/YuukaDev.FactoryPlanner.App.Tests`（`SettlementViewModel` のテストに足す）

**Interfaces:**
- Consumes: `SettlementData.CurrentPopulation`（Task 1）．
- Produces: `public static SettlementInput SettlementDefaults.Effective(SettlementInput input, long? currentPopulation)` — `input.IsEmpty` かつ `currentPopulation >= 1` のとき `input with { Population = currentPopulation }`，ほかは `input` をそのまま返す．

- [ ] **Step 1（テストを先に）:** `SettlementDefaults.Effective`: 空 + 1234 → 人口 1234／空 + null → 空／空 + 0 → 空／人口 0 で住宅だけ入れた入力 + 1234 → そのまま（人口 0）／人口 50 + 1234 → そのまま．
- [ ] **Step 2（テストを先に）:** `SettlementViewModel`: （a）今の人口 1234 のデータで，空の計画 → `PopulationText == "1234"`，必要量が人口 1234 で出る，`state.Plan.Settlement.IsEmpty` のまま，履歴は増えない．（b）その状態で住宅を選ぶ → 計画の入力が「人口 1234 + その住宅」．（c）その状態で人口を 500 にして確定 → 計画の人口 500．（d）今の人口の無いデータ → いまと同じ（"0"）．（e）別のタブ（人口 80 を入れてある）へ切り替え → "80"，空のタブへ戻る → "1234"．（f）（b）のあと元に戻す → 計画は空，表示は "1234"．（g）ページの操作（ラインへ送る，食料を替える など，`Plan.Settlement` を読んで動くもの）は，使う入力で動く．
- [ ] **Step 3:** `SettlementViewModel` の `Input`（計画の集落の入力を返している所）を，`SettlementDefaults.Effective(_state.Plan.Settlement, Data?.CurrentPopulation)` にする．`Apply(Input with { … })` はそのままで，既定の人口が一緒に入る．`_state.Plan.Settlement` を直接読んでいる所を全部見て，画面と操作に使うものは `Input` に替える（「替える」の知らせの見張りのように，計画そのものを見るべき所は替えない．替えなかった所は，報告に理由を書く）．
- [ ] **Step 4:** ページの外で `Plan.Settlement` を使って計算している所（ライン，収支など）を `git grep -n "\.Settlement" -- src` で洗い，既定の人口が要る所が無いかを確かめる．集落のページの入力が空の計画は「集落を使っていない計画」なので，ページの外は変えない．食い違いがあれば，直さずに報告する．
- [ ] **Step 5:** ビルドとテスト．コミット `feat(app): 集落の人口の既定を，書き出したときの人口にする`．

### Task 3: 台数と人口の欄に，上下のボタンを付ける（App）【重】

**Files:**
- Create: `src/YuukaDev.FactoryPlanner.App/State/SpinStep.cs`
- Modify: `src/YuukaDev.FactoryPlanner.App/Editor/NodeViewModel.cs`，`EditorViewModel.cs`，`Panels/SettlementViewModel.cs`
- Modify: `src/YuukaDev.FactoryPlanner.App/Themes/Controls.xaml`（ボタンの見た目），`Views/EditorView.xaml`（207 行あたりの台数の欄），`Views/SettlementView.xaml`（`PopulationBox`）
- Modify: `src/YuukaDev.FactoryPlanner.App/Localization/Texts.cs`（ツールチップ「増やす」「減らす」）
- Modify: `README.md`，`CHANGELOG.md`（いまの書き方に合わせて，英語と日本語）
- Test: `tests/YuukaDev.FactoryPlanner.App.Tests`

**Interfaces:**
- Produces:
  - `internal static class SpinStep`
    - `public static int Count(int current, int direction)` — `direction` は +1 か −1．`current + direction` を，1〜`AmountText` の台数の上限に収める．
    - `public static long Population(long current, int direction)` — +1 は「`current` より大きい最小の 10 の倍数」，−1 は「`current` より小さい最大の 10 の倍数」．0〜`AmountText.MaxPopulation` に収める．
  - `NodeViewModel.IncreaseCountCommand`／`DecreaseCountCommand`，`SettlementViewModel.IncreasePopulationCommand`／`DecreasePopulationCommand`（`ICommand`）．

- [ ] **Step 1（テストを先に）:** `SpinStep.Count`: 1,+1→2／1,−1→1／上限,+1→上限．`SpinStep.Population`: 1234,+1→1240／1234,−1→1230／1240,+1→1250／1240,−1→1230／0,−1→0／5,−1→0／`MaxPopulation`,+1→`MaxPopulation`／`MaxPopulation − 3`,+1→`MaxPopulation`．
- [ ] **Step 2（テストを先に）:** VM: 台数 3 の箱で上 → 計画の台数 4，履歴 +1／台数 1 で下 → 計画も履歴も変わらない／欄に "7" を打ちかけて上 → 8／欄に "abc" で上 → 計画の値 + 1／台数を変えられない箱では `CanExecute` が偽．人口 1234 で上 → 1240，履歴 +1／人口 0 で下 → 変わらない／欄に "95" を打ちかけて下 → 90／空の計画で今の人口 1234（Task 2 の使う入力）から上 → 計画の人口 1240．
- [ ] **Step 3:** 命令を作る．もとの値は，欄の文字が `AmountText.TryParseCount`／`TryParsePopulation` で読めればその値，読めなければ計画の値（人口は Task 2 の `Input`）．結果が計画の値と同じなら，何もしない．確定は，いまの `CommitCount`／`CommitPopulation` と同じ道を通す．
- [ ] **Step 4:** 見た目: `Controls.xaml` に，上下 2 つの `RepeatButton` を縦に並べる部品の見た目（`SpinUpButton`／`SpinDownButton` のスタイル．三角は `Path` で描く．色は `DynamicResource`）を足す．欄の右に置く．`RepeatButton` の `Delay` は 400，`Interval` は 80．`Focusable="False"`（押しても，欄のフォーカスと打ちかけの扱いを変えない）．4 つのテーマで，見えること．
- [ ] **Step 5:** 見た目のテスト: いまある，画面を PNG に書き出すテストの作り（`%TEMP%\FactoryPlannerTests\shots\`）に合わせて，箱と集落の入力の欄を 1 枚ずつ撮り，ボタンが欄からはみ出していないことを目で確かめる（報告に，見た結果を書く）．箱の幅（226〜280）で，台数の欄とボタンが名前を押しつぶさないこと．
- [ ] **Step 6:** `README.md` と `CHANGELOG.md`（未リリースの節）に，人口の既定と上下ボタンを書く．ビルドとテスト．コミット `feat(app): 台数と人口の欄に，上下のボタンを付ける`．

---

## 最後に，作者が手で確かめること

1. `tools\install.ps1` で MOD を入れ直し，ゲームでセーブを読み込む（`dataset.json` の `settlement` に `currentPopulation` が出る）．
2. アプリで新しい計画を作り，「集落」を開く → 人口の欄に，ゲームの人口が入っている．
3. 開いただけでは，題に未保存の印が付かない．
4. 人口の上下ボタンで，10 単位で動く．箱の台数の上下ボタンで，1 ずつ動く．押し続けると，続けて動く．
5. 4 つのテーマで，ボタンが見える．
