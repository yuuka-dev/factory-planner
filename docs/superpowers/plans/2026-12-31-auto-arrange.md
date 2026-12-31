# 箱の自動整列 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 上の帯の「整列」のボタン 1 つで，選んでいるタブの箱の全部を，線の向きに沿って（作る箱が左，使う箱が右）並べ直す．

**Architecture:** Core に，並べ方だけを決める部品 `PlanLayout.Arrange` を足す（状態を持たず，画面を知らない．箱の大きさは引数でもらう）．App は，その結果を，いまある `PlanEdits.MoveNodes` に渡して 1 回の `Apply` にする．位置が変わらなければ同じ計画が返るので，履歴は増えない．`ChainToPlan`（「計画に入れる」）には触らない．

**Tech Stack:** C#（.NET 11），WPF，Nodify 7.3.0，xunit.v3．

**Spec:** `docs/superpowers/specs/2026-12-31-auto-arrange-design.md`（issue #24）．ふるまいの決まりは，設計書が正．この計画は，設計書が「作る人に任せる」とした細部（並べる手順，間の幅，文言）と，名前・形・確かめ方を決める．

## Global Constraints

- してはいけないこと: 箱の位置のほか（台数，線，手入力の中身，知らない `kind` の箱の中身，集落とラインの入力）を変える／選んでいないタブの計画を変える／見え方（移動と拡大率）を変える／「計画に入れる」（`ChainToPlan`）の結果を変える．
- してはいけないこと（作業の決まり）: `%LOCALAPPDATA%\FactoryPlanner` に書く／外部へ通信する（NuGet の復元は可）／ビルドした EXE を起動する／テストでモーダルの窓を出す／ゲームの ID・名前・数字・画像をテストや見本に入れる（見本は `Sample_…` だけ）．
- 警告 0（`TreatWarningsAsErrors`）．コメントと docstring は日本語．句読点は「，」「．」．`.cs` と `.xaml` は UTF-8（BOM なし）．
- 画面の文言は `Localization/Texts.cs` だけに置く（日本語と英語）．色は，テーマのブラシ（`DynamicResource`）だけを使う．
- ブランチは `feature/24-auto-arrange`（`feature/23-plan-tabs` の先から切った．タブの PR #26 が dev に入ったら，dev を取り込む）．コミットは Task ごと．`<型>(スコープ): タイトル`，日本語，本文の末尾に `Refs #24`．`Co-Authored-By` や「Generated with」の行を付けない．push しない．
- 版（`Directory.Build.props` の `Version`）は上げない．
- 確認のコマンド: `dotnet build FactoryPlanner.slnx`（`0 個の警告`・`0 エラー`），`dotnet test --solution FactoryPlanner.slnx --no-build`（いま 2002 件．全部通る）．
- Task の重さ: 「重」はテストを先に書く．「軽」は後から．
- レビュー: Task が 3 つなので，最後のブランチ全体の 1 回だけ．

## Review Focus

設計書が求めているが，通常のテストだけでは漏れやすいもの．どれも Task 1 にテストを足してある．

1. **刻みに合っていない位置・有限でない位置の箱**（古いファイル，手で書いたファイル）: 例外を出さず，並べたあとは全部が刻み（20）の上．有限でない位置は 0 として扱う．
2. **両端のどちらかの箱が無い線，同じ箱どうしの線**: 無いものとして扱う．その線しか持たない箱は「線の無い箱」として下の列に並ぶ．
3. **同じ 2 つの箱の間に，線が何本もある**（製品が違う）: 1 本と同じ結果になる．
4. **大きさが 0・負・有限でない箱**（`sizeOf` の返す値）: 0 として扱い，例外を出さない．
5. **全部の箱が同じ位置にある**（0,0 に重なった計画）: 計画の中の箱の順で決まり，押すたびに同じ結果になる．

---

### Task 1: 並べ方を決める（Core）【重】

**Files:**
- Create: `src/YuukaDev.FactoryPlanner.Core/Plans/PlanLayout.cs`
- Test: `tests/YuukaDev.FactoryPlanner.Core.Tests/Plans/PlanLayoutTests.cs`

**Interfaces:**
- Consumes: `Plan`（`Nodes`，`Links`），`PlanNode`（`Id`，`X`，`Y`），`PlanLink`（`From.NodeId`，`To.NodeId`），`PlanEdits.MoveNodes(plan, positions)`（テストで，結果を当て直すのに使う）．
- Produces:

```csharp
public static class PlanLayout
{
    public const double Grid = 20;            // 位置の刻み（App の NodePlacement.Grid と同じ値）
    public const double ColumnGap = 60;       // 列の間（「計画に入れる」と同じ．箱の幅 280 で，列は 340 おき）
    public const double RowGap = 40;          // 列の中の，上下の間
    public const double GroupGap = 40;        // かたまりの間に，RowGap に足す分
    public const double LooseRowWidth = 1300; // 線の無い箱の列の，折り返す幅の下限（幅 280 の箱で 4 つ分）

    /// 箱の ID → 並べたあとの位置．plan の箱の全部が入る．plan は変えない．
    public static IReadOnlyDictionary<string, (double X, double Y)> Arrange(
        Plan plan, Func<PlanNode, (double Width, double Height)> sizeOf);
}
```

**並べる手順（この順で，このとおりに．結果が 1 つに決まるようにしてある）**

言葉: `Snap(v)` = いちばん近い刻み（中間は 0 から遠いほう．有限でなければ 0）．`Ceil(v)` = 刻みへの切り上げ．「いまの順」= いまの位置の `(Y, X, 計画の中の箱の順)` の昇順（有限でない値は 0）．

1. **線を選ぶ**: 両端の箱が計画にあり，両端が別の箱である線だけを使う．同じ向きの同じ 2 つの箱の線は，1 本にまとめる．
2. **かたまりに分ける**: 線でつながる箱（向きは見ない）を 1 つのかたまりにする．線が 1 本も無い箱は，「線の無い箱」として別に集める．
3. **輪を切る**（かたまりごと）: 深さ優先で，使う側の箱から作る側の箱へたどり，たどっている途中の箱へ戻る線を「戻る線」として外す．たどり始める箱の順は，「出ていく線の無い箱（計画の中の順）→ 残りの箱（計画の中の順）」．作る側をたどる順は，計画の中の線の順．位置は見ない．
4. **列を決める**: 残した線で，列 = 左の端からの，いちばん長い道のり（入る線の無い箱が 0）．そのあと，入る線（残した線）の無い箱は，「その箱を使う箱の列の最小 − 1」まで右へ寄せる．
5. **列の中の順を決める**: はじめは「いまの順」．次を，1 巡で何も変わらなくなるまで繰り返す．
   - 列を左から右へ，次に右から左へ，1 列ずつ見る．
   - その列の箱を，「つながる相手（残した線も戻る線も）の，まん中の高さの平均」の昇順に並べ替えた案を作る（同じ値は，いまの列の中の順を保つ）．
   - 案に替えたときの「全部の線の，両端のまん中の高さの差の合計」が，いまより**小さくなるときだけ**替える．
   - 高さは，下の 6 の決まりで，そのつど置き直して測る．
6. **位置を決める**（かたまりごと）:
   - 列の横の位置: 左から順に，`x = 前の列の x + Ceil(前の列でいちばん広い箱の幅) + ColumnGap`．最初の列は，全体の左の端．
   - 列の中: 上から順に，`y = 前の箱の y + Ceil(前の箱の高さ + RowGap)`．列の丈 = その合計．
   - かたまりの丈 = いちばん長い列の丈．短い列は，`(かたまりの丈 − 列の丈) / 2` を刻みへ切り捨てた分だけ下げる（上下のまん中に寄せる）．
7. **かたまりを縦に並べる**: かたまりの順は，「いまの順」でいちばん先に来る箱どうしを比べた順．次のかたまりの上の端 = 前の上の端 + 前の丈 + `GroupGap`．
8. **線の無い箱を並べる**: いちばん下に，「いまの順」で左から右へ置く．最初の段の上の端は，かたまりと同じ決まり（最後のかたまりの上の端 + その丈 + `GroupGap`．かたまりが無ければ全体の上の端）．`x = 前の箱の x + Ceil(前の箱の幅) + ColumnGap`．箱の右の端が「全体の左の端 + max(かたまりの幅の最大, LooseRowWidth)」を超えるなら，次の段へ折り返す（1 段に 1 つは必ず置く）．段の中は上の端をそろえ，次の段 = `前の段の y + Ceil(段でいちばん高い箱の高さ + RowGap)`．
9. **全体の左上**: 並べる前の全部の箱の `(Snap(X の最小), Snap(Y の最小))`．最初のかたまり（無ければ最初の段）の左上を，ここに合わせる．

5 を「小さくなるときだけ替える」にしてあるのは，終わることと，並べたあとにもう 1 回呼んでも同じ結果になること（設計書の決まり）を，手順そのもので保証するため．回数の上限で打ち切らない．

- [ ] **Step 1: 落ちるテストを書く**（`PlanLayoutTests.cs`）

  補助: `Box(id, x, y)` = `new MachineNode(id, "Sample_B", "Sample_R", 1, x, y)`，`Link(from, to, product = "Sample_P")`，大きさは全部 `(280, 110)` を返す関数 `Size`（110 + 40 → 段は 160 おき，列は 340 おき）．`Again(plan)` = `Arrange` の結果を `PlanEdits.MoveNodes` で当てた計画．

  値で確かめるもの:
  - 鎖: `a(0,0) → b(100,0) → c(200,0)` → `a (0,0)`，`b (340,0)`，`c (680,0)`．
  - 集まる形（まん中に寄せる）: `a(100,40)`，`b(100,400)`，`c(100,200)` がそれぞれ `d(100,300)` へ → `a (100,40)`，`c (100,200)`，`b (100,360)`，`d (440,200)`．
  - 輪: 箱の順が `n1, n2`，線が `n1→n2` と `n2→n1`，どちらも `(0,0)` → `n2 (0,0)`，`n1 (340,0)`（`n1→n2` が戻る線）．
  - 右へ寄せる: `a → b → c` と `r → c`（全部 `(0,0)`，箱の順は `a, b, c, r`）→ `r` の X は 340（`b` と同じ列）．
  - 線の無い箱 5 つ（全部 `(0,0)`，箱の順 `e1…e5`）→ X は `0, 340, 680, 1020`，5 つ目は `(0,160)`．
  - かたまり 2 つ（`a→b` が Y=500 のあたり，`c→d` が Y=0 のあたり）と線の無い箱 1 つ → 上から `c,d` のかたまり，`a,b` のかたまり（上の端は 200 下），線の無い箱（さらに 200 下）．
  - 全体の左上: 箱の最小が `(130, 50)` → 並べたあとの最小は `(140, 60)`．
  - 箱が 0 個 → 空．1 個 `(33, 47)` → `(40, 40)`．

  性質で確かめるもの（上の計画と，枝分かれ・合流・輪・かたまり 3 つ・線の無い箱が混ざった 12 個の計画で）:
  - 戻る線のほかの全部の線で，出口の側の箱の X < 入口の側の箱の X．
  - どの 2 つの箱も，面積のある重なりが無い（大きさは `Size`）．
  - 全部の位置が 20 の倍数．
  - `Arrange(Again(plan))` が `Arrange(plan)` と同じ（2 回目は何も変わらない）．`PlanEdits.MoveNodes(Again(plan), …)` が同じインスタンスを返す．
  - 2 回呼んで同じ結果（引数の計画は変わらない）．
  - 交わりをほどく: `a→c`，`b→d`，`a` が `b` の上，`d` が `c` の上 → 並べたあと，`a` と `c` の Y が同じ，`b` と `d` の Y が同じ．

  Review Focus の 5 件（1 件ずつ）:
  - 位置が `(double.NaN, 15)` と `(7, double.PositiveInfinity)` の箱 → 例外なし，全部 20 の倍数．
  - 無い箱 `zz` への線と，`a→a` の線だけを持つ `a` → 線の無い箱と同じ位置になる（その線を消した計画と同じ結果）．
  - `a→b` が製品違いで 3 本 → 1 本の計画と同じ結果．
  - `sizeOf` が `(0, 0)`，`(-5, double.NaN)` を返す → 例外なし，全部 20 の倍数．
  - 8 個の箱（鎖 5 つと線の無い箱 3 つ）が全部 `(0,0)` → 2 回呼んで同じ，`Again` のあとも同じ．
  - 大きい計画（300 個の箱．10 列 × 30 段の網で，隣の列の 2 つへ線）→ 終わって，上の性質（左から右，重ならない，2 回目は同じ）を満たす．

- [ ] **Step 2: 落ちるのを見る**

  Run: `dotnet build FactoryPlanner.slnx`　Expected: `PlanLayout` が無いのでビルドが通らない．

- [ ] **Step 3: `PlanLayout.Arrange` を，上の「並べる手順」のとおりに書く**

  `ArgumentNullException.ThrowIfNull` を両方の引数に．`ChainToPlan` の中の輪の切り方は，同じ考え方だが別に書く（`ChainToPlan` を変えない）．

- [ ] **Step 4: 通るのを見る**

  Run: `dotnet build FactoryPlanner.slnx` → `dotnet test --solution FactoryPlanner.slnx --no-build`　Expected: 警告 0，全部成功．

  製品のコードを壊して落ちるのを見る確認は，要らない（型が無い状態から書くので，最初から通るテストが無い）．
  手順 5 の「小さくなるときだけ」を緩める試しは，しない（終わらなくなることがある）．

- [ ] **Step 5: Commit**

```bash
git add src/YuukaDev.FactoryPlanner.Core/Plans/PlanLayout.cs tests/YuukaDev.FactoryPlanner.Core.Tests/Plans/PlanLayoutTests.cs
git commit -m "feat(core): 箱を線の向きに沿って並べる位置を決める" -m "Refs #24"
```

---

### Task 2: 「整列」のボタン（App）【重】

**Files:**
- Modify: `src/YuukaDev.FactoryPlanner.App/Editor/EditorViewModel.cs`（`Arrange()` を足す）
- Modify: `src/YuukaDev.FactoryPlanner.App/Editor/NodePlacement.cs`（`Grid` を `PlanLayout.Grid` から取る）
- Modify: `src/YuukaDev.FactoryPlanner.App/Shell/MainViewModel.cs`（`ArrangeCommand`）
- Modify: `src/YuukaDev.FactoryPlanner.App/Localization/Texts.cs`
- Modify: `src/YuukaDev.FactoryPlanner.App/MainWindow.xaml`（「やり直し」のボタンのすぐ右）
- Test: `tests/YuukaDev.FactoryPlanner.App.Tests/Editor/EditorEditingTests.cs`，`Shell/MainViewModelTests.cs`，`MainWindowTests.cs`

**Interfaces:**
- Consumes: `PlanLayout.Arrange(plan, sizeOf)`（Task 1），`PlanEdits.MoveNodes`，`PlannerState.Apply`，`NodeViewModel.EstimatedSize`．
- Produces:
  - `public void EditorViewModel.Arrange()` — 選んでいるタブの計画の箱を並べ直して，1 回の `Apply` にする．箱の大きさは，出ている箱の `EstimatedSize`（表示の部品が無い箱は，`NodePlacement.EstimateSize(0, 0, 0)`）．
  - `public ICommand MainViewModel.ArrangeCommand` — `Editor.Arrange()` を呼ぶ．押せる条件: `IsPlanPage && State.Plan.Nodes.Count >= 2`．
  - 文言: `["bar.arrange"] = ("整列", "Arrange")`，`["bar.arrange.tip"] = ("箱を，線の向きに沿って並べ直す", "Arrange the nodes along the lines")`．
  - XAML: `<Button x:Name="ArrangeButton" DockPanel.Dock="Left" Style="{StaticResource BarButton}" Content="{l:Text bar.arrange}" ToolTip="{l:Text bar.arrange.tip}" Command="{Binding ArrangeCommand}" Margin="8,0,0,0" />`

- [ ] **Step 1: 落ちるテストを書く**

  `EditorEditingTests.cs`（見本のデータで，機械の箱 3 つを線でつなぎ，ばらばらの位置に置いた計画）:
  - `Arrange()` のあと，全部の線で，出口の側の箱の `Location.X` < 入口の側の箱の `Location.X`．
  - `Arrange()` の前後で，位置のほかは同じ: 位置を前の値に戻した計画が，前の計画と等しい（箱の数・台数・線，`Settlement`，`Chain`）．
  - 履歴は 1 回分: `Arrange()` のあと `History.Undo()` を 1 回 → 全部の箱が前の位置，もう 1 回の `Undo()` は，`Arrange()` の前の操作を戻す．
  - もう 1 回 `Arrange()` → `state.Plan` が同じインスタンスで，`History.CanRedo` などが変わらない（履歴が増えない）．
  - `GetView()` が前後で同じ．
  - タブが 2 つあるとき，選んでいないタブの `Plan` が同じインスタンス．
  - 箱が 0 個・1 個で呼んでも，例外が出ず，`state.Plan` が同じインスタンス（1 個は，刻みの上に置いた箱で）．

  `MainViewModelTests.cs`:
  - `ArrangeCommand.CanExecute`: 箱 0 個 → 偽，1 個 → 偽，2 個 → 真．「ライン」のページ → 偽，「計画」に戻る → 真．箱の無いタブを足して選ぶ → 偽，元のタブに戻る → 真．
  - 2 個目の箱を足したとき，ページを替えたとき，タブを替えたときに，`CanExecuteChanged` が上がる．
  - `ArrangeCommand.Execute` で，箱の位置が変わり，`UndoCommand` で戻る．

  `MainWindowTests.cs`: `ArrangeButton` があり，`Command` が `ArrangeCommand`，結び付けのエラーが無い．

- [ ] **Step 2: 落ちるのを見る**（ビルドが通らない）

- [ ] **Step 3: 実装する**

  `ArrangeCommand` の `RaiseCanExecuteChanged()` は，`Refreshed` を受けたとき（理由を問わない）と，`Page` が変わったときに呼ぶ（`_undoCommand` と同じ持ち方: `private readonly RelayCommand _arrangeCommand`）．

- [ ] **Step 4: 通るのを見る**

  Run: `dotnet build FactoryPlanner.slnx` → `dotnet test --solution FactoryPlanner.slnx --no-build`　Expected: 警告 0，全部成功．

- [ ] **Step 5: Commit**

```bash
git add src/YuukaDev.FactoryPlanner.App/Editor/EditorViewModel.cs src/YuukaDev.FactoryPlanner.App/Editor/NodePlacement.cs src/YuukaDev.FactoryPlanner.App/Shell/MainViewModel.cs src/YuukaDev.FactoryPlanner.App/Localization/Texts.cs src/YuukaDev.FactoryPlanner.App/MainWindow.xaml tests/YuukaDev.FactoryPlanner.App.Tests/Editor/EditorEditingTests.cs tests/YuukaDev.FactoryPlanner.App.Tests/Shell/MainViewModelTests.cs tests/YuukaDev.FactoryPlanner.App.Tests/MainWindowTests.cs
git commit -m "feat(app): 上の帯に「整列」のボタンを足す" -m "Refs #24"
```

---

### Task 3: 文書【軽】

**Files:**
- Modify: `README.md`（英語と日本語の「主な機能」に 1 行ずつ，「使い方」に 1 行ずつ）
- Modify: `CHANGELOG.md`（1.3.0 の節に，英語と日本語で 1 行ずつ）

- [ ] **Step 1: 書く**

  - README の機能: 「**整列**: 上の「整列」を押すと，選んでいるタブの箱を，線の向きに沿って並べ直します（作る箱が左，使う箱が右）．Ctrl+Z の 1 回で戻せます．」と，その英語．
  - CHANGELOG: 「整列: 上の帯の「整列」で，箱を線の向きに沿って並べ直せます．位置のほかは変えません．」と，その英語．
  - `docs/release-notes.md` は変えない（開けなくなるファイルなど，更新のときの注意が無い）．

- [ ] **Step 2: Commit**

```bash
git add README.md CHANGELOG.md
git commit -m "docs: 箱の整列を README と CHANGELOG に書く" -m "Refs #24"
```

---

## 最後に手で確かめること（作者）

- 実際の計画（箱が多いもの，輪のあるもの）で「整列」を押して，読みやすいか．列の間（60）と上下の間（40）が狭すぎないか．
- 「計画に入れる」で足した箱に，続けて「整列」を押したときの見え方．
- 窓の幅を狭くしたとき，上の帯のボタンが増えた分，はみ出さないか．
- 4 つのテーマで，ボタンが押せないときの見た目．
