# ゲームで囲った範囲を計画に取り込む Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** ゲームの中で範囲をドラッグして囲った工場を，Factory Planner の新しいタブ（箱と線）として取り込む．

**Architecture:** MOD は，囲った範囲の建物と口を，ゲームの型に依存しない `RawSelection` に写すだけにする．箱へのまとめと線のたどりは `FactoryImportAssembler`（Export．ゲームなしでテストできる）が行い，結果を `datasets\<ゲーム名>\imports\<時刻>.json` に書く．アプリは，そのフォルダを見て，Core の `FactoryImportReader` と `ImportToPlan` で計画にし，新しいタブに置く．MOD とアプリは，ファイルだけでつながる（疎結合）．

**Tech Stack:** C#（.NET 11），WPF，xunit.v3．MOD は net48（Unity）．

**Spec:** `docs/superpowers/specs/2027-01-02-import-from-game-design.md`（issue #29）．ふるまいの決まりは，設計書が正．この計画は，名前・形・確かめ方と，設計書が「作る人に任せる」とした細部を決める．

## Global Constraints

- してはいけないこと（製品）: ゲームの状態を変える／セーブに何かを残す／書き出しの失敗でゲームを止める（例外は MOD の中で受けて，ログに出す）／アプリがゲームなしで起動できなくなる／開いているタブの計画を変える（取り込みは，いつも新しいタブ）．
- してはいけないこと（作業の決まり）: `%LOCALAPPDATA%\FactoryPlanner` に書く（テストは一時フォルダ）／外部へ通信する（NuGet の復元は可）／ビルドした EXE を起動する／`tools\install.ps1` を動かす／ゲームを起動する／テストでモーダルの窓を出す／ゲームの ID・名前・数字・画像をテストや見本に入れる（見本は `Sample_…` だけ）／本体の DLL を逆コンパイルする（名前と引数は，コンパイルの結果と，メタデータの名前の一覧で確かめる）／ほかの MOD のコードを写す．
- 警告 0（`TreatWarningsAsErrors`）．コメントと docstring は日本語．句読点は「，」「．」．`.cs` と `.xaml` は UTF-8（BOM なし）．
- `src\YuukaDev.FactoryPlanner.DatasetFormat` と `src\YuukaDev.FactoryPlanner.Export` の直下の `*.cs` は，MOD（net48）にもソースで取り込まれる．新しいファイルは直下に置き，いまあるファイルと同じ書き方（net48 でも通る型と構文）にする．
- 画面の文言は `Localization/Texts.cs` だけに置く（日本語と英語）．
- ブランチは `feature/29-import-from-game`．コミットは Task ごと．`<型>(スコープ): タイトル`，日本語，本文の末尾に `Refs #29`．`Co-Authored-By` や「Generated with」の行を付けない．`git add` は，変えたファイルだけ．push しない．版は上げない．
- 確認のコマンド: `dotnet build FactoryPlanner.slnx`（警告 0・エラー 0），`dotnet test --solution FactoryPlanner.slnx --no-build`（全部通る），`dotnet build mod\FactoryPlannerExport\FactoryPlannerExport.csproj`（本体の DLL は，この PC にある）．
- Task の重さ: 「重」はテストを先に書く．「軽」は後から．
- レビュー: Task 3 のあと（土台）と，最後のブランチ全体の 2 回．

## Review Focus

1. **輪になった道**（分岐から出て，合流で元へ戻るコンベア）: たどりが終わり，同じ線は 1 本．
2. **読めないファイル**（途中まで書かれた，壊れた，版が新しい）: よけて知らせ，ほかのファイルは取り込む．アプリは落ちない．
3. **データセットと合わない ID**（MOD の構成が変わった，書き出しが古い）: その箱と線だけ落とす．全部落ちたら，タブを作らない．
4. **同じファイルの二重の取り込み**（見張りの知らせが重なる，起動時の走査と重なる）: タブは 1 つ．
5. **複数レシピの端数**: 誤差で 1 台多くならない（レシピ 3 つの機械 3 台 → 箱 3 つに 1 台ずつ）．

---

### Task 1: 取り込みのファイルの形式と，読み書き（DatasetFormat・Core）【重】

**Files:**
- Create: `src/YuukaDev.FactoryPlanner.DatasetFormat/FactoryImportDto.cs`，`FactoryImportFields.cs`，`FactoryImportJsonWriter.cs`
- Create: `src/YuukaDev.FactoryPlanner.Core/Imports/FactoryImport.cs`，`FactoryImportReader.cs`，`FactoryImportException.cs`
- Test: `tests/YuukaDev.FactoryPlanner.Core.Tests/Imports/FactoryImportReaderTests.cs`，`tests/YuukaDev.FactoryPlanner.Core.Tests/Export/FactoryImportJsonWriterTests.cs`

**Interfaces:**
- Produces（DatasetFormat．`DatasetDto` と同じ書き方の，書き換えられるクラス）:
  - `FactoryImportDto { int FormatVersion; string CreatedAtUtc; List<FactoryImportBoxDto> Boxes; List<FactoryImportLinkDto> Links; FactoryImportReportDto Report; }`
  - `FactoryImportBoxDto { string BuildingId; string RecipeId; int Count; }`
  - `FactoryImportLinkDto { int From; int To; string ProductId; }`
  - `FactoryImportReportDto { int MachinesWithoutRecipe; int MachinesWithSeveralRecipes; List<FactoryImportOtherBuildingDto> OtherBuildings; bool Truncated; }`
  - `FactoryImportOtherBuildingDto { string Id; int Count; }`
  - `FactoryImportFields`: `CurrentFormatVersion = 1`，`ImportsFolder = "imports"`，`DoneFolder = "done"`，`FileExtension = ".json"`，JSON の項目名（`formatVersion`，`createdAtUtc`，`boxes`，`buildingId`，`recipeId`，`count`，`links`，`from`，`to`，`productId`，`report`，`machinesWithoutRecipe`，`machinesWithSeveralRecipes`，`otherBuildings`，`id`，`truncated`）．
  - `public static string FactoryImportJsonWriter.Write(FactoryImportDto import)` — `DatasetJsonWriter` と同じ書き手の部品を使う．
- Produces（Core）:
  - `record FactoryImport(DateTime CreatedAtUtc, ImmutableArray<ImportBox> Boxes, ImmutableArray<ImportLink> Links, ImportReport Report)`
  - `record ImportBox(string BuildingId, string RecipeId, int Count)`／`record ImportLink(int From, int To, string ProductId)`
  - `record ImportReport(int MachinesWithoutRecipe, int MachinesWithSeveralRecipes, ImmutableArray<ImportOtherBuilding> OtherBuildings, bool Truncated)`／`record ImportOtherBuilding(string Id, int Count)`
  - `public static FactoryImport FactoryImportReader.Read(string json)` — 読めなければ `FactoryImportException`（`Reason` は `Invalid` か `TooNew`）．

- [ ] **Step 1（テストを先に）:** 読み手: （a）正しいファイル → 中身がそのまま．（b）`formatVersion` が 2 → `TooNew`．（c）`formatVersion` が無い・0・文字 → `Invalid`．（d）JSON として壊れている（途中で切れている，空）→ `Invalid`．（e）`boxes` が無い・配列でない → `Invalid`．（f）箱の `buildingId`・`recipeId` が空，`count` が 0 以下・小数 → `Invalid`．（g）`createdAtUtc` が読めない → `Invalid`．（h）線の `from`・`to` が箱の範囲の外，`from == to`，`productId` が空 → その線だけ落として，読み込みは成功．（i）`report` が無い → 全部 0 の報告．（j）知らない項目がある → 無視．（k）まったく同じ線が 2 本 → 1 本．
- [ ] **Step 2（テストを先に）:** 書き手: 書いた文字列を読み手で読むと，同じ中身（箱 2・線 1・報告の全項目）．`createdAtUtc` の形は `2027-01-02T12:34:56Z`．
- [ ] **Step 3:** 実装．`DatasetReader` と同じく，`System.Text.Json` の `JsonDocument` で読む．
- [ ] **Step 4:** ビルドとテスト．コミット `feat(core): 取り込みのファイルの形式と，読み書きを足す`．

### Task 2: 囲った範囲を，箱と線にまとめる（Export）【重】

**Files:**
- Create: `src/YuukaDev.FactoryPlanner.Export/RawSelection.cs`，`FactoryImportAssembler.cs`
- Test: `tests/YuukaDev.FactoryPlanner.Core.Tests/Export/FactoryImportAssemblerTests.cs`

**Interfaces:**
- Consumes: `FactoryImportDto` など（Task 1）．
- Produces:
  - `enum RawEntityKind { Machine, Connector, Other }`／`enum RawPortRole { None, Input, Output }`
  - `RawSelectionPort { RawPortRole Role; int ConnectedEntityId = -1; List<string>? AllowedProductIds; }`（`AllowedProductIds` が null なら，どの製品も通れる）
  - `RawSelectionEntity { int Id; RawEntityKind Kind; string ProtoId; bool InArea; List<string> RecipeIds; List<RawSelectionPort> Ports; }`
  - `RawSelectionRecipe { List<string> InputProductIds; List<string> OutputProductIds; }`
  - `RawSelection { List<RawSelectionEntity> Entities; Dictionary<string, RawSelectionRecipe> Recipes; bool Truncated; }`
  - `public static FactoryImportDto FactoryImportAssembler.Assemble(RawSelection selection, DateTime utcNow)`

決まり（設計書「何が箱になるか」「線のたどり方」）:

- 箱のもと: `InArea` で `Kind == Machine` で `RecipeIds` が 1 つ以上の建物．（`ProtoId`，レシピの ID）ごとに 1 つの箱．
- 台数: レシピが k 個の機械は，それぞれの箱に 1/k 台．箱の台数は，合計の切り上げ（1 以上）．**正確な分数で足す**（`double`・`decimal` の誤差で変わらないこと）．
- 箱の順: （`ProtoId`，レシピの ID）の序数の順．同じ入力なら，同じ出力．
- 報告: `MachinesWithoutRecipe` = `InArea` の機械でレシピ 0 個の数／`MachinesWithSeveralRecipes` = `InArea` の機械でレシピ 2 個以上の数／`OtherBuildings` = `InArea` で `Kind == Other` の建物を `ProtoId` ごとに数えたもの（`ProtoId` の序数の順）／`Truncated` は `selection.Truncated` を写す．`Connector` は数えない．
- 線: 箱のもとの機械 M の，`Role == Output` で `ConnectedEntityId >= 0` の口ごとに，幅優先でたどる．
  - 着いた建物が `Connector` なら，その建物の `Role == Output` の口の先へ進む（同じ `Connector` は，1 つの出発の口につき 1 回だけ通る）．
  - 着いた建物が，箱のもとの機械 M2 で，M2 に「`Role == Input` で，`ConnectedEntityId` が直前の建物」の口があれば，線の候補にして止まる．無ければ，ただ止まる．
  - それ以外（箱のもとでない機械，`Other`，`Entities` に無い ID）は，止まる．
  - 線の候補ごとに，M のレシピ R と M2 のレシピ R2 のすべての組で，「R の出力」かつ「R2 の入力」かつ「出発の口の `AllowedProductIds`（null なら全部）」の製品ごとに，線（R の箱 → R2 の箱，製品）を作る．`Recipes` に無いレシピは，入出力が空として扱う．
  - 出す箱と受ける箱が同じ線は捨てる．同じ線は 1 本にする．順は（`From`，`To`，`ProductId` の序数）．

- [ ] **Step 1（テストを先に）:** 箱: 同じ種類 × 同じレシピの機械 3 台 → 箱 1 つ・3 台／レシピ 2 つの機械 4 台 → 箱 2 つ・2 台ずつ／レシピ 3 つの機械 3 台 → 箱 3 つ・1 台ずつ／レシピ 7 つの機械 6 台 → 箱 7 つ・1 台ずつ／レシピ 2 つの機械 1 台 + そのうち片方だけの機械 1 台 → 2 台と 1 台／`InArea` でない機械は箱にならない／レシピ 0 個は報告に数える／`Other` は `ProtoId` ごとに数える／箱 0 個 → `Boxes` が空・`Links` が空．
- [ ] **Step 2（テストを先に）:** 線: 機械 → コンベア → 機械 で 1 本／機械どうしが直につながる／分岐で 2 つの機械へ → 2 本／合流で 2 つの機械から → 2 本／輪になったコンベア（分岐 → コンベア → 合流 → 同じ分岐）でも終わり，線は重ならない／`InArea` でないコンベアを回る道もたどる／倉庫（`Connector`）をはさむ／着いた機械の口が `Role == Input` でなければ線にしない／`InArea` でない機械に着いたら線にしない／出力と入力に同じ製品が無ければ線にしない／`AllowedProductIds` で製品が絞られる／同じ種類 × 同じレシピの機械どうしは線にしない（同じ箱）／複数レシピの機械は，レシピごとの箱から線が出る／`Entities` に無い ID へつながる口は無視／同じ ID の建物が 2 つあるときは，最初の 1 つを使う．
- [ ] **Step 3:** 実装．
- [ ] **Step 4:** ビルド（MOD も）とテスト．コミット `feat(export): 囲った範囲の建物を，箱と線にまとめる`．

### Task 3: 取り込みを計画にする（Core）【重】

**Files:**
- Create: `src/YuukaDev.FactoryPlanner.Core/Imports/ImportToPlan.cs`
- Test: `tests/YuukaDev.FactoryPlanner.Core.Tests/Imports/ImportToPlanTests.cs`

**Interfaces:**
- Consumes: `FactoryImport`（Task 1），`PlanEdits.AddMachineNode`・`CanAddLink`・`AddLink`・`MoveNodes`，`PlanLayout.Arrange`，`Dataset`．
- Produces:
  - `record ImportResult(Plan Plan, int Boxes, int Links, int DroppedBoxes, int DroppedLinks)`
  - `public static ImportResult ImportToPlan.Build(FactoryImport import, Dataset dataset, Func<PlanNode, (double Width, double Height)> sizeOf)`

決まり:

- 箱は，データセットにその建物があり，その建物がそのレシピを持つときだけ置く．無ければ落とす（`DroppedBoxes`）．
- 線は，両端の箱が残っていて，製品が「出す箱のレシピの出力」かつ「受ける箱のレシピの入力」にあり，`PlanEdits.CanAddLink` が真のときだけ足す．ほかは落とす（`DroppedLinks`）．
- 台数が，計画が扱える上限（`PlanFile` が読める上限と同じ）を超えるときは，上限にする．
- 置いたあと `PlanLayout.Arrange` で並べ，`PlanEdits.MoveNodes` で位置を入れる．
- 集落とラインの入力は空のまま．同じ入力なら，同じ計画（箱の ID も同じ）．

- [ ] **Step 1（テストを先に）:** 見本のデータセット（`TestData` の `Sample_…`）で: 箱 2・線 1 → 計画に機械の箱 2 つ（台数どおり）と線 1 本，箱は重ならない位置／データに無い建物の箱 → 落ちて，その線も落ちる（数が合う）／建物はあるがレシピがその建物のものでない → 落ちる／製品が出力に無い線 → 落ちる／全部落ちる → 箱 0 の計画／まったく同じ（建物，レシピ）の箱が 2 つ → 別々の箱として置く／同じ入力で 2 回 → 同じ計画．
- [ ] **Step 2:** 実装．
- [ ] **Step 3:** ビルドとテスト．コミット `feat(core): 取り込みを，計画（箱と線）にする`．

### Task 4: アプリが取り込みを受け取り，新しいタブにする（App）【重】

**Files:**
- Create: `src/YuukaDev.FactoryPlanner.App/Services/ImportInbox.cs`，`ImportWatcher.cs`
- Create: `src/YuukaDev.FactoryPlanner.App/Shell/MainViewModel.Imports.cs`
- Modify: `src/YuukaDev.FactoryPlanner.App/State/PlannerState.cs`，`src/YuukaDev.FactoryPlanner.Core/Plans/PlanBookEdits.cs`（計画つきでタブを足す），`Shell/MainViewModel.cs`・`MainViewModel.Datasets.cs`（呼ぶ所），`MainWindow.xaml.cs` か `App.xaml.cs`（見張りの開始と終了），`Localization/Texts.cs`
- Test: `tests/YuukaDev.FactoryPlanner.App.Tests`（`ImportInboxTests`，`MainViewModel` の取り込みのテスト），`tests/YuukaDev.FactoryPlanner.Core.Tests/Plans`（`PlanBookEdits`）

**Interfaces:**
- Consumes: `FactoryImportReader.Read`，`ImportToPlan.Build`，`FactoryImportFields.ImportsFolder`・`DoneFolder`．
- Produces:
  - `PlanBookEdits.AddTab(PlanBook book, string name, Plan plan)`（計画つきのタブを足す）と，`PlannerState.AddTab(string name, Plan plan)`（履歴 1 つで，足して，そのタブを選ぶ）．
  - `ImportInbox`: `IReadOnlyList<string> Pending(string datasetFolder)`（`imports` の直下の `*.json` を，名前の順で）／`ImportTakeResult Take(string filePath)`（`record ImportTakeResult(ImportTakeStatus Status, FactoryImport? Import)`．`enum ImportTakeStatus { Taken, Bad, Gone }`．先に `imports\done` へ移して確保し，そこから読む．読めたら `Taken`．読めなければ `imports\<名前>.bad` へ移して `Bad`．移すときにファイルがもう無ければ `Gone`）／`IReadOnlyList<string> OtherGamesWithPending(string? openDatasetFolder)`（開いているもの以外で，取り込みが届いているデータセットのフォルダ）．`done` には，名前の新しい順に 20 個だけ残す．
  - `ImportWatcher`: `datasets` の下の `*.json` の追加と改名を見て，300 ミリ秒まとめてから，作ったときのスレッドで `Changed` を 1 回出す．`Dispose` で止まる．`datasets` のフォルダが無ければ，何もしない（作らない）．
  - `MainViewModel.CheckImports()`: 開いているデータセットの取り込みを全部タブにし，知らせを出す．

決まり（設計書「アプリ」）:

- `CheckImports()` を呼ぶのは，起動してデータセットを選んだあと，データセットを切り替えたあと，`ImportWatcher.Changed`．データセットが無い・使えないときは，何もしない．
- 1 つのファイルにつき: `Take` → `ImportToPlan.Build`（箱の大きさは，「整列」の命令と同じ見積もりを使う） → 箱が 1 つ以上なら `State.AddTab(名前, 計画)`．箱が 0 なら，タブは作らない．
- `Gone`（別のアプリが先に取った）は，黙って飛ばす．`Bad` は，`notice.import.bad`（{0} はファイルの名前）を出して，次のファイルへ進む．
- 文言（`Texts.cs`．日本語／英語）:
  - `import.tab`: 「取り込み {0}」／"Import {0}"（{0} は，書き出した時刻を，その PC の時刻で `MM-dd HH:mm`）．同じ名前のタブがあれば，いまのタブの名前の付け方に合わせて，重ならない名前にする．
  - `notice.import.done`: 「ゲームから取り込みました（箱 {0}・線 {1}）」／"Imported from the game ({0} boxes, {1} links)"
  - `notice.import.dropped`: 「データに無い箱 {0} 個と線 {1} 本は，除きました」／"{0} boxes and {1} links not in the dataset were left out"
  - `notice.import.report`: 「箱にしなかったもの: レシピなしの機械 {0}，ほかの建物 {1}．複数レシピの機械 {2} 台は，割って数えました」／"Not imported: {0} machines without a recipe, {1} other buildings. {2} multi-recipe machines were split"
  - `notice.import.truncated`: 「建物が多すぎたので，途中までを取り込みました」／"Too many buildings; only part was imported"
  - `notice.import.empty`: 「取り込める箱がありませんでした．MOD で書き出し直してください」／"Nothing could be imported. Export again from the mod"
  - `notice.import.bad`: 「取り込みのファイルを読めませんでした: {0}」／"Could not read the import file: {0}"
  - `notice.import.other`: 「{0} の取り込みが届いています．データセットを切り替えると取り込みます」／"An import for {0} has arrived. Switch the dataset to import it"
  - 知らせは，`done`（か `empty`）に，当てはまるもの（`dropped`，`report`，`truncated`）を空白でつないだ 1 行．数が全部 0 の文は付けない．複数のファイルを取り込んだときは，最後のファイルの知らせを出す．
- 開いているデータセットに取り込みが無く，ほかのゲームに届いているときだけ，`notice.import.other` を出す（{0} は，そのデータセットの表示名）．

- [ ] **Step 1（テストを先に．一時フォルダ）:** `ImportInbox`: `imports` が無い → 空／`*.json` を名前の順に返す（`done` の中と `*.bad` は返さない）／`Take` で `done` へ移り `Taken`／壊れたファイルは `imports` の `.bad` になって `Bad`，次の `Pending` に出ない／`done` が 21 個になったら，いちばん古い 1 個が消える／`Take` のときにファイルが無い → `Gone` で，例外なし／同じ名前が `done` にもうある → 上書きせず，重ならない名前で移す．
- [ ] **Step 2（テストを先に）:** `PlanBookEdits.AddTab(book, name, plan)`: タブが 1 つ増え，その計画が入る．`PlannerState.AddTab(name, plan)`: 履歴 1 つ，選んでいるタブが新しいタブ，元に戻すとタブが消える．
- [ ] **Step 3（テストを先に）:** `MainViewModel.CheckImports()`: 取り込み 1 つ → タブが 1 つ増え，選ばれ，知らせが `done`／2 つ → タブが 2 つ／同じ呼び出しを 2 回 → 2 回目は増えない／壊れたファイル + 正しいファイル → タブ 1 つ，落ちない／全部の箱がデータに無い → タブなし・`empty`／開いているデータセットと違うゲームに届いている → タブなし・`other`，ファイルは残る／データセットを切り替えると取り込まれる／開いていたタブの計画は変わらない／計画の未保存の印が付く．
- [ ] **Step 4:** 実装．`ImportWatcher` は，`FileSystemWatcher` の知らせを `SynchronizationContext` 経由で戻す．窓を閉じるときに `Dispose`．
- [ ] **Step 5:** `ImportWatcher` のテスト（一時フォルダにファイルを置くと `Changed` が出る．続けて 3 つ置いても 1〜3 回）．タイミングに依存するので，3 回続けて通ることを確かめる．
- [ ] **Step 6:** ビルドとテスト．コミット `feat(app): ゲームからの取り込みを，新しいタブにする`．

### Task 5: ゲームの中のボタンと，範囲の書き出し（MOD）【重】

**Files:**
- Create: `mod/FactoryPlannerExport/SelectionTool.cs`，`SelectionReader.cs`
- Create: `src/YuukaDev.FactoryPlanner.Export/FactoryImportFiles.cs`
- Modify: `mod/FactoryPlannerExport/FactoryPlannerExportMod.cs`（`Start` と `Unhook`），必要なら `FactoryPlannerExport.csproj`（参照する本体の DLL の追加）
- Test: `tests/YuukaDev.FactoryPlanner.Core.Tests/Export/FactoryImportFilesTests.cs`

**Interfaces:**
- Consumes: `RawSelection`・`FactoryImportAssembler.Assemble`（Task 2），`FactoryImportJsonWriter.Write`（Task 1），`AtomicFile.WriteAllText`，`SerialWorker`，いまの書き出しがデータセットのフォルダを決めている関数（`ExportPump` の中．同じものを使い，フォルダがずれないようにする．取り出すのに小さい直しが要るなら，ふるまいを変えずに直す）．
- Produces:
  - `public static string FactoryImportFiles.NewFilePath(string datasetFolder, DateTime utcNow, Func<string, bool> exists)` — `<datasetFolder>\imports\yyyyMMdd-HHmmss-fff.json`．重なったら `-2`，`-3` … を付ける．
  - `public static void FactoryImportFiles.Write(string datasetFolder, FactoryImportDto import, DateTime utcNow)` — フォルダを作り，`AtomicFile` で書く．
  - `internal sealed class SelectionReader` — `RawSelection Read(int minX, int minY, int maxX, int maxY)`（タイルの座標．両端を含む）．
  - `internal sealed class SelectionTool` — ボタンと，範囲を選ぶモード．

本体の API（名前は，メタデータで見たもの．実機では動かしていない．引数の型は，コンパイルで確かめる）:

- ボタン: `Mafi.Unity.Ui.Hud.ToolbarHud.AddToolButton(name, controller, iconAssetPath, order, shortcut, tutorialId)`．`controller` は `Mafi.Unity.UiStatic.Toolbar.IToolbarItemController`（`IsVisible`，`DeactivateShortcutsIfNotVisible`，`VisibilityChanged`）で，入力のモードとしては `Mafi.Unity.InputControl.IUnityInputController`（`Config`，`Activate`，`Deactivate`，`InputUpdate`）．`Config` は `ControllerConfig.Tool`．`AddToolButton` が引数の都合で使えなければ `AddMainMenuButton(name, controller, iconAssetPath, order, shortcut)` にする（どちらにしたかを報告に書く）．
- 絵: 本体が持つ絵のパス（`SelectArea_svg` という定数を持つ，`Toolbox` という名前の公開の入れ子のクラスがある）．MOD には同梱しない．
- 範囲: 地面のカーソル（`TerrainCursor`．`DependencyResolver` から `NewInstanceOf<TerrainCursor>` で取る．`Tile2iClampedToLimits`）と，`ShortcutsManager` の `IsPrimaryActionDown`・`IsPrimaryActionUp`・`IsSecondaryActionUp` で，押した所と離した所の 2 点から四角を作る．四角の表示は `TerrainAreaOutlineRenderer`（`NewInstanceOf<…>`）．この組は，この版のゲームで動いている別の MOD が使っている（`C:\dev\repo\public\CoI_AutoTerrainDesignations\src\ATD.FarmlandIntentEditor.cs` の 68〜150 行と 260〜330 行．**使い方を読むだけ．コードは写さない**）．`AreaSelectionToolFactory` は使わない（動くことを確かめられないため）．
- モードの出入り: `UiContext.InputMgr` の `ToggleController`・`DeactivateController`．
- 建物: `EntitiesManager`．口は `Mafi.Core.Ports.IEntityWithPorts.Ports`．口（`Mafi.Core.Ports.Io.IoPort`）は `OwnerEntity`，`ConnectedPort`，`IsConnectedAsInput`，`IsConnectedAsOutput`，`Name`．機械は `Mafi.Core.Factory.Machines.Machine`（`RecipesAssigned`）．通すだけの建物は `Transport`，`Zipper`，`MiniZipper`，`Sorter`，`Lift`，`Storage`．

決まり:

- `SelectionReader`: `RawSelection` に入れるのは，（1）占めるタイルが 1 つでも四角に入っている，口を持つ建物の全部（`InArea = true`），（2）四角の外の，通すだけの建物の全部（`InArea = false`）．合わせて 50,000 個を超えたら，そこで止めて `Truncated = true`．占めるタイルを素直に読めなければ，中心のタイルで決める（報告に書く）．
- `Kind`: `Machine` は機械／通すだけの 6 種類は `Connector`／ほかは `Other`．`Id` は建物の ID の数．`ProtoId` と，レシピの ID と，レシピの入力・出力の製品の ID は，`GameReader` がデータセットに書くものと同じ取り方にする（`GameReader.ReadMachineRecipe` を読み，同じ関数を使うか，同じ決まりで読む．データセットと ID が合わないと，アプリが全部落とす）．
- 口: `IsConnectedAsOutput` → `Output`，`IsConnectedAsInput` → `Input`，ほかは `None`．`ConnectedEntityId` は，つながった先の口の持ち主の ID（無ければ −1）．`AllowedProductIds` は，機械の出口で「その口から出る製品」が公開の API で分かるときだけ入れ，分からなければ null（どちらにしたかを報告に書く）．
- `SelectionTool`: ボタンを押すとモードに入る．左ボタンを押した所から離した所までの四角を表示し，離したら，`SelectionReader.Read` → `FactoryImportAssembler.Assemble` → 箱が 1 つ以上なら，`SerialWorker` の上で `FactoryImportFiles.Write` → モードを抜ける．右クリックか Esc でやめる．ゲームの値を読むのは，メインスレッド（`InputUpdate`）の中だけ．
- ボタンの名前: 英語「Export to Factory Planner」，日本語「Factory Planner へ書き出す」．ゲームの言語が日本語かどうかを公開の API で素直に取れれば切り替え，取れなければ英語だけ．
- 知らせ: 結果（「機械 N 台・線 M 本を書き出しました」／「箱にできる機械がありません」）を，ゲームの画面に 1〜2 行で出せる公開の API が素直に見つかれば出す．見つからなければ，ログだけ（報告に書く）．
- ログ（`Log.Info`．頭に `FactoryPlannerExport:`）: ボタンを足した（どちらの関数で）／四角の 4 つの数／読んだ建物の数（機械・通すだけ・ほか）／箱と線の数と，書いたファイルのパス．失敗は `Log.Exception`．
- ボタンを足すのに失敗しても，いまの書き出し（`ExportPump`）は動く．その逆も同じ（別々の try で囲む）．`Unhook`／`Dispose` で，モードを抜けて，登録を外す．セーブに残る登録（`AddNonSaveable` でないもの）を使わない．`IsUiOnly` は真のまま．

- [ ] **Step 1（テストを先に）:** `FactoryImportFiles.NewFilePath`: 名前の形（`20270102-123456-789.json`）／重なると `-2`，もう 1 回重なると `-3`／`imports` の下．`Write`: 一時フォルダで，フォルダが無くても書け，読み手（`FactoryImportReader`）で読める．
- [ ] **Step 2:** `SelectionReader` を実装し，MOD がビルドできること（警告 0）．
- [ ] **Step 3:** `SelectionTool` を実装し，`FactoryPlannerExportMod.Start` から登録する．MOD がビルドできること．
- [ ] **Step 4:** 自分の差分を読み，「してはいけないこと（製品）」の 1 つずつについて，どの行がそれを守っているかを報告に書く．コンパイルでしか確かめていない API の一覧（作者が実機で見る所）も報告に書く．
- [ ] **Step 5:** `dotnet build FactoryPlanner.slnx`，MOD のビルド，テスト．コミット `feat(mod): 範囲を囲んで，Factory Planner へ書き出すボタンを足す`．

### Task 6: 文書（README・CHANGELOG・設計書）【軽】

**Files:**
- Modify: `README.md`，`CHANGELOG.md`，`docs/superpowers/specs/2027-01-02-import-from-game-design.md`（「実機で最初に確かめること」に，作った結果を足す）

- [ ] **Step 1:** README（英語と日本語の両方．いまの節の書き方に合わせる）に，使い方を足す: MOD を入れてゲームでセーブを読み込む → 左下のボタンを押す → 範囲をドラッグ → アプリに新しいタブが出る．つながりはコンベアとパイプだけ（トラックは線にならない），機械のほかの建物は箱にならない，複数レシピの機械は割って数える，も書く．
- [ ] **Step 2:** CHANGELOG の未リリースの節に足す．
- [ ] **Step 3:** 設計書に，Task 5 の報告の「どの関数にしたか」「コンパイルでしか確かめていない API」を写す．
- [ ] **Step 4:** コミット `docs: ゲームからの取り込みの使い方を書く`．

---

## 最後に，作者が手で確かめること

1. `tools\install.ps1` で MOD を入れ直し，ゲームを起動してセーブを読み込む．
2. 左下（だめなら下の中央）に，ボタン「Factory Planner へ書き出す」が出ている．
3. 押して，工場をドラッグして囲むと，四角が出る．離すと，モードを抜ける．右クリックか Esc で，やめられる．
4. `%LOCALAPPDATA%\FactoryPlanner\datasets\<ゲーム名>\imports\` にファイルができる（アプリを起動していれば，すぐ `done` へ移る）．
5. アプリに，新しいタブ「取り込み …」が出て，箱の台数と線が，ゲームの工場と合っている．
6. アプリを閉じたまま書き出し，あとで起動すると，取り込まれる．
7. うまくいかないときは，ゲームのログの `FactoryPlannerExport:` の行（ボタンを足した／四角／建物の数／ファイル）で，どこまで進んだかを見る．
