# 画面のアプリ（計画 B）Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** WPF + Nodify のアプリ `FactoryPlanner.exe` を作る．MOD が書き出したデータセットを読み，機械の箱を並べて線でつなぎ，月あたりの収支を見て，計画ファイル（`.fplan`）に保存できる．ゲームなしで動く．

**Architecture:** 計算と保存は Core（計画 A）に任せる．アプリは「いまの状態」（計画の履歴，選んだデータ，言語，「解放済みだけ」）を 1 つの入れ物 `PlannerState` に持つ．画面の各部（編集面，左の一覧，右の収支）の裏側は，`PlannerState.Refreshed` を受けて自分の表示用の値を作り直すだけで，互いを知らない．窓・ファイル選択・確認の窓は `IDialogs` の後ろに置き，裏側は窓なしでテストする．Nodify の型を使うのは XAML（`Views`）だけ．

**Tech Stack:** C#，.NET 11（`net11.0-windows`），WPF，Nodify 7.3.0，xunit v3，PowerShell 7．

**Spec:** `docs/superpowers/specs/2026-12-27-factory-planner-foundation-design.md` の「アプリ」（237〜405 行），「見本のデータ」「リポジトリ」「配り方」「テスト」（407〜454 行），「実機での確かめ方」の 10〜17．計画 A の末尾の「次の計画への申し送り」（`docs/superpowers/plans/2026-12-28-foundation-a-core.md` の 2781 行から）も読む．見本の画面は `docs/superpowers/specs/assets/2026-12-27-editor-mockup.html`．

## Global Constraints

- してはいけないこと（設計書から）: ゲームが起動していることを前提にする（アプリが実行時に本体の Web API を読む，など）／ゲームのファイルと，実機から書き出したデータセットを，リポジトリに入れる／外部へ通信する／開いた計画の中身を，黙って消す・書き換える．
- 実装者とテストが書いてよい場所は，リポジトリの中と `%TEMP%\FactoryPlannerTests\` の下だけ．`%LOCALAPPDATA%\FactoryPlanner` は，読まない・書かない（テストは，置き場所の根を一時フォルダにして部品を作る．`AppPaths.Default` をテストから使わない）．ビルドした `FactoryPlanner.exe` を起動しない（本物の置き場所に設定とログを書くため）．`%APPDATA%\Captain of Industry` に触らない．ゲームを起動しない・操作しない．
- テストは，モーダルの窓（`MessageBox`，`ShowDialog`，ファイル選択）を出さない．WPF の部品を作るテストは `Sta.Run` の中で動かし，`Application` を作らない．窓を表示するときは，画面の外（`Left = -32000`）に，`ShowActivated = false`・`ShowInTaskbar = false` で出し，テストの終わりに閉じる（作者が同じ PC を使っている）．
- NuGet のパッケージは，アプリに Nodify 7.3.0 だけ．テストは `Core.Tests` と同じもの．ほかは足さない．
- Core の公開 API は，Task 9 の `RecipeCandidates.All` を足すほかは変えない．
- 画面の文言は `Texts` の表（Task 2）だけに置く．XAML とコードに直に書いてよいのは，記号（`×`，`→`，`+`，`−`，`—`，`?`，`<0.1`，`▾`，`↶`，`↷`，`⟳`，`✎`）と，言語の名前（`日本語`，`English`）と，`Factory Planner` だけ．
- 色の値は `Themes/Colors.xaml` だけに書く（Task 13）．
- アプリの型は `internal`（XAML が要るもの — 窓，`UserControl`，マークアップ拡張，コンバーター — は `public` でよい）．名前空間は `YuukaDev.FactoryPlanner.App.<フォルダ名>`．
- テストと例のデータは架空のものだけ（`tests/data/sample` の見本）．ゲームの ID・名前・数字・画像を入れない．
- 警告 0（`TreatWarningsAsErrors`）．コメントと docstring は日本語．句読点は「，」「．」（「、」「。」を使わない．画面の文言も同じ）．
- コミットは `<型>(スコープ): タイトル`，日本語．`Co-Authored-By` や「Generated with」の行を付けない．push しない．
- ネットワークは NuGet の復元だけ．
- コマンド: `dotnet build FactoryPlanner.slnx`／`dotnet test --solution FactoryPlanner.slnx`／1 件だけなら `dotnet test --project tests/YuukaDev.FactoryPlanner.App.Tests --filter-method "*.クラス.メソッド"`．

## Review Focus

設計書が求めているのに，ふつうのテストでは通らない入力．それぞれ，持ち主の Task にテストを置く．

1. 開いた計画の箱が，選んでいるデータに無い（建物・レシピが無い，知らない `kind`，線の先の口が無い）→ 消さずに灰色で出し，線も残す．保存しても，ファイルの中身が変わらない（Task 6 の `Missing…` / `…PhantomPort`，Task 12 の `Save_KeepsMissingNodes`）．
2. 台数と量の欄に，数字でないもの・全角の数字・0・負の数・長すぎる数 → 例外を出さない．読めるものは読み，読めないものは元の値に戻す（Task 3 の `AmountTextTests`，Task 7 の `CountText_…`，Task 11 の `Amount_…`）．
3. 保存に失敗する（書けない場所）・壊れたファイルや新しすぎるファイルを開く → 知らせて，いまの計画と「未保存」の印を保つ（Task 12 の `Save_Fails_…`，`Open_Broken…`）．
4. 設定が壊れている，最近開いたファイルや最後のデータセットが無くなっている，窓の位置が画面の外 → 既定に戻して起動する（Task 4 の `Load_…`，Task 4 の `FitTo_…`，Task 12 の `Start_LastUsedMissing_…` / `OpenRecent_MissingFile_…`）．
5. アプリを開いたまま，ゲームが同じデータセットを書き出し直す → 読み直しても，計画・履歴・「未保存」の印はそのまま．同じデータセットを選び直し，絵も新しくなる．絵のファイルを開いたままにしない（Task 5 の `Get_DoesNotHoldFile`，Task 12 の `Reload_…`）．

## この計画で決めた細部

設計書に無い，または設計書が「実装で決めてよい」とした点（設計者の判断．違えば直す）．

- **置く刻み**: 箱の位置は 20 px の刻みに合わせる（見本の点の間隔）．
- **左の一覧から足す箱**: いま見えている範囲のまん中に置く．重なるなら，右下へ 40 px ずつずらす．足した箱を選んだ状態にする．
- **丸の操作**: 丸を押す（その場で離す）と候補．丸から別の丸へ引くと線．空いた所で離したら，何もしない（設計書の「後回し」）．入口から出口へ引いても，線は出口 → 入口になる．
- **候補**: 行に，足される台数（`× 2`）を出す．選んだあと，足した箱を選んだ状態にする．計画・データ・言語・「解放済みだけ」が変わったら，候補を閉じる．捨てる入口の候補は 1 台（余力を埋める台数にはしない）．届いていない量が無い入口には，「手入力の箱で入れる」を出さない（量 0 の箱を足しても，意味が無いため）．
- **線を消す**: 線を押して選び `Delete`，または `Alt` + クリック（Nodify の標準）．丸を `Alt` + クリックすると，その丸の線が全部消える（同上）．
- **キー**: `Ctrl+Z` 元に戻す，`Ctrl+Y` と `Ctrl+Shift+Z` やり直し，`Ctrl+S` 保存，`Ctrl+Shift+S` 名前を付けて保存，`Ctrl+O` 開く，`Ctrl+N` 新規，`Delete` 選んだ箱と線を消す．拡大縮小（ホイール），移動（右ドラッグ・中ドラッグ），全選択（`Ctrl+A`），範囲選択（左ドラッグ）は Nodify の標準のまま．拡大率は 0.25〜2．
- **台数の欄**: `Enter` か，欄の外を押すと確定．`Esc` で元の値に戻す．確定したら，フォーカスを編集面に戻す（続けて `Ctrl+Z` が効くように）．1〜999999．全角の数字も読む．
- **手入力の箱**: 別の小さな窓で中身を変える（題，入口の行，出口の行．製品は検索して足す）．左の「＋ 手入力の箱」は，先にこの窓を出し，「決定」で箱を足す．箱の上の鉛筆のボタンで，あとから変えられる．
- **知らせの欄**: 窓の下に 1 行．つなげなかった理由，保存したこと，データを読み直したことなどを出す．計画が変わると消える．
- **データの読み直し**: 上のボタン（`⟳`）と，窓が前に出たとき（データセットのフォルダの中のファイルの更新時刻が変わっていたときだけ）．
- **見本のデータ**: EXE に入れておく．使えるデータセットが 1 つも無いとき，中央に入れ方の案内と「見本のデータで試す」を出す．押すと `%LOCALAPPDATA%\FactoryPlanner\sample\sample-factory\` に取り出して選ぶ．取り出したあとは，上の一覧の最後に `［見本］` と付けて出る．
- **保存するゲーム名**: そのとき選んでいるデータのもの．データを選んでいなければ，開いたファイルに書いてあったものを保つ．
- **検索**: 空白で区切った語の全部が，部分一致（大文字・小文字を区別しない）．見るのは，建物の名前と ID，レシピの ID，入出力の製品の名前と ID．名前は，いま画面に出ているもの．
- **収支**: 行が無い欄は，見出しごと出さない．合計の電力は，消費と発電を別の行で出す．
- **絵が無いもの**: 灰色の角丸の四角を出す．
- **設定に覚えるもの**: 言語，最後に使ったデータセット（フォルダ），最近開いたファイル（10 件），窓の位置と大きさ．「解放済みだけ」は覚えない（起動のたびにオン）．
- **新しい版の .NET だけが入っている PC**: そのまま動かす（`RollForward=Major`）．
- **起動の引数**: 最初の引数が計画ファイルなら，それを開く（関連付けは作らない）．
- **量の出し方**: 画面の量は `QuantityFormat.Format`（整数はそのまま，端数は小数第 1 位）．0 より大きいのに `0.0` になる量は `<0.1` と出す．不足の札の負の記号は `−`（U+2212）．
- **箱の上の段の要約**: 入力は先頭の 2 つ，出力は先頭の 1 つの名前（`見本の鉱石 + 見本の燃料 → 見本の溶湯`）．捨てるレシピには `（捨てる）` を付ける．発電するレシピは，出力に `電力` を足す．全部の入出力は，ツールチップと左の一覧に出す．
- **データに無い箱の台数**: 出すだけで，打ち替えられない．
- **未保存の印**: 計画の中身の変更だけで付く．表示位置（拡大縮小・移動）と，選んでいるデータを変えただけでは付かない（保存すれば，どちらも書かれる）．
- **設定の保存**: 言語・最後に使ったデータセット・最近開いたファイルは，変わったときに書く．窓の位置と大きさは，閉じるときに書く．

## 確かめてある Nodify の動き（2026-12-28．捨てプロジェクトで，画面の外の窓を使って確認）

実装は，これを前提にしてよい．

- XAML の名前空間は `xmlns:nodify="https://miroiu.github.io/nodify"`．7.3.0 は `net11.0-windows` で動く．
- `NodifyEditor` の `ItemsSource`（箱），`Connections`（線），`SelectedItems`（`ObservableCollection<object>`），`SelectedConnections`（`ObservableCollection<LinkViewModel>`），`PendingConnection`，`ViewportLocation` / `ViewportZoom`（`Mode=TwoWay`）は，裏側の値と両方向に同期する．`ViewportSize` は読み取り専用なので，`ViewportUpdated` イベントで裏側へ写す．
- 箱の位置は，`ItemContainerStyle` で `<Setter Property="Location" Value="{Binding Location}" />`．ドラッグの最中は裏側の `Location` は変わらず，終わったときに変わる．`ItemsDragCompletedCommand` が呼ばれた時点で，裏側の `Location` は新しい値になっている．裏側から `Location` を変えると，箱が動く．
- 丸は `nodify:Connector`．`Anchor="{Binding Anchor, Mode=OneWayToSource}"` と `IsConnected="{Binding IsConnected}"` を付ける．`Anchor` は，`IsConnected` が真の間だけ更新される（つながっていない丸は 0,0 のまま）．
- `nodify:PendingConnection` の `StartedCommand` の引数は，始めた丸の `DataContext`．`CompletedCommand` の引数は，丸の上で離したらその丸の `DataContext`，**始めた丸の上でそのまま離したら（押しただけ）始めた丸と同じもの**，**空いた所で離したら null**（`AllowOnlyConnectors="True"` のとき）．
- 線は `nodify:Connection`（`Source` と `Target` に両端の `Anchor`，`Text` に線の上の文字）．`nodify:BaseConnection.IsSelectable="True"` を付けると，押して選べる（`SelectedConnections` に入る）．線の `Alt` + クリックで `RemoveConnectionCommand`（引数は線の `DataContext`），丸の `Alt` + クリックで `DisconnectConnectorCommand`（引数は丸の `DataContext`）．
- 箱を裏側の一覧から消すと，選択からも外れる．
- `NodifyEditor.ItemContainers` は公開されていない．テストで箱の入れ物を数えるときは，ビジュアルツリーから `ItemContainer` を探す．
- 発行（`dotnet publish -r win-x64 --self-contained false -p:PublishSingleFile=true`）で，Nodify を含む 1 つの EXE になり，起動する．

## ファイルの構成

```
src/YuukaDev.FactoryPlanner.App/
  YuukaDev.FactoryPlanner.App.csproj     WinExe．アセンブリ名 FactoryPlanner
  App.xaml(.cs)                          起動
  MainWindow.xaml(.cs)                   枠（上の帯，左，中央，右，下の知らせ）
  Mvvm/        ObservableObject.cs, RelayCommand.cs
  Localization/ UiLanguage.cs, Texts.cs, Loc.cs, TextExtension.cs
  State/       PlannerState.cs, ManualEdit.cs, AmountText.cs, DisplayText.cs
  Services/    AppPaths.cs, AppSettings.cs, SettingsStore.cs, AppLog.cs, DatasetLibrary.cs, DatasetLabels.cs, IconCache.cs
  Editor/      EditorViewModel.cs, NodeViewModel.cs, PortViewModel.cs, LinkViewModel.cs, PendingLinkViewModel.cs,
               CandidatesViewModel.cs, NodePlacement.cs
  Panels/      RecipeListViewModel.cs, RecipeSearch.cs, BalanceViewModel.cs, ManualEditorViewModel.cs
  Shell/       MainViewModel.cs, IDialogs.cs, WindowsDialogs.cs
  Views/       EditorView.xaml(.cs), RecipeListView.xaml(.cs), BalanceView.xaml(.cs), EmptyStateView.xaml(.cs),
               ManualEditorWindow.xaml(.cs), IconConverter.cs, TextBoxCommit.cs
  Themes/      Colors.xaml, Controls.xaml
tests/YuukaDev.FactoryPlanner.App.Tests/
  YuukaDev.FactoryPlanner.App.Tests.csproj, GlobalUsings.cs
  Sta.cs, BindingErrorWatch.cs, VisualTree.cs, WindowShot.cs, SampleData.cs, Plans.cs（テスト用の補助）
  ViewHost.cs, RepositoryPaths.cs（画面のテスト用の補助．Task 13），Shell/FakeDialogs.cs（窓の偽物．Task 12）
  <フォルダ名>/<クラス名>Tests.cs        src と同じフォルダ分け
src/YuukaDev.FactoryPlanner.Core/Candidates/RecipeCandidates.cs   （変更: All を足す．Task 9）
FactoryPlanner.slnx                                                （変更: 2 つのプロジェクトを足す）
tools/publish.ps1, README.md                                       （新規．Task 15）
```

## 進め方（全 Task に共通）

- 「重」の Task は，テストを先に書き，落ちるのを見てから（コンパイルエラーも「落ちた」に数える）実装する．「軽」は，あとから書いてよい．
- テストのクラスは，名前空間 `YuukaDev.FactoryPlanner.App.Tests`（フォルダに関係なく）．メソッド名は英語で，上に日本語のコメントを 1 行．
- 表で書いたテストは，1 行を 1 つのテスト（`[Fact]` か `[Theory]`）にする．名前・入力・期待は，表のとおり．**期待値は設計書と計画から来ている．** 通らないときは実装を直す．期待値のほうが間違っていると考えたら，直さずに，理由を付けて報告する．
- 表に無いテストを足してよい（境界や，起こりうる失敗）．足したものは報告に書く．
- 見本のデータ（`tests/data/sample`）の数字: 1 台・月あたり，炉（`SampleSmelter` / `SampleSmeltOre`）は 鉱石 24 + 燃料 6 → 溶湯 18 + かす 6 + 煙 12．鋳型（`SampleCaster`）は 溶湯 12 → 板 12（労働者 2，40 kW）．作業台（`SampleBench`）は 板 30/7 → 部品 18/7．排気口（`SampleVent`．捨てる）は 煙 45 → もや 15．ボイラーは 水 24 + 燃料 6 → 蒸気 24．タービンは 蒸気 24 → 回転力 500（割らない量）．発電機は 回転力 500 → 発電 450 kW．かくはん機は 水 25 + 鉱石 5 → ゲル 15 + かたまり `?`（量が決まっていない）．解放されていないのは，炉の 2 つ目のレシピ（`SampleSmeltOreRich`．溶湯 30）と，研究棟（`SampleLab`．建物ごと）．名前は `見本の炉` / `Sample smelter` の形で，`Sample_Lump`（見本のかたまり）だけ英語の名前が無い．
- 製品のコードを壊して落ちるのを見る確認は，「重」で，最初から通ってしまったテストのうち，大事な不変条件だけ．1 Task 2 か所まで．
- 連続実行は，タイミングに依存する新しいテストだけを 3 回まで．
- フォルダの名前に `Log`，`Logs`，`Debug`，`Release`，`Packages`，`publish` を使わない（`.gitignore` に当たって追跡されない）．
- 文言の表（`Texts.cs`）は Task 2 で全部入れてある．足りない鍵に気づいたら，足してよいが，報告に書く（並行の作業と当たるため）．ほかの Task の持ち物のファイルは変えない．変えないと進めないと分かったら，変えずに報告する．

---

### Task 1: アプリの骨組み（軽）

**Files:**
- Create: `src/YuukaDev.FactoryPlanner.App/YuukaDev.FactoryPlanner.App.csproj`，`App.xaml`，`App.xaml.cs`，`MainWindow.xaml`，`MainWindow.xaml.cs`，`Mvvm/ObservableObject.cs`，`Mvvm/RelayCommand.cs`
- Create: `tests/YuukaDev.FactoryPlanner.App.Tests/YuukaDev.FactoryPlanner.App.Tests.csproj`，`GlobalUsings.cs`，`Sta.cs`，`BindingErrorWatch.cs`，`VisualTree.cs`，`WindowShot.cs`，`SampleData.cs`，`Plans.cs`，`Mvvm/RelayCommandTests.cs`，`MainWindowTests.cs`
- Modify: `FactoryPlanner.slnx`

**Interfaces:**
- Consumes: Core の全部（`ProjectReference`）．
- Produces（あとの Task が使う）:
  - `ObservableObject`（`protected bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)`，`protected void Raise([CallerMemberName] string? name = null)`）
  - `RelayCommand(Action execute, Func<bool>? canExecute = null)` と `RelayCommand<T>(Action<T?> execute, Func<T?, bool>? canExecute = null)`（どちらも `ICommand`．`RaiseCanExecuteChanged()` を持つ．`RelayCommand<T>` は，引数が `T` でないとき（null を含む）`default` を渡す）
  - テストの補助: `Sta.Run(Action)`，`BindingErrorWatch`（`Messages`），`VisualTree.Descendants<T>(DependencyObject)`，`WindowShot.Save(FrameworkElement element, string name) : string`，`SampleData.Folder` / `SampleData.Load() : Dataset` / `SampleData.CopyTo(string datasetsRoot, string folderName) : string`，`TempFolder`（`Core.Tests` のものをリンク），`Plans`（下）

- [ ] **Step 1: プロジェクトを作る**

`YuukaDev.FactoryPlanner.App.csproj`:

```xml
<Project Sdk="Microsoft.NET.Sdk">

  <PropertyGroup>
    <OutputType>WinExe</OutputType>
    <TargetFramework>net11.0-windows</TargetFramework>
    <UseWPF>true</UseWPF>
    <AssemblyName>FactoryPlanner</AssemblyName>
    <RootNamespace>YuukaDev.FactoryPlanner.App</RootNamespace>
    <!-- .NET 11 が無く，新しい版だけが入っている PC でも動かす． -->
    <RollForward>Major</RollForward>
  </PropertyGroup>

  <ItemGroup>
    <!-- 画面の裏側（internal）を，テストから直接作って確かめるため． -->
    <InternalsVisibleTo Include="YuukaDev.FactoryPlanner.App.Tests" />
  </ItemGroup>

  <ItemGroup>
    <PackageReference Include="Nodify" Version="7.3.0" />
    <ProjectReference Include="..\YuukaDev.FactoryPlanner.Core\YuukaDev.FactoryPlanner.Core.csproj" />
  </ItemGroup>

  <ItemGroup>
    <!-- 見本のデータを EXE に入れる（データセットが無いときの「試す」用）．名前は sample/dataset.json，sample/icons\<名前>.png の形になる． -->
    <EmbeddedResource Include="..\..\tests\data\sample\**\*" LogicalName="sample/%(RecursiveDir)%(Filename)%(Extension)" />
  </ItemGroup>

</Project>
```

テストのプロジェクトは，`tests/YuukaDev.FactoryPlanner.Core.Tests/YuukaDev.FactoryPlanner.Core.Tests.csproj` と同じパッケージと版で，`TargetFramework` を `net11.0-windows`，`<UseWPF>true</UseWPF>` にし，参照を App と Core にする．足すもの:

```xml
  <ItemGroup>
    <!-- 一時フォルダの補助は，Core.Tests のものを使う． -->
    <Compile Include="..\YuukaDev.FactoryPlanner.Core.Tests\TempFolder.cs" Link="TempFolder.cs" />
    <!-- 見本のデータを，テストの出力の sample\ へ写す． -->
    <None Include="..\data\sample\**\*" Link="sample\%(RecursiveDir)%(Filename)%(Extension)" CopyToOutputDirectory="PreserveNewest" />
  </ItemGroup>
```

`GlobalUsings.cs` に，`System.Windows`，Core の名前空間（`Core.Tests` の `GlobalUsings.cs` から `Export` を除いたもの），`YuukaDev.FactoryPlanner.Core.Tests`（`TempFolder` のため），`YuukaDev.FactoryPlanner.App.Mvvm` を書く．アプリのほかの名前空間は，各テストのファイルの先頭に `using` で書く（並行の作業が同じファイルを変えないように，`GlobalUsings.cs` は Task 1 のあと変えない）．

`FactoryPlanner.slnx` の `/src/` に App を，`/tests/` に App.Tests を足す．

- [ ] **Step 2: MVVM の土台と，空の窓**

`ObservableObject` と `RelayCommand` は，PlayLedger のもの（`C:\dev\repo\public\PlayLedger\src\YuukaDev.PlayLedger.Viewer\Mvvm\`）と同じ作りにし，`internal` にして，`RelayCommand<T>` を足す．
`App.xaml` は `StartupUri` を書かない．`App.xaml.cs` の `OnStartup` は `new MainWindow().Show()` だけ（Task 14 で本物にする）．`MainWindow.xaml` は，題が `Factory Planner` の空の窓．

- [ ] **Step 3: テストの補助**

- `Sta.cs`，`BindingErrorWatch.cs`: PlayLedger の同名のファイル（`C:\dev\repo\public\PlayLedger\tests\YuukaDev.PlayLedger.Viewer.Tests\`）を写し，名前空間を変える（同じ作者・同じライセンス）．コメントの中の PlayLedger 固有の話（`Texts.Current`，CI の上限）は，このプロジェクトに合うように直す．
- `VisualTree.Descendants<T>(DependencyObject root) : IEnumerable<T>`: ビジュアルツリーを深さ優先でたどる．
- `WindowShot.Save(FrameworkElement element, string name) : string`: `RenderTargetBitmap`（96 dpi，要素の `ActualWidth` × `ActualHeight`）で PNG にして，`%TEMP%\FactoryPlannerTests\shots\<name>.png` に書き（上書き），その場所を返す．人とコントローラが目で見るためのもので，中身は確かめない．
- `SampleData`: `Folder` はテストの出力の `sample`．`Load()` は `DatasetReader.Read(Folder)`．`CopyTo(datasetsRoot, folderName)` は，見本を `<datasetsRoot>\<folderName>\` へ写して，その場所を返す．
- `Plans`（計画を短く作る）: `Plans.Machine(Plan plan, string buildingId, string recipeId, int count = 1, double x = 0, double y = 0) : (Plan Plan, string Id)`（`PlanEdits.AddMachineNode`），`Plans.Manual(Plan plan, string title, string outputs = "", string inputs = "", double x = 0, double y = 0) : (Plan Plan, string Id)`（`"Sample_Ore:60, Sample_Fuel:2.5"` の形），`Plans.Link(Plan plan, string fromId, string toId, string productId) : Plan`（`PlanEdits.AddLink`）．

- [ ] **Step 4: テスト**

| テスト | 確かめること |
|---|---|
| `RelayCommandTests.Execute_RunsAction_AndHonorsCanExecute` | `canExecute` が false の間 `CanExecute` は false．`Execute` で処理が 1 回動く |
| `RelayCommandTests.Generic_PassesTypedParameter_OrDefault` | `RelayCommand<string>` に `"a"` → `"a"`，`5` → null，null → null |
| `RelayCommandTests.RaiseCanExecuteChanged_RaisesEvent` | イベントが 1 回上がる |
| `MainWindowTests.Window_CanBeCreated` | `Sta.Run` の中で `new MainWindow()` が例外を出さず，`Title` が `Factory Planner` |
| `MainWindowTests.Sample_IsEmbedded` | `typeof(MainWindow).Assembly.GetManifestResourceNames()` に `sample/dataset.json` があり，`sample/icons` で始まる名前が 19 個 |

- [ ] **Step 5: 確かめてコミット**

Run: `dotnet build FactoryPlanner.slnx` → 警告 0．`dotnet test --solution FactoryPlanner.slnx` → すべて通る（既存の分 + 新しい分）．
Commit: `chore(app): 画面のアプリとテストのプロジェクトを足す`

---

### Task 2: 文言と言語（軽）

**Files:**
- Create: `src/YuukaDev.FactoryPlanner.App/Localization/UiLanguage.cs`，`Texts.cs`，`Loc.cs`，`TextExtension.cs`
- Test: `tests/YuukaDev.FactoryPlanner.App.Tests/Localization/LocTests.cs`

**Interfaces:**
- Produces:

```csharp
namespace YuukaDev.FactoryPlanner.App.Localization;

public enum UiLanguage { Japanese, English }

internal static class Texts
{
    public static IReadOnlyCollection<string> Keys { get; }
    /// 無い鍵は，鍵そのものを返す（画面を止めない）．
    public static string Get(UiLanguage language, string key);
}

/// 画面の文言．言語を変えると，結び付けている所が全部変わる．
public sealed class Loc : INotifyPropertyChanged
{
    /// XAML が使う 1 つ．裏側のクラスは，コンストラクタで受け取る（テストは自分の Loc を作る）．
    public static Loc Instance { get; }
    public Loc(UiLanguage language = UiLanguage.Japanese);
    /// 変わったら PropertyChanged("Item[]") と PropertyChanged("Language") を上げ，そのあと LanguageChanged．同じ値なら何もしない．
    public UiLanguage Language { get; set; }
    public event Action? LanguageChanged;
    public string this[string key] { get; }
    /// string.Format(CultureInfo.InvariantCulture, this[key], args)
    public string Format(string key, params object?[] args);
    /// データセットの名前を引く言語コード（"ja-JP" / "en-US"）．
    public string DataLanguage { get; }
    public static UiLanguage FromCulture(CultureInfo culture);   // 言語が ja なら Japanese，ほかは English
    public static string ToCode(UiLanguage language);            // "ja" / "en"（設定に書く値）
    public static UiLanguage? FromCode(string? code);            // "ja" / "en" 以外は null
}

/// XAML で {l:Text menu.file} と書く．Loc.Instance の添字への結び付け（Mode=OneWay）を返すので，言語を変えると，その場で変わる．
[MarkupExtensionReturnType(typeof(object))]
public sealed class TextExtension(string key) : MarkupExtension
```

- [ ] **Step 1: 文言の表を `Texts.cs` に入れる**

次の表のとおり（鍵，日本語，英語）．表の中の `\|` は縦棒 1 文字，`\n` は改行 1 つ．`{0}` などは `string.Format` の差し込み．`badge.shortage` の負の記号は `−`（U+2212）．

| 鍵 | 日本語 | English |
|---|---|---|
| `app.title` | Factory Planner | Factory Planner |
| `file.untitled` | 無題 | Untitled |
| `file.filter` | 計画ファイル (*.fplan)\|*.fplan\|すべてのファイル (*.*)\|*.* | Plan files (*.fplan)\|*.fplan\|All files (*.*)\|*.* |
| `menu.file` | ファイル | File |
| `menu.new` | 新規 | New |
| `menu.open` | 開く… | Open… |
| `menu.save` | 保存 | Save |
| `menu.saveAs` | 名前を付けて保存… | Save As… |
| `menu.recent` | 最近開いたファイル | Recent files |
| `bar.undo` | 元に戻す | Undo |
| `bar.redo` | やり直し | Redo |
| `bar.dataset` | データ | Data |
| `bar.reload` | データを読み直す | Reload data |
| `bar.language` | 言語 | Language |
| `bar.unit` | 単位 | Unit |
| `bar.perMonth` | 月あたり | per month |
| `dataset.label` | {0}（MOD {1}・{2} 書き出し） | {0} (mods: {1}, exported {2}) |
| `dataset.label.noTime` | {0}（MOD {1}） | {0} (mods: {1}) |
| `dataset.sample` | {0}［見本］ | {0} [sample] |
| `dataset.tooOld` | {0}（形式が古い．ゲームで読み込み直す） | {0} (old format: load the save in the game again) |
| `dataset.tooNew` | {0}（形式が新しい．アプリが古い） | {0} (newer format: this app is too old) |
| `dataset.broken` | {0}（読めない） | {0} (unreadable) |
| `left.search` | 検索 | Search |
| `left.unlockedOnly` | 解放済みだけ | Unlocked only |
| `left.addManual` | ＋ 手入力の箱 | + Manual box |
| `left.empty` | 当てはまるレシピがありません． | No matching recipes. |
| `left.hint` | 押すと，箱が 1 つ足される．量は 1 台・月あたり． | Click to add one box. Amounts are per machine, per month. |
| `left.locked` | 未解放 | locked |
| `editor.empty` | 左の一覧から選ぶと，ここに箱が足されます． | Pick a recipe on the left to add a box here. |
| `node.missing` | このデータに無い | Not in this data |
| `node.manual.subtitle` | 製品と量を手で入れる箱 | Products and amounts entered by hand |
| `node.manual.defaultTitle` | 手入力 | Manual |
| `node.manual.edit` | 中身を変える | Edit |
| `node.disposal` | {0}（捨てる） | {0} (disposal) |
| `node.power` | 電力 | power |
| `node.count` | 台数 | Machines |
| `badge.shortage` | 不足 −{0} | short −{0} |
| `badge.external` | 外から | external |
| `badge.headroom` | 余力 {0} | spare {0} |
| `badge.surplus` | 余り +{0} | surplus +{0} |
| `hint.moreMachines` | {0}をあと {1} 台で足りる | {1} more {0} would cover this |
| `cand.producers` | {0} を作るレシピ | Recipes that make {0} |
| `cand.consumers` | {0} を使うレシピ | Recipes that use {0} |
| `cand.perMachine` | 1 台で {0} {1} | {1} {0} per machine |
| `cand.count` | × {0} | × {0} |
| `cand.manual` | 手入力の箱で入れる | Supply from a manual box |
| `cand.manual.amount` | {0} {1} | {1} {0} |
| `cand.hidden` | 未解放の {0} 件は隠している． | {0} locked recipes are hidden. |
| `cand.none` | 当てはまるレシピがありません． | No matching recipes. |
| `cand.hint` | 選ぶと箱が足され，線がつながる． | Pick one to add a box and connect it. |
| `right.title` | 収支 | Balance |
| `right.subtitle` | 月あたり・全台フル稼働の前提 | per month, all machines at full rate |
| `right.shortage` | 不足 | Short |
| `right.external` | 外から要る | Needed from outside |
| `right.surplus` | 余る・できる | Surplus / produced |
| `right.disposal` | 捨てる | Disposed |
| `right.shortage.note` | 作る {0}・使う {1} | made {0}, used {1} |
| `right.external.manual` | 手入力の箱から | from manual boxes |
| `right.external.partManual` | うち手入力の箱から {0} | {0} from manual boxes |
| `right.disposal.note` | 余力 {0} | spare {0} |
| `right.machines` | 機械 | Machines |
| `right.machines.value` | {0} 台 | {0} |
| `right.workers` | 労働者 | Workers |
| `right.workers.value` | {0} 人 | {0} |
| `right.power.consumed` | 電力（消費） | Power used |
| `right.power.generated` | 電力（発電） | Power generated |
| `right.kw` | {0} kW | {0} kW |
| `right.empty` | 箱を足すと，ここに収支が出ます． | Add boxes to see the balance here. |
| `manual.window` | 手入力の箱 | Manual box |
| `manual.title` | 題 | Title |
| `manual.inputs` | 入口（使う量） | Inputs (used) |
| `manual.outputs` | 出口（出す量） | Outputs (supplied) |
| `manual.perMonth` | 月あたり | per month |
| `manual.remove` | 消す | Remove |
| `manual.search` | 製品を検索 | Search products |
| `manual.addInput` | 入口に足す | Add as input |
| `manual.addOutput` | 出口に足す | Add as output |
| `manual.noRows` | （行なし） | (no rows) |
| `manual.noProducts` | 当てはまる製品がありません． | No matching products. |
| `manual.invalid` | 量は，0 以上の数で入れてください． | Amounts must be numbers of 0 or more. |
| `manual.ok` | 決定 | OK |
| `manual.cancel` | 取消 | Cancel |
| `empty.title` | データがありません | No data yet |
| `empty.body` | 1. tools\install.ps1 で，書き出し MOD（FactoryPlannerExport）を入れる．\n2. ゲームを起動して，セーブを読み込む．\n3. この画面に戻って「データを読み直す」を押す． | 1. Install the export mod (FactoryPlannerExport) with tools\install.ps1.\n2. Start the game and load a save.\n3. Come back here and press “Reload data”. |
| `empty.sample` | 見本のデータで試す | Try the sample data |
| `notice.saved` | 保存しました: {0} | Saved: {0} |
| `notice.reloaded` | データを読み直しました． | Data reloaded. |
| `notice.dataset.fallback` | 計画のデータ「{0}」が無いので，「{1}」で開きました． | Data “{0}” for this plan was not found; opened with “{1}”. |
| `notice.dataset.missing` | 計画のデータ「{0}」がありません． | Data “{0}” for this plan was not found. |
| `notice.dataset.unusable` | このデータは使えません: {0} | This data cannot be used: {0} |
| `notice.link.direction` | 出口から入口へつないでください． | Connect an output to an input. |
| `notice.link.product` | 製品が違うので，つなげません． | Different products cannot be connected. |
| `notice.link.sameNode` | 同じ箱の口どうしは，つなげません． | Ports of the same box cannot be connected. |
| `notice.link.unknown` | 量が決まっていない口には，つなげません． | A port with an unknown amount cannot be connected. |
| `notice.link.exists` | もうつながっています． | Already connected. |
| `notice.link.noPort` | この口には，つなげません． | This port cannot be connected. |
| `error.open.broken` | 計画ファイルを読めません（中身が壊れています）．\n{0} | Cannot read the plan file (it is damaged).\n{0} |
| `error.open.newer` | この計画ファイルは，新しい版のアプリで作られています．アプリを新しくしてください．\n{0} | This plan file was made by a newer version of the app. Please update the app.\n{0} |
| `error.open.invalid` | 計画ファイルの中身がおかしいので，開けません．\n{0} | The plan file has invalid content and cannot be opened.\n{0} |
| `error.open.io` | ファイルを開けません．\n{0}\n{1} | Cannot open the file.\n{0}\n{1} |
| `error.save.io` | 保存できません．\n{0}\n{1} | Cannot save.\n{0}\n{1} |
| `error.sample` | 見本のデータを取り出せません．ログを見てください． | Cannot extract the sample data. See the log. |
| `error.fatal` | 予期しないエラーが起きたので，終了します．\nログ: {0} | An unexpected error occurred. The app will close.\nLog: {0} |
| `confirm.save` | 「{0}」の変更を保存しますか？ | Save changes to “{0}”? |

- [ ] **Step 2: `Loc` と `TextExtension` を書き，テストする**

| テスト | 確かめること |
|---|---|
| `Texts_EveryKeyHasBothLanguages_NonEmpty` | `Texts.Keys` の全部で，日本語も英語も空でない |
| `Texts_PlaceholdersMatchBetweenLanguages` | 鍵ごとに，`{0}`，`{1}`，`{2}` の集合が，日本語と英語で同じ |
| `Texts_JapaneseUsesFullWidthCommaAndPeriod` | 日本語の文言のどれにも `、` と `。` が無い |
| `Texts_UnknownKey_ReturnsKey` | `Texts.Get(Japanese, "no.such")` は `"no.such"` |
| `Indexer_FollowsLanguage` | `loc["menu.file"]` が `ファイル` → `Language = English` → `File` |
| `Language_Change_RaisesItemAndLanguageChanged_Once` | `PropertyChanged` に `Item[]` と `Language`，`LanguageChanged` が 1 回．同じ値を入れても上がらない |
| `Format_FillsPlaceholders` | `loc.Format("badge.shortage", "6")` は `不足 −6`（`−` は U+2212） |
| `DataLanguage_MapsToCodes` | `ja-JP` / `en-US` |
| `FromCulture_JaIsJapanese_OthersEnglish` | `ja-JP` → Japanese，`en-US`・`fr-FR`・`InvariantCulture` → English |
| `Codes_RoundTrip_AndRejectUnknown` | `FromCode(ToCode(x)) == x`．`FromCode("fr")`，`FromCode(null)`，`FromCode("")` は null |
| `TextExtension_UpdatesWhenLanguageChanges`（`Sta.Run`） | `TextBlock` の `Text` に `new TextExtension("menu.file").ProvideValue(...)` の結び付けを付け，`Loc.Instance.Language` を English → `File`．終わりに Japanese へ戻す |

- [ ] **Step 3: コミット**

Commit: `feat(app): 画面の文言と，言語の切り替えを足す`

---

### Task 3: いまの状態の入れ物（重）

**Files:**
- Create: `src/YuukaDev.FactoryPlanner.App/State/PlannerState.cs`，`State/ManualEdit.cs`，`State/AmountText.cs`，`State/DisplayText.cs`
- Test: `tests/YuukaDev.FactoryPlanner.App.Tests/State/PlannerStateTests.cs`，`State/AmountTextTests.cs`，`State/DisplayTextTests.cs`

**Interfaces:**
- Consumes: `Loc`（Task 2），Core の `PlanHistory`，`PlanCalculator.Calculate`，`Dataset`，`LocalizedNames.Resolve`，`Dataset.ResolveIconPath`．
- Produces:

```csharp
namespace YuukaDev.FactoryPlanner.App.State;

/// 何が変わって，表示を作り直すのか．
[Flags]
internal enum RefreshReason { None = 0, Plan = 1, Dataset = 2, Language = 4, Filter = 8 }

/// 開いている計画と，選んでいるデータ・言語．画面の各部は，これを見る．UI のスレッドからだけ使う．
internal sealed class PlannerState
{
    /// 建物も製品も無い，空のデータ（ゲーム名は ""，FolderPath は null）．データを選んでいないときの代わり．
    /// Dataset のコンストラクタで作る（形式の版は DatasetReader.SupportedFormatVersion，一覧は全部空）．
    public static Dataset NoDataset { get; }
    public PlannerState(Loc loc);
    public Loc Loc { get; }
    /// 新規・開くでも作り直さない（Reset する）．最初は Plan.Empty．
    public PlanHistory History { get; }
    public Plan Plan { get; }                 // History.Current
    public Dataset Dataset { get; }           // 選んでいなければ NoDataset
    public bool HasDataset { get; }
    public bool UnlockedOnly { get; set; }    // 最初は true
    /// いつも，いまの Plan と Dataset から計算したもの．
    public CalcResult Result { get; }
    /// 計画・データ・言語・「解放済みだけ」のどれかが変わり，Result を作り直したあとに上がる．
    public event Action<RefreshReason>? Refreshed;
    /// null は NoDataset．同じインスタンスでも Refreshed(Dataset) を上げる（読み直しのため）．
    public void SetDataset(Dataset? dataset);
    public void Apply(Plan next);             // History.Apply(next)
    public string ProductName(string productId);     // データにあれば，その言語の名前（無ければ，ほかの言語，ID の順）．データに無ければ ID
    public string BuildingName(string buildingId);
    public string? ProductIconPath(string productId);    // 絵のファイルの場所．無ければ null
    public string? BuildingIconPath(string buildingId);
}

/// 手入力の箱の中身（編集の結果）．
internal sealed record ManualEdit(string Title, ImmutableList<ManualItem> Inputs, ImmutableList<ManualItem> Outputs);

/// 打ち込まれた数字を読む．どちらも，NFKC に直して（全角の数字と小数点を半角にする）前後の空白を除いてから読む．例外を出さない．
internal static class AmountText
{
    public const int MaxCount = 999999;
    public const decimal MaxAmount = 999999999m;
    /// 台数: 数字だけ（符号・小数点・指数は不可）で，1〜MaxCount．
    public static bool TryParseCount(string? text, out int count);
    /// 量: 数字と小数点だけ（符号・桁区切り・指数は不可．CultureInfo.InvariantCulture）で，0〜MaxAmount．小数第 4 位に丸める．
    public static bool TryParseAmount(string? text, out decimal amount);
    /// 余分な 0 を付けない（"0.####"，CultureInfo.InvariantCulture）．
    public static string FormatAmount(decimal amount);
}

/// 画面に出す量とレシピの文字を作る（状態を持たない）．
internal static class DisplayText
{
    public const string Unknown = "?";
    public const string Tiny = "<0.1";
    /// QuantityFormat.Format と同じ．ただし，0 より大きいのに "0.0" になる量は Tiny．
    public static string Amount(Rational value);
    /// null は Unknown．
    public static string Amount(Rational? value);
    /// 箱の上の段の要約: 入力の先頭 2 つと，出力の先頭 1 つの名前（例「見本の鉱石 + 見本の燃料 → 見本の溶湯」）．
    public static string RecipeSummary(Recipe recipe, PlannerState state);
    /// 全部の入出力と，1 台・月あたりの量（例「見本の鉱石 24 + 見本の燃料 6 → 見本の溶湯 18 + 見本のかす 6 + 見本の煙 12」）．
    public static string RecipeDetail(Recipe recipe, PlannerState state);
    /// 同じ中身を，絵つきで並べるための形で返す（左の一覧と候補の行が使う）．発電するレシピの出力には，最後に電力（絵なし）が入る．
    public static ImmutableArray<RecipeItemView> RecipeItems(Recipe recipe, PortDirection direction, PlannerState state);
}

/// レシピの入出力の 1 つ（名前，絵のファイルの場所，1 台・月あたりの量の文字）．
internal sealed record RecipeItemView(string Name, string? IconPath, string AmountText);
```

レシピの文字の決まり:
- 入力どうし，出力どうしは ` + ` でつなぎ，間に ` → ` を置く．名前は `state.ProductName`．
- `GeneratedKw` が 0 より大きいレシピは，出力の最後に電力を足す．要約では `node.power`（`電力`），詳しいほうでは `node.power` + 空白 + `right.kw`（`電力 450 kW`）．
- 要約は，捨てるレシピ（`Recipe.IsDisposal`）なら，できた文字を `node.disposal` で包む．
- 詳しいほうの量は `PortLookup.RecipePorts(recipe, 向き, 1)` の `Quantity` を `Amount` で出す（決まっていなければ `?`）．
- 入力が無ければ `→ 出力`，出力が無ければ `入力 →`（前後の空白は残さない）．

決まり:
- `History.Changed` を受け，計画のインスタンスが前と違うときだけ，計算し直して `Refreshed(Plan)` を上げる（`MarkSaved` では上げない）．
- `Loc.LanguageChanged` で `Refreshed(Language)`．`UnlockedOnly` は，値が変わったときだけ `Refreshed(Filter)`．どちらも，計算はし直さなくてよい．
- 名前は `LocalizedNames.Resolve(Loc.DataLanguage, id)`．

- [ ] **Step 1: テストを書く（落ちるのを見る）**

| テスト | 手順 | 期待 |
|---|---|---|
| `Starts_EmptyPlan_NoDataset_UnlockedOnly` | 作るだけ | `Plan` は `Plan.Empty`，`HasDataset` は false，`Dataset` は `NoDataset`，`UnlockedOnly` は true，`Result.Nodes` は空 |
| `Apply_Recalculates_AndRaisesPlanOnce` | 見本のデータを入れ，炉 × 2 を足して `Apply` | `Refreshed` は `Plan` が 1 回．`Result.Totals.Machines == 2`，`Result.Nodes` に箱の ID がある |
| `Apply_SamePlan_RaisesNothing` | `Apply(state.Plan)` | 上がらない |
| `MarkSaved_DoesNotRaiseRefreshed` | 箱を足したあと `History.MarkSaved()` | 追加では上がらない |
| `UndoRedo_RaisePlan_AndResultFollows` | 箱を足して `History.Undo()`，`Redo()` | それぞれ `Plan` が 1 回．`Result.Nodes.Count` が 0 → 1 |
| `Reset_RaisesPlan` | 箱を足したあと `History.Reset(Plan.Empty)` | `Plan` が 1 回，`Result.Nodes` は空 |
| `SetDataset_Recalculates_AndRaisesDataset` | データなしで炉を足す → `SetDataset(見本)` | 前は `Result.Nodes[id].Status == MissingInDataset`，後は `Ok`．`Refreshed` は `Dataset` が 1 回 |
| `SetDataset_SameInstance_StillRaises` | 同じデータを 2 回 | 2 回目も `Dataset` が上がる |
| `SetDataset_Null_GoesBackToNoDataset` | `SetDataset(null)` | `HasDataset` は false |
| `Language_Change_RaisesLanguage_AndNamesFollow` | `loc.Language = English` | `Language` が 1 回．`ProductName("Sample_Ore")` が `見本の鉱石` → `Sample ore`，`BuildingName("SampleSmelter")` が `見本の炉` → `Sample smelter` |
| `Names_FallBackToOtherLanguage_ThenId` | English にする | `ProductName("Sample_Lump")` は `見本のかたまり`．`ProductName("Nope")` は `Nope`，`BuildingName("Nope")` は `Nope` |
| `UnlockedOnly_RaisesFilter_OnlyWhenChanged` | false → false → true | `Filter` が 2 回（同じ値では上がらない） |
| `IconPaths_ResolveInsideDatasetFolder` | 見本（フォルダから読んだもの） | `ProductIconPath("Sample_Ore")` は `icons\Sample_Ore.png` で終わり，ファイルがある．`ProductIconPath("Sample_Lump")`（絵の指定が無い），`ProductIconPath("Nope")`，`BuildingIconPath("SampleMixer")`（指定が無い），`BuildingIconPath("SampleLab")`（指定はあるが，ファイルが無い）は null |

`AmountTextTests`（Review Focus 2）:

| テスト | 入力 → 期待 |
|---|---|
| `Count_Valid`（Theory） | `2` → 2．` 12 ` → 12．`１２`（全角）→ 12．`007` → 7．`999999` → 999999 |
| `Count_Invalid`（Theory） | `0`，`-1`，`+3`，`2.0`，`2e3`，`1000000`，`１２３４５６７８９０１２３４５６７８９０`，`abc`，`1 2`，空，空白だけ，null → どれも false |
| `Amount_Valid`（Theory） | `60` → 60．`2.5` → 2.5．`２．５`（全角）→ 2.5．`.5` → 0.5．`5.` → 5．`0` → 0．`999999999` → 999999999．`1.23456` → 1.2346 |
| `Amount_Invalid`（Theory） | `-1`，`+1`，`1,5`，`1,000`，`1e3`，`1000000000`，`79228162514264337593543950336`，`abc`，`1.2.3`，空，空白だけ，null → どれも false |
| `FormatAmount_NoTrailingZeros`（Theory） | 60 → `60`．2.50 → `2.5`．0.1234 → `0.1234`．1234567.5 → `1234567.5`．0 → `0` |
| `FormatAmount_IgnoresCurrentCulture` | `CultureInfo.CurrentCulture` を `de-DE` にして 2.5 | `2.5`（終わりに元へ戻す） |

`DisplayTextTests`（見本のデータ．日本語）:

| テスト | 入力 → 期待 |
|---|---|
| `Amount_FormatsLikeCore_ExceptTiny`（Theory） | 24 → `24`．30/7 → `4.3`．0 → `0`．1/40 → `<0.1`．1/20 → `0.1`．null → `?` |
| `Summary_TakesTwoInputsAndFirstOutput` | `SampleSmeltOre` → `見本の鉱石 + 見本の燃料 → 見本の溶湯` |
| `Summary_Disposal_IsMarked` | `SampleVentFume` → `見本の煙 → 見本のもや（捨てる）` |
| `Summary_Generator_ShowsPower` | `SampleGenerate` → `見本の回転力 → 電力` |
| `Summary_English` | 言語を English にして `SampleSmeltOre` → `Sample ore + Sample fuel → Sample melt`．`SampleVentFume` → `Sample fume → Sample haze (disposal)` |
| `Detail_ListsEverythingPerMachine` | `SampleSmeltOre` → `見本の鉱石 24 + 見本の燃料 6 → 見本の溶湯 18 + 見本のかす 6 + 見本の煙 12` |
| `Items_CarryNameIconAndAmount` | `SampleSmeltOre` の入力 → （`見本の鉱石`，`icons\Sample_Ore.png` で終わる，`24`），（`見本の燃料`，`icons\Sample_Fuel.png` で終わる，`6`）．`SampleMixGel` の出力 → （`見本のゲル`，`…Sample_Gel.png`，`15`），（`見本のかたまり`，null，`?`）．`SampleGenerate` の出力 → （`電力`，null，`450 kW`）の 1 つ．入力 → （`見本の回転力`，`…Sample_Torque.png`，`500`） |
| `Detail_Fractions_UnknownAndPower`（Theory） | `SamplePartFromPlate` → `見本の板 4.3 → 見本の部品 2.6`．`SampleMixGel` → `見本の水 25 + 見本の鉱石 5 → 見本のゲル 15 + 見本のかたまり ?`．`SampleGenerate` → `見本の回転力 500 → 電力 450 kW`．`SampleSpin` → `見本の蒸気 24 → 見本の回転力 500` |

- [ ] **Step 2: 実装して，通るのを見る**

- [ ] **Step 3: 壊して確かめる（最初から通ったものがあれば，2 か所まで）**

候補: `History.Changed` のたびに `Refreshed` を上げる形にすると `MarkSaved_DoesNotRaiseRefreshed` が落ちる．NFKC を外すと `Count_Valid` の全角が落ちる．

- [ ] **Step 4: コミット**

Commit: `feat(app): 計画・データ・言語をまとめて持つ入れ物と，数字の読み方・出し方を足す`

---

### Task 4: 置き場所・設定・ログ（重）

**Files:**
- Create: `src/YuukaDev.FactoryPlanner.App/Services/AppPaths.cs`，`AppLog.cs`，`AppSettings.cs`，`SettingsStore.cs`
- Test: `tests/YuukaDev.FactoryPlanner.App.Tests/Services/AppLogTests.cs`，`AppSettingsTests.cs`，`SettingsStoreTests.cs`

**Interfaces:**
- Consumes: `DatasetCatalog.DefaultRoot`，`DatasetFields.DatasetsFolder`（Core）．
- Produces:

```csharp
namespace YuukaDev.FactoryPlanner.App.Services;

/// アプリが使うフォルダとファイルの場所．テストは，根を一時フォルダにして作る．
internal sealed class AppPaths
{
    public AppPaths(string root);              // 絶対パスに直して持つ
    /// 本物の場所（%LOCALAPPDATA%\FactoryPlanner）．DatasetsRoot は DatasetCatalog.DefaultRoot と同じになる．テストからは使わない．
    public static AppPaths Default { get; }
    public string Root { get; }
    public string DatasetsRoot { get; }        // <Root>\datasets
    public string SampleRoot { get; }          // <Root>\sample
    public string SettingsFile { get; }        // <Root>\settings.json
    public string LogsFolder { get; }          // <Root>\logs
}

/// ログ．どのメソッドも例外を出さない（書けなければ，あきらめる）．どのスレッドから呼んでもよい．
internal sealed class AppLog
{
    public const int MaxFiles = 10;
    public AppLog(AppPaths paths, Func<DateTime>? now = null);   // now は，テストで日付を決めるため（既定は DateTime.Now）
    public string CurrentFile { get; }         // <LogsFolder>\app-yyyyMMdd.log
    public void Info(string message);
    public void Error(string message, Exception? exception = null);
}

internal sealed record WindowPlacement(double Left, double Top, double Width, double Height, bool IsMaximized)
{
    public const double MinSize = 200;
    /// 画面（全部のモニターを合わせた四角）に収まるように直す．見えている部分が 100 × 100 に満たなければ null（既定の位置で開く）．
    /// 画面より大きければ，画面の大きさまで縮める．
    public WindowPlacement? FitTo(Rect screen);
}

internal sealed record AppSettings(string? Language, string? LastDatasetFolder, ImmutableList<string> RecentFiles, WindowPlacement? Window)
{
    public const int MaxRecentFiles = 10;
    public static AppSettings Default { get; }               // null，null，空，null
    /// 先頭に足す．同じファイル（フルパスに直し，大文字・小文字を区別せずに比べる）が前にあれば消す．10 件を超えた分は落とす．
    public AppSettings WithRecentFile(string path);
    public AppSettings WithoutRecentFile(string path);
}

internal sealed class SettingsStore(AppPaths paths, AppLog log)
{
    /// 無い・読めない・壊れている → Default．変な値の項目は，その項目だけ既定にする．例外を出さない．
    public AppSettings Load();
    /// 一時ファイル（settings.json.tmp）に書いてから置き換える．失敗しても例外を出さず，ログに書く．
    public void Save(AppSettings settings);
}
```

`settings.json` の形（BOM なしの UTF-8，字下げつき）:

```json
{
  "language": "ja",
  "lastDatasetFolder": "C:\\Users\\someone\\AppData\\Local\\FactoryPlanner\\datasets\\Sample",
  "recentFiles": ["C:\\plans\\a.fplan"],
  "window": { "left": 100, "top": 80, "width": 1400, "height": 860, "maximized": false }
}
```

読むときの決まり（`JsonDocument` で，項目ごとに確かめる）:
- `language`: `"ja"` か `"en"`．ほかは null．
- `lastDatasetFolder`: 空でない文字列．ほかは null．
- `recentFiles`: 配列の中の，空でない文字列だけを，順に．重なり（大文字・小文字を区別しない）は最初のものを残し，10 件まで．配列でなければ空．
- `window`: `left`・`top`・`width`・`height` が有限の数で，`width` と `height` が 200 以上のときだけ．`maximized` は真偽値（無ければ false）．ほかは null．
- ファイルが無いときは，ログを書かない．読めない・JSON でない・根がオブジェクトでないときは，ログに 1 行書く．

ログの決まり:
- 1 行は `yyyy-MM-dd HH:mm:ss.fff [INFO] 文` か `[ERROR] 文`．例外があれば，次の行から `exception.ToString()`．BOM なしの UTF-8，改行は `\r\n`，追記．
- フォルダは，最初に書くときに作る．そのとき，`app-*.log` が今日のものを含めて 10 個を超えていたら，名前の古い順に消す（消せなくても続ける）．

- [ ] **Step 1: テストを書く（落ちるのを見る）**

`AppLogTests`（どれも `TempFolder` の下で）:

| テスト | 手順 | 期待 |
|---|---|---|
| `Info_WritesLineWithTimeAndLevel` | `now` を 2026-01-02 03:04:05.678 にして `Info("始めました")` | `app-20260102.log` に `2026-01-02 03:04:05.678 [INFO] 始めました\r\n`．BOM なし |
| `Error_WritesExceptionText` | `Error("失敗", new InvalidOperationException("理由"))` | `[ERROR] 失敗` の行と，`System.InvalidOperationException: 理由` を含む行 |
| `Write_Appends` | 2 回書く | 2 行 |
| `Write_FolderIsAFile_DoesNotThrow` | `LogsFolder` の場所にファイルを置いてから書く | 例外なし |
| `FirstWrite_KeepsNewestTenFiles` | `app-20250101.log`〜`app-20250112.log` の 12 個を置き，`now` を 2026-01-02 にして 1 回書く | 残るのは，今日のものと `app-20250104.log`〜`app-20250112.log`（合わせて 10 個） |

`AppSettingsTests`:

| テスト | 手順 | 期待 |
|---|---|---|
| `WithRecentFile_PutsNewestFirst` | `a`，`b` の順に足す | `[b, a]`（フルパス） |
| `WithRecentFile_SameFileDifferentCase_MovesToFront` | `C:\x\a.fplan`，`b`，`c:\X\A.FPLAN` | 2 件．先頭は 3 つ目の書き方 |
| `WithRecentFile_KeepsTen` | 12 個足す | 10 件．最後に足した 10 個 |
| `WithoutRecentFile_Removes_CaseInsensitive` | 足して，大文字で消す | 空 |
| `FitTo_InsideScreen_IsUnchanged` | 画面 `(0,0,1920,1080)`，窓 `(100,80,1400,860)` | 同じ値 |
| `FitTo_OffScreen_IsNull`（Theory） | 窓 `(5000,80,1400,860)`／`(-1350,80,1400,860)`（見えるのは幅 50）／`(100,1030,1400,860)`（見えるのは高さ 50） | null |
| `FitTo_PartlyVisible_IsKept` | 窓 `(-1200,80,1400,860)`（見えるのは幅 200） | 同じ値 |
| `FitTo_LargerThanScreen_Shrinks` | 画面 `(0,0,1280,720)`，窓 `(0,0,3000,2000)` | 幅 1280，高さ 720 |
| `FitTo_SecondMonitorOnTheLeft_IsKept` | 画面 `(-1920,0,3840,1080)`，窓 `(-1800,100,1400,860)` | 同じ値 |

`SettingsStoreTests`:

| テスト | 手順 | 期待 |
|---|---|---|
| `Load_MissingFile_ReturnsDefault_NoLog` | 何も置かない | `AppSettings.Default` と同じ中身．ログのファイルが無い |
| `Load_BrokenJson_ReturnsDefault_AndLogs`（Theory） | 中身が `{ not json`／`[]`／空／`null` | 既定．ログに `[ERROR]` が 1 行 |
| `Load_WrongTypes_FallBackPerField` | `{"language":5,"lastDatasetFolder":"C:\\d","recentFiles":"x","window":{"left":"a"}}` | `Language` null，`LastDatasetFolder` は `C:\d`，`RecentFiles` 空，`Window` null |
| `Load_UnknownLanguage_IsNull` | `"language":"fr"` | null |
| `Load_RecentFiles_DropsJunk_Dedups_KeepsTen` | 配列に `"a"`,`5`,`""`,`"A"`,`"b"`…（文字列 13 種類） | 数字と空を除き，`a` は 1 つ，10 件 |
| `Load_Window_InvalidIsNull`（Theory） | `width` が 0／`height` が -5／`width` が `1e999`／`height` が無い／`left` が文字列 | `Window` null．ほかの項目は読める |
| `SaveThenLoad_RoundTrips` | 全部の項目に値を入れて保存 → 読む | 同じ中身（`RecentFiles` は順番も） |
| `Save_CreatesRootFolder_NoBom_NoTempLeft` | 根のフォルダが無い状態で保存 | `settings.json` ができる．先頭が `{`．`settings.json.tmp` が無い |
| `Save_Failure_DoesNotThrow_AndLogs` | `settings.json` の場所にフォルダを作ってから保存 | 例外なし．ログに `[ERROR]` |
| `Load_FileLocked_ReturnsDefault` | `settings.json` を `FileShare.None` で開いたまま読む | 既定．例外なし |

- [ ] **Step 2: 実装して，通るのを見る**

- [ ] **Step 3: 壊して確かめる（最初から通ったものがあれば，2 か所まで）**

候補: 項目ごとの確かめを外すと `Load_WrongTypes_FallBackPerField` が落ちる．`FitTo` の「見えている部分」の確かめを外すと `FitTo_OffScreen_IsNull` が落ちる．

- [ ] **Step 4: コミット**

Commit: `feat(app): 置き場所・設定・ログを足す`

---

### Task 5: データセットの一覧・見本の取り出し・絵（重）

**Files:**
- Create: `src/YuukaDev.FactoryPlanner.App/Services/DatasetLibrary.cs`，`DatasetLabels.cs`，`IconCache.cs`
- Test: `tests/YuukaDev.FactoryPlanner.App.Tests/Services/DatasetLibraryTests.cs`，`DatasetLabelsTests.cs`，`IconCacheTests.cs`

**Interfaces:**
- Consumes: `AppPaths`，`AppLog`（Task 4），`Loc`（Task 2），`DatasetCatalog.List`，`DatasetReader.Read`，`DatasetEntry`，`DatasetFields.FileName`（Core）．EXE に入れた見本（Task 1．リソース名は `sample/dataset.json`，`sample/icons\<名前>.png`）．
- Produces:

```csharp
namespace YuukaDev.FactoryPlanner.App.Services;

/// 上の一覧の 1 件．
internal sealed record DatasetChoice(string FolderPath, string GameName, int ThirdPartyModCount,
    DateTimeOffset? ExportedAtUtc, DatasetEntryStatus Status, bool IsSample)
{
    public bool IsUsable => Status == DatasetEntryStatus.Ok;
}

/// データセットの置き場所を見る．どのメソッドも例外を出さない（失敗はログに書く）．
internal sealed class DatasetLibrary
{
    public const string SampleFolderName = "sample-factory";
    public DatasetLibrary(AppPaths paths, AppLog log);
    /// DatasetsRoot の下（名前の順）．取り出してあれば，最後に見本（IsSample）．
    public ImmutableArray<DatasetChoice> List();
    /// 読めなければ null．
    public Dataset? Load(string folderPath);
    /// 見本を <SampleRoot>\sample-factory\ に取り出して（あれば上書き），その 1 件を返す．失敗は null．
    public DatasetChoice? ExtractSample();
    /// 置いてあるものが変わったかを，中身を読まずに見るための文字列．同じなら，変わっていない．
    public string Signature();
}

internal static class DatasetLabels
{
    /// 上の一覧に出す文字．zone は，テストで時差を決めるため（既定は TimeZoneInfo.Local）．
    public static string For(DatasetChoice choice, Loc loc, TimeZoneInfo? zone = null);
}

/// 絵のファイルを読んで，凍らせた画像にして覚える．UI のスレッドから使う．
internal sealed class IconCache
{
    /// 画面（XAML のコンバーター）が使う 1 つ．
    public static IconCache Shared { get; }
    /// 読めなければ null（読めなかったことも覚える）．ファイルを開いたままにしない．
    public ImageSource? Get(string? path);
    public void Clear();
    public int Count { get; }
}
```

決まり:
- `List`: `DatasetCatalog.List(DatasetsRoot)` と，`DatasetCatalog.List(SampleRoot)`（こちらに `IsSample` を付ける）．列挙の失敗（`IOException`，`UnauthorizedAccessException`）はログに書いて，その分を空にする．読めなかったもの（`Status` が `Ok` でない）は，`DatasetEntry.Error`（説明と `InnerException`）をログに書く．同じフォルダの同じ説明は，アプリを起動している間に 1 回だけ書く．
- `ExtractSample`: アセンブリのリソースのうち，名前が `sample/` で始まるものを書く．名前の残りが，フォルダの中での場所（区切りは `/` と `\` の両方がありうる）．`dataset.json` は最後に書く（途中で止まっても，読める見本に見えないように）．
- `Signature`: `DatasetsRoot` と `SampleRoot` の直下で，`dataset.json` のあるフォルダごとに，「フォルダ名」と「そのフォルダの直下のファイルの，更新時刻（UTC）のいちばん新しいもの」を並べる（フォルダ名の順）．MOD は，`dataset.json` のあとに，アイコンを書き終えた印と報告のファイルを同じフォルダに書くので，アイコンが済んだことも，これで分かる．失敗したら空文字．ログは書かない（窓が前に出るたびに呼ばれるため）．
- `DatasetLabels.For`: 読めたものは `dataset.label`（ゲーム名，サードパーティの MOD の数，書き出した時刻を `M/d HH:mm` で．時刻は zone に直す．書式は `CultureInfo.InvariantCulture`）．時刻が無ければ `dataset.label.noTime`．読めなかったものは `dataset.tooOld`／`dataset.tooNew`／`dataset.broken`（`{0}` は `GameName`．読めなかったものの `GameName` はフォルダ名）．ゲーム名が空なら，フォルダ名を使う．見本は，できた文字を `dataset.sample` で包む．
- `IconCache.Get`: `FileShare.ReadWrite | FileShare.Delete` で開いて全部を読み，閉じてから，`BitmapImage`（`CacheOption = OnLoad`，`StreamSource`）にして `Freeze` する．どの例外でも null．覚える鍵はパス（大文字・小文字を区別しない）．null・空のパスは，覚えずに null．

- [ ] **Step 1: テストを書く（落ちるのを見る）**

`DatasetLibraryTests`（根は `TempFolder`．データセットは `SampleData.CopyTo(paths.DatasetsRoot, 名前)` で置く）:

| テスト | 手順 | 期待 |
|---|---|---|
| `List_NoRoot_IsEmpty` | 何も置かない | 空．例外なし |
| `List_NameOrder_ThenSample` | `b-factory`，`A-factory` を置き，`ExtractSample()` | 3 件．順に `A-factory`，`b-factory`，見本．`IsSample` は最後だけ．どれも `IsUsable`，`GameName` は `見本の工場`，`ThirdPartyModCount` は 1 |
| `List_MarksUnusable_AndLogsEachOnce` | `dataset.json` が `{"formatVersion":0}`／`{"formatVersion":2}`／`not json` のフォルダを 1 つずつ置き，`List()` を 2 回 | `Status` は順に `TooOld`，`TooNew`，`Broken`．`GameName` はフォルダ名．ログの中に，各フォルダの場所が 1 回ずつ |
| `List_RootIsAFile_IsEmpty` | `DatasetsRoot` の場所にファイルを置く | 空．例外なし |
| `Load_ReadsDataset` | 置いたものを `Load` | `GameName` が `見本の工場`，`FolderPath` がそのフォルダ |
| `Load_Broken_IsNull_AndLogs` | `not json` のフォルダ | null．ログに `[ERROR]` |
| `ExtractSample_WritesDatasetAndIcons` | `ExtractSample()` | `<SampleRoot>\sample-factory\dataset.json` と，`icons` の下に PNG が 19 個．返り値は `IsSample`・`IsUsable`．`Load` したものの `ResolveIconPath("Sample_Ore.png")` が null でない |
| `ExtractSample_OverwritesBrokenCopy` | 取り出したあと `dataset.json` を `x` に書き換え，もう一度 | 読める |
| `ExtractSample_Failure_IsNull_AndLogs` | `SampleRoot` の場所にファイルを置く | null．ログに `[ERROR]` |
| `Signature_SameWhenNothingChanged` | 2 回呼ぶ | 同じ |
| `Signature_ChangesWhenFileInFolderChanges`（Theory．どちらも，置いたばかりのフォルダから始める） | フォルダの直下に `export-report.txt` を足す／`dataset.json` の更新時刻を，いまより 1 分先にする | 前と違う |
| `Signature_ChangesWhenFolderAddedOrRemoved` | フォルダを足す，消す | それぞれ，前と違う |
| `Signature_NoRoot_IsEmpty` | 何も置かない | `""` |

`DatasetLabelsTests`（時差は `TimeZoneInfo.CreateCustomTimeZone("t", TimeSpan.FromHours(9), "t", "t")`．時刻は 2026-01-01T00:00:00Z）:

| テスト | 入力 | 期待（日本語／英語） |
|---|---|---|
| `Ok_ShowsNameModsAndLocalTime` | `見本の工場`，MOD 1 | `見本の工場（MOD 1・1/1 09:00 書き出し）`／`見本の工場 (mods: 1, exported 1/1 09:00)` |
| `Ok_NoTime` | 時刻 null | `見本の工場（MOD 1）`／`見本の工場 (mods: 1)` |
| `TooOld` | フォルダ名 `old-one` | `old-one（形式が古い．ゲームで読み込み直す）` |
| `TooNew` | `new-one` | `new-one（形式が新しい．アプリが古い）` |
| `Broken` | `bad-one` | `bad-one（読めない）` |
| `Sample_IsMarked` | 見本 | `見本の工場（MOD 1・1/1 09:00 書き出し）［見本］` |
| `EmptyGameName_UsesFolderName` | `GameName` が `""`，フォルダが `…\My Save` | `My Save（MOD 0・1/1 09:00 書き出し）` |

`IconCacheTests`（`Sta.Run` の中．絵は `SampleData.Folder` の `icons` から一時フォルダへ写して使う）:

| テスト | 手順 | 期待 |
|---|---|---|
| `Get_ReturnsFrozenImage_AndRemembers` | 同じパスで 2 回 | 同じインスタンス．`IsFrozen`．`Count` は 1 |
| `Get_DoesNotHoldFile` | `Get` のあと，そのファイルを消す・別のファイルで置き換える | どちらも例外なし |
| `Get_WhileWriterHasItOpen_StillReads` | 別の `FileStream`（`FileAccess.ReadWrite`，`FileShare.ReadWrite`）で開いたまま `Get` | null でない |
| `Get_MissingOrNotAnImage_IsNull`（Theory） | 無いパス／中身が文字のファイル／長さ 0 のファイル | null．例外なし |
| `Get_NullOrEmpty_IsNull_NotRemembered` | null，`""` | null．`Count` は 0 |
| `Clear_ForgetsImages` | `Get` → ファイルを別の絵に置き換え → `Clear` → `Get` | 前と違うインスタンス．`Count` は 1 |
| `Get_PathCaseDoesNotMatter` | 大文字・小文字を変えたパスで 2 回 | 同じインスタンス |

- [ ] **Step 2: 実装して，通るのを見る**

- [ ] **Step 3: 壊して確かめる（最初から通ったものがあれば，2 か所まで）**

候補: `FileShare` を `Read` だけにすると `Get_WhileWriterHasItOpen_StillReads` が落ちる．ストリームを閉じないままにすると `Get_DoesNotHoldFile`（置き換え）が落ちる．

- [ ] **Step 4: コミット**

Commit: `feat(app): データセットの一覧と，見本の取り出しと，絵の読み込みを足す`

---
### Task 6: 編集面の裏側 — 表示を作る（重）

**Files:**
- Create: `src/YuukaDev.FactoryPlanner.App/Editor/EditorViewModel.cs`，`NodeViewModel.cs`，`PortViewModel.cs`，`LinkViewModel.cs`，`NodePlacement.cs`
- Test: `tests/YuukaDev.FactoryPlanner.App.Tests/Editor/EditorProjectionTests.cs`，`NodePlacementTests.cs`

**Interfaces:**
- Consumes: `PlannerState`，`DisplayText`（Task 3），`Loc`（Task 2），Core の `PortLookup.Describe`，`CalcResult`，`PlanView`．
- Produces（Task 7・8 が足し，Task 13 の XAML が結び付ける）:

```csharp
namespace YuukaDev.FactoryPlanner.App.Editor;

internal enum NodeKind { Machine, Manual, Missing }
internal enum BadgeKind { None, Shortage, External, Headroom, Surplus }

/// 箱の口（丸）の 1 つ．値が変わるプロパティは PropertyChanged を上げる（箱・線も同じ）．
internal sealed class PortViewModel : ObservableObject
{
    public NodeViewModel Node { get; }
    public PortDirection Direction { get; }
    public bool IsInput { get; }
    public string ProductId { get; }
    public PortRef Ref { get; }                 // (Node.Id, ProductId)
    public PortResult? Result { get; }          // 計算の結果．幻の丸は null
    public string Name { get; }                 // state.ProductName
    public string? IconPath { get; }            // state.ProductIconPath
    public string QuantityText { get; }
    public BadgeKind Badge { get; }
    public string BadgeText { get; }            // 札が無ければ ""
    public string Hint { get; }                 // 無ければ ""
    public bool HasHint { get; }
    public bool IsPhantom { get; }              // 線の端だが，箱にその口が無い（幻の丸）
    public bool IsDisposal { get; }             // 捨てる入口
    public bool CanConnect { get; }             // 幻でなく，量が決まっている
    public bool IsConnected { get; }            // 描いている線が 1 本以上ある
    public Point Anchor { get; set; }           // Nodify が書く（線の端の位置）
}

internal sealed class NodeViewModel : ObservableObject
{
    public string Id { get; }
    public NodeKind Kind { get; }
    public bool IsManual { get; }
    public bool IsMissing { get; }
    public string Title { get; }
    public string Subtitle { get; }
    public string Detail { get; }               // ツールチップ用．無ければ ""
    public string? IconPath { get; }
    public bool HasCount { get; }
    public bool IsCountEditable { get; }
    public string CountText { get; set; }       // 欄に結び付ける．打っている間は計画を変えない（確定は Task 7）
    public ObservableCollection<PortViewModel> Inputs { get; }
    public ObservableCollection<PortViewModel> Outputs { get; }
    public Point Location { get; set; }         // Nodify と両方向．入れても計画は変えない（確定は Task 7）
    public Size EstimatedSize { get; }          // NodePlacement.EstimateSize(入口の数, 出口の数, ヒントのある口の数)
}

internal sealed class LinkViewModel : ObservableObject
{
    public PlanLink Link { get; }
    public PortViewModel Source { get; }        // 出口
    public PortViewModel Target { get; }        // 入口
    public string Label { get; }                // 流れる量．決まらなければ ""
    public bool IsDisposal { get; }             // 行き先が捨てる入口（破線）
    public bool IsInactive { get; }             // 流れが決まらない（灰色）
}

internal sealed class EditorViewModel : ObservableObject
{
    public const double MinZoom = 0.25;
    public const double MaxZoom = 2;
    /// 作った時点の計画を，すぐに表示へ写す（Refreshed を待たない）．
    public EditorViewModel(PlannerState state);
    public ObservableCollection<NodeViewModel> Nodes { get; }             // 計画の箱の順
    public ObservableCollection<LinkViewModel> Links { get; }
    public ObservableCollection<object> SelectedNodes { get; }            // 中身は NodeViewModel（Nodify の SelectedItems）
    public ObservableCollection<LinkViewModel> SelectedLinks { get; }
    public Point ViewportLocation { get; set; }
    public double ViewportZoom { get; set; }                              // MinZoom〜MaxZoom に収める
    public Size ViewportSize { get; set; }
    public PlanView GetView();                                            // (ViewportLocation.X, .Y, ViewportZoom)
    /// 有限でない値があれば PlanView.Default．倍率は収める．
    public void SetView(PlanView view);
}

/// 箱を置く場所を決める（状態を持たない）．座標は編集面の中のもの．
internal static class NodePlacement
{
    public const double Grid = 20, NodeWidth = 226, HeaderHeight = 46, RowHeight = 26, PortsPadding = 12, HintHeight = 20;
    public const double GapX = 60, GapY = 20, Shift = 40;
    /// いちばん近い刻みへ（ちょうど中間は，0 から遠いほうへ）．有限でなければ 0．
    public static double Snap(double value);
    public static Point Snap(Point point);
    /// 幅 NodeWidth，高さ HeaderHeight + PortsPadding + RowHeight × (inputs + outputs) + HintHeight × hints．
    public static Size EstimateSize(int inputs, int outputs, int hints);
    /// 見えている範囲のまん中に置く．ほかの箱と重なる間，右下へ Shift ずつずらす．
    public static Point Centered(Point viewportLocation, Size viewportSize, Size size, IReadOnlyCollection<Rect> occupied);
    /// anchor の左（間は GapX），上端をそろえる．重なる間，重なった箱の下（間は GapY）へ下げる．
    public static Point LeftOf(Rect anchor, Size size, IReadOnlyCollection<Rect> occupied);
    public static Point RightOf(Rect anchor, Size size, IReadOnlyCollection<Rect> occupied);
}
```

箱の決まり（`Kind` は，計算の結果 `state.Result.Nodes[id].Status` が `Ok` でなければ `Missing`）:

| 計画の箱 | Kind | Title | Subtitle | Detail | IconPath | HasCount / IsCountEditable |
|---|---|---|---|---|---|---|
| 機械．建物もレシピもデータにある | Machine | `state.BuildingName` | `DisplayText.RecipeSummary` | `DisplayText.RecipeDetail` | `state.BuildingIconPath` | 真 / 真 |
| 機械．建物かレシピがデータに無い | Missing | `state.BuildingName`（建物も無ければ ID になる） | `node.missing` | `""` | `state.BuildingIconPath` | 真 / 偽 |
| 手入力 | Manual | 題（空・空白だけなら `node.manual.defaultTitle`） | `node.manual.subtitle` | `""` | null | 偽 / 偽 |
| 知らない種類（`UnknownNode`） | Missing | `UnknownNode.Kind` の文字 | `node.missing` | `""` | null | 偽 / 偽 |

口の決まり:
- 本物の口は，`state.Result.Nodes[id]` の `Inputs`・`Outputs` の順．`IsDisposal` は `PortLookup.Describe(箱, state.Dataset)` の同じ口のもの．
- 幻の丸: `plan.Links` の端がこの箱を指しているのに，その向き・製品の口が無いとき，本物の口のあとに足す（`plan.Links` に出てくる順）．`QuantityText` は `""`，札なし，`CanConnect` は偽．
- `QuantityText`: `DisplayText.Amount(Quantity)`．捨てる入口は `Amount(Delivered) + " / " + Amount(Quantity)`．
- 札は `PortResult.State` で決める（丸めた数字では決めない）: `Shortage` → `badge.shortage` に `Amount(Gap)`．`External` → `badge.external`．`Headroom` → `badge.headroom` に `Amount(Gap)`．`Surplus` → `badge.surplus` に `Amount(Gap)`．`Balanced` と `UnknownQuantity` は札なし．
- `Hint`: `PortResult.Hint` があれば `hint.moreMachines` に（`state.BuildingName(BuildingId)`，`Count`）．
- `CanConnect`: 幻でなく，`State` が `UnknownQuantity` でない．

線の決まり:
- `plan.Links` のうち，両端の箱がある線だけを描く（同じ線は 1 本）．端の箱が無い線は描かないが，計画からは消さない．
- `Label`: `state.Result.Links[線].Flow` を `DisplayText.Amount` で．null なら `""` で，`IsInactive` が真．
- `IsDisposal`: 行き先の丸の `IsDisposal`（`LinkResult.IsToDisposal` は使わない．計算に入らない線では偽になるため）．

作り直しの決まり（`state.Refreshed` を受けたとき）:
- 理由に `Dataset` があれば，全部を作り直す．
- ほかは，箱を ID で引き継ぐ: 同じ ID で，箱の種類が同じで，機械なら建物とレシピも同じなら，同じインスタンスの値を入れ替える．違えば，新しいインスタンスに替える（元に戻したあと，同じ ID が別の箱に使われることがある）．口は（向き，製品）で，線は `PlanLink` と両端のインスタンスで引き継ぐ．
- 無くなった箱と線は，`SelectedNodes`・`SelectedLinks` からも外す．
- `Location` は計画の `X`・`Y`．

置く場所の決まり（`NodePlacement`）:
- 見えている範囲は，左上が `viewportLocation`，大きさが `viewportSize`（どちらも編集面の座標）．大きさが 0 か有限でなければ 1000 × 600 として扱う．
- `Centered`: まん中 − 箱の大きさの半分を `Snap`．`occupied` のどれかと重なる間，`(+Shift, +Shift)` ずつずらす．
- `LeftOf`: `x = Snap(anchor.Left − GapX − size.Width)`，`y = Snap(anchor.Top)`．重なる間，`y = Snap(重なった箱の下端 + GapY)`．`RightOf` は `x = Snap(anchor.Right + GapX)`．
- 「重なる」は，面積のある重なり（辺が接するだけなら重ならない）．ずらすのは 200 回まで（超えたら，そのときの場所を返す）．

- [ ] **Step 1: テストを書く（落ちるのを見る）**

`NodePlacementTests`:

| テスト | 入力 → 期待 |
|---|---|
| `Snap_RoundsToNearestGrid`（Theory） | 0 → 0．9 → 0．10 → 20．11 → 20．−9 → 0．−10 → −20．114 → 120．286 → 280．NaN → 0．+∞ → 0 |
| `EstimateSize_CountsRowsAndHints`（Theory） | (2, 3, 0) → 226 × 188．(1, 1, 1) → 226 × 130．(0, 0, 0) → 226 × 58 |
| `Centered_EmptyCanvas` | 範囲 (0, 0) 1000 × 600，箱 226 × 188，ほかの箱なし → (380, 200) |
| `Centered_ShiftsWhileOverlapping` | 同じ条件で，(380, 200) に 226 × 188 の箱がある → (580, 400) |
| `Centered_ZeroViewport_UsesFallback`（Theory） | 大きさ (0, 0)／(NaN, NaN) → (380, 200) |
| `Centered_FollowsViewportLocation` | 範囲 (1000, −400) 1000 × 600 → (1380, −200) |
| `LeftOf_PlacesWithGap` | anchor (400, 200, 226, 188)，箱 226 × 188 → (120, 200) |
| `LeftOf_MovesBelowOccupied` | 同じ条件で，(120, 200) に 226 × 188 の箱がある → (120, 400) |
| `RightOf_PlacesWithGap` | anchor (0, 0, 226, 188) → (280, 0) |
| `RightOf_MovesBelowOccupied` | 同じ条件で，(280, 0) に 226 × 58 の箱がある → (280, 80) |
| `TouchingEdges_AreNotOverlap` | `RightOf` で，(280, 188) に箱がある（上端が，置く箱の下端に接する） → (280, 0) のまま |

`EditorProjectionTests`（見本のデータ，日本語．計画は `Plans` で作って `state.Apply` する）:

| テスト | 手順 | 期待 |
|---|---|---|
| `Constructor_ShowsExistingPlan` | 先に炉を足してから，`EditorViewModel` を作る | `Nodes.Count` は 1 |
| `Machine_ShowsNameSummaryIconCountAndPorts` | 炉 × 2 を (100, 40) に | `Kind` Machine．`Title` `見本の炉`．`Subtitle` `見本の鉱石 + 見本の燃料 → 見本の溶湯`．`Detail` `見本の鉱石 24 + 見本の燃料 6 → 見本の溶湯 18 + 見本のかす 6 + 見本の煙 12`．`IconPath` は `icons\SampleSmelter.png` で終わる．`HasCount`・`IsCountEditable` は真．`CountText` `2`．`Location` (100, 40)．入口は `Sample_Ore`・`Sample_Fuel`，出口は `Sample_Melt`・`Sample_Dross`・`Sample_Fume` の順．鉱石の口の `Name` `見本の鉱石`，`IconPath` は `icons\Sample_Ore.png` で終わる．`EstimatedSize` 226 × 188 |
| `ScenarioA_QuantitiesBadgesAndLinkLabel` | 炉 × 2 → 鋳型 × 2（溶湯の線） | 炉: 鉱石 `48`・`外から`，燃料 `12`・`外から`，溶湯 `36`・`余り +12`，かす `12`・`余り +12`，煙 `24`・`余り +24`．鋳型: 溶湯 `24`・札なし（`Badge` None，`BadgeText` `""`），板 `24`・`余り +24`．線は 1 本: `Label` `24`，`IsDisposal`・`IsInactive` は偽，`Source` は炉の溶湯の出口・`Target` は鋳型の溶湯の入口と同じインスタンス |
| `Shortage_ShowsBadgeAndHint` | 炉 × 1 → 鋳型 × 2 | 鋳型の溶湯: `24`，`Badge` Shortage，`不足 −6`（`−` は U+2212），`Hint` `見本の炉をあと 1 台で足りる`，`HasHint` 真．炉の溶湯は札なし．鋳型の `EstimatedSize` 226 × 130 |
| `DisposalInlet_ShowsDeliveredOverCapacity` | 炉 × 2 の煙 → 排気口 × 1 | 排気口の煙: `24 / 45`，`余力 21`（Headroom），`IsDisposal` 真．もや `15`・`余り +15`．線: `Label` `24`，`IsDisposal` 真 |
| `DisposalInlet_Alone` | 排気口 × 1 だけ | 煙 `0 / 45`・`余力 45` |
| `DisposalInlet_Full` | 炉 × 4 の煙 → 排気口 × 1 | 排気口の煙 `45 / 45`・札なし．炉の煙 `48`・`余り +3` |
| `Manual_ShowsTitleSubtitleAndPorts` | 手入力「買う」（出口 鉱石 60）→ 炉 × 2（鉱石の線） | 手入力の箱: `Kind` Manual，`Title` `買う`，`Subtitle` `製品と量を手で入れる箱`，`HasCount` 偽，`IconPath` null．出口 鉱石 `60`・`余り +12`．炉の鉱石 `48`・札なし |
| `Manual_EmptyTitle_UsesDefault_AndMergesSameProduct` | 題が空白だけ，入口 鉱石 10 と 鉱石 5 | `Title` `手入力`．入口は 1 つで `15` |
| `UnknownQuantity_ShowsQuestionMark_CannotConnect` | かくはん機 × 2 | かたまり `?`・札なし・`CanConnect` 偽．ゲル `30`・`余り +30`・`CanConnect` 真 |
| `Fractions_AreShownWithOneDecimal` | 作業台 × 1 | 板 `4.3`・`外から`，部品 `2.6`・`余り +2.6` |
| `MissingMachine_IsKept_WithPhantomPortAndInactiveLink` | 機械 `Nope` / `NopeRecipe` × 3 → 鋳型（製品 `Sample_Melt` の線） | 1 つ目の箱: `Kind` Missing，`Title` `Nope`，`Subtitle` `このデータに無い`，`HasCount` 真，`IsCountEditable` 偽，`CountText` `3`，`IconPath` null．入口は無し．出口は幻の丸 1 つ（`ProductId` `Sample_Melt`，`Name` `見本の溶湯`，`IsPhantom` 真，`CanConnect` 偽，`QuantityText` `""`，`Badge` None，`Result` null）．線は 1 本で `IsInactive` 真・`Label` `""`．鋳型の溶湯は `外から` |
| `MissingRecipe_UsesBuildingNameAndIcon` | `SampleSmelter` / `Nope` | `Kind` Missing．`Title` `見本の炉`．`IconPath` は `SampleSmelter.png` で終わる |
| `UnknownKindNode_IsShownAsMissing` | `PlanFile.Deserialize("{\"formatVersion\":1,\"nodes\":[{\"id\":\"n1\",\"kind\":\"group\",\"x\":40,\"y\":60}],\"links\":[]}")` の計画を `History.Reset` | `Kind` Missing，`Title` `group`，`HasCount` 偽，`Location` (40, 60) |
| `LinkToPortThatNodeLacks_GetsPhantomPorts` | 炉と鋳型．`state.Plan with { Links = … }` で，炉の `Sample_Gel` → 鋳型の `Sample_Gel` の線を直に足す | 炉の出口は 4 つで，最後が幻の `Sample_Gel`．鋳型の入口は 2 つで，最後が幻．線は `IsInactive` 真 |
| `DanglingLink_IsNotDrawn_ButStaysInPlan` | 炉だけ．同じやり方で，炉の溶湯 → 無い箱 `n9` の線を足す | `editor.Links` は空．`state.Plan.Links.Count` は 1．炉の溶湯の `IsConnected` は偽 |
| `Refresh_KeepsInstances_AndUpdatesValues` | 炉 × 2 → `PlanEdits.SetCount` で 3 | 箱と口のインスタンスは前と同じ．`CountText` `3`，鉱石 `72` |
| `Refresh_ReplacesInstance_WhenIdIsReusedByAnotherRecipe` | 炉を足す（`n1`）→ `History.Undo()` → 鋳型を足す（`n1`） | 箱は 1 つで，前とは別のインスタンス．`Title` `見本の鋳型` |
| `Refresh_DropsVanishedItemsFromSelection` | 炉 → 鋳型をつなぎ，`SelectedNodes` に鋳型の箱，`SelectedLinks` に線を入れる → `PlanEdits.RemoveNodes` で鋳型を消す | 2 つの選択とも空 |
| `IsConnected_FollowsLinks` | つなぐ前 → つなぐ → `PlanEdits.RemoveLinks` | 両端の `IsConnected` が 偽 → 真 → 偽 |
| `Language_UpdatesTextsInPlace` | シナリオ A で `loc.Language = English` | 箱・口・線のインスタンスは同じ．炉の `Title` `Sample smelter`，`Subtitle` `Sample ore + Sample fuel → Sample melt`．鉱石の `Name` `Sample ore`・`BadgeText` `external`．溶湯の `BadgeText` `surplus +12` |
| `Dataset_Removed_TurnsNodesMissing_AndBack` | シナリオ A で `SetDataset(null)` → `SetDataset(見本)` | 外したとき: 箱は 2 つとも Missing，線は 1 本で両端が幻・`IsInactive`．戻したとき: Machine，線の `Label` `24` |
| `Location_FollowsPlan` | `PlanEdits.MoveNodes` で (200, 80) | 同じインスタンスの `Location` が (200, 80) |
| `Order_FollowsPlan` | 炉，鋳型，作業台の順に足す | `Nodes` の `Id` が `n1`，`n2`，`n3` |
| `View_RoundTrips`  | `SetView(new PlanView(120, -40, 0.5))` | `ViewportLocation` (120, −40)，`ViewportZoom` 0.5．`GetView()` は同じ値 |
| `View_ClampsZoom_AndRejectsNonFinite`（Theory） | 倍率 9 → 2．倍率 0.01 → 0.25．`X` が NaN → (0, 0) と 1．倍率が +∞ → (0, 0) と 1 | |
| `ViewportZoom_Setter_Clamps` | `ViewportZoom = 5` | 2 |
| `LargePlan_RefreshStaysFast` | 炉 100 個と鋳型 100 個．炉 i の溶湯を，鋳型 i〜i+3（100 で折り返す）へつなぐ（箱 200・線 400）．`EditorViewModel` を作ったあと，`PlanEdits.SetCount` で 1 つの炉を 3 台にして `state.Apply` | `Nodes.Count` 200，`Links.Count` 400．その 1 回の `Apply`（計算と表示の作り直し）が 1500 ms より短い（ふだんは数十 ms．遅い PC でも落ちない幅にしてある） |

- [ ] **Step 2: 実装して，通るのを見る**

- [ ] **Step 3: 壊して確かめる（最初から通ったものがあれば，2 か所まで）**

候補: 幻の丸を作らないと `MissingMachine_IsKept_…` が落ちる．箱を毎回作り直すと `Refresh_KeepsInstances_…` が落ちる．

- [ ] **Step 4: コミット**

Commit: `feat(app): 計画と計算の結果から，編集面の箱・口・線を作る`

---

### Task 7: 編集面の裏側 — 操作（重）

**Files:**
- Create: `src/YuukaDev.FactoryPlanner.App/Editor/PendingLinkViewModel.cs`
- Modify: `Editor/EditorViewModel.cs`，`Editor/NodeViewModel.cs`
- Test: `tests/YuukaDev.FactoryPlanner.App.Tests/Editor/EditorEditingTests.cs`

**Interfaces:**
- Consumes: Task 6 の全部．`AmountText`，`ManualEdit`（Task 3）．Core の `PortLookup.CheckLink`，`PlanEdits`．
- Produces（足すもの）:

```csharp
/// 引いている途中の線．Nodify の PendingConnection に結び付ける．
internal sealed class PendingLinkViewModel
{
    public ICommand StartedCommand { get; }      // 引数: 始めた丸（PortViewModel）
    public ICommand CompletedCommand { get; }    // 引数: 離した所の丸（PortViewModel）．空いた所なら null
}

// EditorViewModel に足す
public PendingLinkViewModel Pending { get; }
public ICommand DragCompletedCommand { get; }       // 箱のドラッグが終わった（引数なし）
public ICommand RemoveLinkCommand { get; }          // 引数: LinkViewModel
public ICommand DisconnectPortCommand { get; }      // 引数: PortViewModel
public ICommand DeleteSelectionCommand { get; }     // 選んでいる箱と線を消す
/// 手入力の箱の中身を聞く（引数は，いまの箱．新しく足すときは null）．取り消しは null を返す．Task 12 が入れる．
public Func<ManualNode?, ManualEdit?>? RequestManualEdit { get; set; }
/// 下の欄に出す文（その言語の文字）．
public event Action<string>? Notice;
/// 丸を押した（その場で離した）．Task 8 の候補が受ける．
public event Action<PortViewModel>? PortClicked;
/// 見えている範囲のまん中に，1 台の箱を足して選ぶ．足した箱の ID．建物かレシピがデータに無ければ，何もせず null．
public string? AddMachine(string buildingId, string recipeId);
/// RequestManualEdit(null) の結果で，手入力の箱を足して選ぶ．取り消しなら null．
public string? AddManual();
/// いまの箱の一覧から，ほかの箱の場所を作る（NodePlacement の occupied 用）．
public IReadOnlyCollection<Rect> OccupiedRects();
/// その ID の箱だけを選ぶ（線の選択は外す）．
public void SelectOnly(string nodeId);

// NodeViewModel に足す
public ICommand CommitCountCommand { get; }   // 台数の欄を確定
public ICommand RevertCountCommand { get; }   // 台数の欄を，計画の値に戻す
public ICommand EditCommand { get; }          // 手入力の箱の中身を変える（手入力の箱だけ動く）
```

決まり:
- **線を引く**（`CompletedCommand`）: 引数が null なら何もしない．始めた丸と同じインスタンスなら `PortClicked`．違う丸なら，向きが同じとき `notice.link.direction`．違うときは，出口を `from`・入口を `to` にして `PortLookup.CheckLink(plan, dataset, from.Ref, to.Ref)` を見る: `Ok` → `PlanEdits.AddLink` を `Apply`．`SameNode` → `notice.link.sameNode`．`DifferentProduct` → `notice.link.product`．`UnknownQuantity` → `notice.link.unknown`．`AlreadyLinked` → `notice.link.exists`．`NoSuchPort`・`NodeNotFound` → `notice.link.noPort`．
- **箱を動かす**（`DragCompletedCommand`）: `Location` が計画の位置と違う箱を集め，`NodePlacement.Snap` した位置で `PlanEdits.MoveNodes` を 1 回 `Apply`（何個動かしても，元に戻すは 1 回）．有限でない位置の箱は入れず，`Location` を計画の値に戻す．動いた箱が無ければ `Apply` しない．
- **線を消す**: `RemoveLinkCommand` はその線を，`DisconnectPortCommand` はその丸につながる線の全部を（出口なら `From`，入口なら `To` が同じもの），`PlanEdits.RemoveLinks` で 1 回 `Apply`．
- **選んだものを消す**（`DeleteSelectionCommand`）: `RemoveLinks`（選んだ線）と `RemoveNodes`（選んだ箱）を合わせて 1 回 `Apply`．何も選んでいなければ何もしない．
- **台数**（`CommitCountCommand`）: `AmountText.TryParseCount(CountText)` が読めて，いまと違えば `PlanEdits.SetCount` を `Apply`．どの場合も，終わりに `CountText` を計画の台数の文字に戻す（`007` → `7`，読めなければ元の値）．`IsCountEditable` が偽の箱では，計画を変えない．
- **足す**: 箱の大きさは `NodePlacement.EstimateSize(入口の数, 出口の数, 0)`（機械は `PortLookup.RecipePorts(レシピ, 向き, 1)` の数，手入力は行の数）．場所は `NodePlacement.Centered(ViewportLocation, ViewportSize, 大きさ, OccupiedRects())`．台数は 1．足したら `SelectOnly`．
- **手入力の箱を変える**（`EditCommand`）: 計画のその箱（`ManualNode`）を `RequestManualEdit` に渡し，結果があれば `PlanEdits.UpdateManualNode` を `Apply`（行を消した口の線は，Core が同じ操作の中で消す）．
- どの操作も，計画が変わらなければ `Apply` しない（履歴に空の一手を足さない）．

- [ ] **Step 1: テストを書く（落ちるのを見る）**

`EditorEditingTests`（見本のデータ，日本語．`Drag(a, b)` は，`Pending.StartedCommand.Execute(a)` のあと `Pending.CompletedCommand.Execute(b)`．「計画はそのまま」は，`state.Plan` が前と同じインスタンスで，`History.CanUndo` も変わらないこと）:

| テスト | 手順 | 期待 |
|---|---|---|
| `Drag_OutputToInput_AddsLink` | 炉と鋳型．`Drag(炉の溶湯の出口, 鋳型の溶湯の入口)` | 計画の線は 1 本（`n1` の `Sample_Melt` → `n2` の `Sample_Melt`）．`Links.Count` は 1．`Notice` は上がらない |
| `Drag_InputToOutput_AddsSameLink` | 逆向きに引く | 同じ線（`From` は炉） |
| `Drag_SameDirection_Notices` | 炉の溶湯の出口 → 鋳型の板の出口 | `Notice` は `出口から入口へつないでください．`．計画はそのまま |
| `Drag_DifferentProduct_Notices` | 炉のかすの出口 → 鋳型の溶湯の入口 | `製品が違うので，つなげません．`．計画はそのまま |
| `Drag_SameNode_Notices` | 手入力の箱（入口 鉱石 5，出口 鉱石 5）の出口 → 同じ箱の入口 | `同じ箱の口どうしは，つなげません．` |
| `Drag_UnknownQuantity_Notices` | かくはん機のかたまりの出口 → 手入力の箱（入口 `Sample_Lump` 5）の入口 | `量が決まっていない口には，つなげません．` |
| `Drag_AlreadyLinked_Notices` | 同じ線を 2 回引く | 2 回目に `もうつながっています．`．線は 1 本 |
| `Drag_FromPhantomPort_Notices` | 機械 `Nope` → 鋳型 A（製品 `Sample_Melt` の線）と，鋳型 B．`Drag(Nope の幻の出口, 鋳型 B の溶湯の入口)` | `この口には，つなげません．`．計画はそのまま |
| `Drop_OnEmpty_DoesNothing` | `Drag(炉の溶湯の出口, null)` | 計画はそのまま．`Notice` も `PortClicked` も上がらない |
| `Click_OnPort_RaisesPortClicked` | `Drag(p, p)` | `PortClicked` が `p` で 1 回．計画はそのまま |
| `DragCompleted_MovesChangedNodes_Snapped_OneUndoStep` | (0, 0) と (300, 0) の箱．`Location` を (33, 47) と (310, 95) にして `DragCompletedCommand` | 計画の位置は (40, 40) と (320, 100)．箱の `Location` も同じ．`History.Undo()` 1 回で両方が戻る |
| `DragCompleted_NothingMoved_KeepsPlan` | 動かさずに実行 | 計画はそのまま |
| `DragCompleted_NonFiniteLocation_IsIgnored` | `Location` を (NaN, 0) にして実行 | 計画はそのまま．`Location` は計画の値に戻る |
| `RemoveLink_RemovesOnlyThatLink` | 炉 → 鋳型 A，炉 → 鋳型 B．A への線で `RemoveLinkCommand` | 残る線は B への 1 本 |
| `DisconnectPort_RemovesAllLinksOfThatPort_OneUndoStep` | 同じ計画で，炉の溶湯の出口を `DisconnectPortCommand` | 線は 0 本．`Undo()` 1 回で 2 本に戻る |
| `DisconnectPort_Input_RemovesOnlyIncoming` | 同じ計画で，鋳型 A の溶湯の入口 | 残る線は B への 1 本 |
| `DeleteSelection_RemovesNodesAndLinks_OneUndoStep` | 炉 → 鋳型 A，炉 → 鋳型 B．鋳型 A の箱と，B への線を選んで実行 | 箱は 2 つ（炉と鋳型 B），線は 0 本．`Undo()` 1 回で，箱 3 つ・線 2 本に戻る |
| `DeleteSelection_Nothing_KeepsPlan` | 何も選ばずに実行 | 計画はそのまま |
| `CountText_Commit_Valid_SetsCount`（Theory） | 炉 × 2 の `CountText` に `3`／`１２`／` 7 `／`007` を入れて確定 | 計画の台数が 3／12／7／7．`CountText` は `3`／`12`／`7`／`7` |
| `CountText_Commit_Invalid_Reverts`（Theory） | `0`，`-1`，`abc`，空，`1.5`，`1000000` | 計画はそのまま．`CountText` は `2` |
| `CountText_Commit_SameValue_KeepsPlan` | `2` で確定 | 計画はそのまま |
| `CountText_Revert_RestoresPlanValue` | `9` を入れて `RevertCountCommand` | `CountText` は `2`．計画はそのまま |
| `CountText_MissingNode_IsNotEditable` | 機械 `Nope` × 3 の `CountText` に `9` を入れて確定 | 計画はそのまま．`CountText` は `3` |
| `AddMachine_PlacesAtViewportCentre_AndSelects` | `ViewportSize` を 1000 × 600 にして `AddMachine("SampleSmelter", "SampleSmeltOre")` | 戻り値は `n1`．箱は (380, 200)，台数 1．`SelectedNodes` はその箱だけ |
| `AddMachine_Second_IsShifted` | 続けてもう 1 回 | 2 つ目は (580, 400)．`SelectedNodes` は 2 つ目だけ |
| `AddMachine_UnknownRecipe_ReturnsNull` | `AddMachine("Nope", "Nope")`／`AddMachine("SampleSmelter", "Nope")` | null．計画はそのまま |
| `AddManual_UsesDialogResult` | `RequestManualEdit` が `ManualEdit("買う", 空, [鉱石 60])` を返す | 手入力の箱が (380, 260) に足され，題と行が入る．選ばれている．聞かれたときの引数は null |
| `AddManual_CancelledOrNoDialog_KeepsPlan`（Theory） | `RequestManualEdit` が null を返す／入れていない | 戻り値 null．計画はそのまま |
| `EditManual_UpdatesNode_AndDropsLinksOfRemovedRows` | 手入力（出口 鉱石 60）→ 炉．`EditCommand` で，出口を 燃料 5 だけにした結果を返す | 箱の出口は 燃料 5．線は 0 本．`Undo()` 1 回で，鉱石 60 と線が戻る．聞かれたときの引数は，その箱（題と行が同じ） |
| `EditManual_Cancelled_KeepsPlan` | null を返す | 計画はそのまま |
| `EditCommand_OnMachineNode_DoesNothing` | 炉の `EditCommand` | 聞かれない．計画はそのまま |

- [ ] **Step 2: 実装して，通るのを見る**

- [ ] **Step 3: 壊して確かめる（最初から通ったものがあれば，2 か所まで）**

候補: `CheckLink` を通さずに `AddLink` すると `Drag_UnknownQuantity_Notices` が落ちる．箱ごとに `Apply` すると `DragCompleted_…_OneUndoStep` が落ちる．

- [ ] **Step 4: コミット**

Commit: `feat(app): 編集面の操作（線を引く・消す，箱を動かす・足す・消す，台数）を足す`

---

### Task 8: 候補（重）

**Files:**
- Create: `src/YuukaDev.FactoryPlanner.App/Editor/CandidatesViewModel.cs`
- Modify: `Editor/EditorViewModel.cs`
- Test: `tests/YuukaDev.FactoryPlanner.App.Tests/Editor/CandidatesTests.cs`

**Interfaces:**
- Consumes: Task 6・7．Core の `RecipeCandidates.Producers` / `Consumers`，`MachineCount.MinimumFor` / `ManualAmountFor`，`PlanEdits.AddProducerFor` / `AddConsumerFor` / `AddManualSourceFor`．
- Produces:

```csharp
/// 候補の 1 行．
internal sealed class CandidateItem
{
    public bool IsManual { get; }            // 「手入力の箱で入れる」の行
    public string Title { get; }             // 建物の名前．手入力の行は cand.manual
    public string? IconPath { get; }         // 建物の絵．手入力の行は null
    public string Detail { get; }            // DisplayText.RecipeDetail．手入力の行は cand.manual.amount（製品の名前，量）
    public ImmutableArray<RecipeItemView> Inputs { get; }    // DisplayText.RecipeItems．手入力の行は空
    public ImmutableArray<RecipeItemView> Outputs { get; }   // 手入力の行は，その製品 1 つ（量は，入れる量）
    public string PerMachineText { get; }    // cand.perMachine（製品の名前，1 台あたりの量）．手入力の行は ""
    public string CountText { get; }         // cand.count（足される台数）．手入力の行は ""
    public bool IsLocked { get; }            // 解放されていない（「解放済みだけ」を外したときだけ出る）
}

internal sealed class CandidatesViewModel : ObservableObject
{
    public bool IsOpen { get; set; }                         // 画面（外を押す，Esc）からも閉じられる
    public PortViewModel? Port { get; }                      // 押した丸
    public Point Anchor { get; }                             // 開いたときの丸の位置（編集面の座標）．出す場所の基準
    public string Title { get; }                             // cand.producers / cand.consumers（製品の名前）
    public string? ProductIconPath { get; }
    public ObservableCollection<CandidateItem> Items { get; }
    public string Hint { get; }                              // 行があれば cand.hint，無ければ cand.none
    public string HiddenText { get; }                        // cand.hidden（隠した数）．隠していなければ ""
    public ICommand ChooseCommand { get; }                   // 引数: CandidateItem
    public void Open(PortViewModel port);
    public void Close();
}

// EditorViewModel に足す
public CandidatesViewModel Candidates { get; }   // PortClicked で Open する
```

決まり:
- `Open`: `port.CanConnect` が偽（幻の丸，量が決まっていない口）なら，開かない．
- **入口**を押したとき: `RecipeCandidates.Producers(dataset, 製品, state.UnlockedOnly)` の順に行を作る．足される台数は，ふつうの入口なら `MachineCount.MinimumFor(届いていない量, 候補の PerMachine)`，捨てる入口なら 1．届いていない量は `Quantity − Delivered`（0 未満なら 0）．
  最後に「手入力の箱で入れる」の行を足す（量は `MachineCount.ManualAmountFor(届いていない量)`）．ただし，捨てる入口と，届いていない量が 0 の入口には足さない．
- **出口**を押したとき: `RecipeCandidates.Consumers(…)` の順．台数は 1．手入力の行は無い．
- `HiddenText`: `state.UnlockedOnly` が真のとき，`unlockedOnly: false` で引いた数との差が 1 以上なら `cand.hidden`（差）．
- `IsLocked`: 建物かレシピの `IsUnlocked` が false．
- `ChooseCommand`: 入口なら `PlanEdits.AddProducerFor(plan, port.Ref, 建物, レシピ, 台数, x, y)`，手入力の行なら `PlanEdits.AddManualSourceFor(plan, port.Ref, node.manual.defaultTitle の文字, 量, x, y)`，出口なら `PlanEdits.AddConsumerFor(plan, port.Ref, 建物, レシピ, 1, x, y)` を `Apply`．場所は，入口なら `NodePlacement.LeftOf(押した箱の四角, 足す箱の大きさ, editor.OccupiedRects())`，出口なら `RightOf`（箱の四角は `Location` と `EstimatedSize`．足す箱の大きさは Task 7 の「足す」と同じ）．足した箱を `SelectOnly` して，閉じる．
- `Anchor` は，`Open` のときの `port.Anchor` を写す（つながっていない丸の `Anchor` は，線を引いている間だけ正しい．`PortClicked` の時点では正しい）．
- `state.Refreshed` が上がったら（理由を問わず）閉じる．`ViewportLocation` か `ViewportZoom` が変わったときも閉じる（出した場所がずれるため）．

- [ ] **Step 1: テストを書く（落ちるのを見る）**

`CandidatesTests`（見本のデータ，日本語．「押す」は `editor.Candidates.Open(丸)`）:

| テスト | 手順 | 期待 |
|---|---|---|
| `Inlet_ListsProducers_WithCountCoveringTheGap_AndManualRow` | 鋳型 × 2 だけ．溶湯の入口を押す | `IsOpen` 真．`Title` `見本の溶湯 を作るレシピ`．`ProductIconPath` は `Sample_Melt.png` で終わる．行は 2 つ: ① `Title` `見本の炉`，`CountText` `× 2`，`PerMachineText` `1 台で 見本の溶湯 18`，`Detail` `見本の鉱石 24 + 見本の燃料 6 → 見本の溶湯 18 + 見本のかす 6 + 見本の煙 12`，`IsLocked` 偽，`IconPath` は `SampleSmelter.png` で終わる ② `IsManual` 真，`Title` `手入力の箱で入れる`，`Detail` `見本の溶湯 24`，`CountText` `""`．`Hint` `選ぶと箱が足され，線がつながる．`．`HiddenText` `未解放の 1 件は隠している．` |
| `Inlet_UnlockedOnlyOff_ShowsLockedRecipes` | 同じ計画で `state.UnlockedOnly = false` にしてから押す | 行は 3 つ: `SampleSmeltOre`（`× 2`），`SampleSmeltOreRich`（`× 1`，`1 台で 見本の溶湯 30`，`IsLocked` 真），手入力．`HiddenText` `""` |
| `Inlet_Shortage_CountsOnlyTheMissingAmount` | 炉 × 1 → 鋳型 × 2．鋳型の溶湯の入口 | 炉の行は `× 1`．手入力の行は `見本の溶湯 6` |
| `Inlet_Balanced_OffersOneMachine_NoManualRow` | 炉 × 2 → 鋳型 × 2．鋳型の溶湯の入口 | 行は 1 つ（炉，`× 1`） |
| `Inlet_NoProducers_OnlyManualRow` | 炉 × 2 だけ．鉱石の入口 | 行は 1 つ（手入力，`見本の鉱石 48`）．`Hint` は `cand.hint` の文．`HiddenText` `""` |
| `Inlet_Fraction_RoundsManualAmount` | 作業台 × 1 だけ．板の入口 | 鋳型の行は `× 1`（`1 台で 見本の板 12`）．手入力の行は `見本の板 4.3`．`HiddenText` `未解放の 1 件は隠している．` |
| `DisposalInlet_OffersOneMachine_NoManualRow` | 排気口 × 1 だけ．煙の入口 | 行は 1 つ（炉，`× 1`，`1 台で 見本の煙 12`） |
| `Outlet_ListsConsumers_CountOne_NoManualRow` | 炉 × 2 だけ．溶湯の出口 | `Title` `見本の溶湯 を使うレシピ`．行は 1 つ（`見本の鋳型`，`× 1`，`1 台で 見本の溶湯 12`） |
| `Outlet_ToDisposal_IsListed` | 炉 × 2 だけ．煙の出口 | 行は 1 つ（`見本の排気口`，`1 台で 見本の煙 45`） |
| `Outlet_NoConsumers_ShowsNone` | 排気口 × 1 だけ．もやの出口 | `IsOpen` 真．行は 0．`Hint` `当てはまるレシピがありません．` |
| `Port_ThatCannotConnect_DoesNotOpen`（Theory） | かくはん機のかたまりの出口／機械 `Nope` の幻の丸 | `IsOpen` 偽 |
| `PortClicked_OpensCandidates_AndCopiesAnchor` | 丸の `Anchor` を (500, 300) にしてから，`Pending` で，その丸を押してその場で離す | `IsOpen` 真．`Port` はその丸．`Anchor` は (500, 300) |
| `Closes_WhenViewportMoves`（Theory） | 開いたあと，`editor.ViewportLocation = (10, 0)`／`editor.ViewportZoom = 1.5` | `IsOpen` 偽 |
| `Items_CarryRecipeItems` | 鋳型 × 2 の溶湯の入口 | 炉の行の `Inputs` は 2 つ（`見本の鉱石`・`24`，`見本の燃料`・`6`），`Outputs` は 3 つ．手入力の行の `Inputs` は空，`Outputs` は 1 つ（`見本の溶湯`，`…Sample_Melt.png`，`24`） |
| `Choose_Producer_AddsLinkedNodeOnTheLeft_Selects_Closes` | 鋳型 × 2 を (400, 200) に．溶湯の入口を押し，炉の行を選ぶ | 計画に炉 × 2 が (120, 200) に足され，その溶湯 → 鋳型の溶湯の線がある．`SelectedNodes` は足した箱だけ．`IsOpen` 偽．鋳型の溶湯は札なし．`Undo()` 1 回で，箱も線も消える |
| `Choose_Manual_AddsManualSource` | 同じ計画で，手入力の行を選ぶ | 手入力の箱（題 `手入力`，出口 溶湯 24）が (120, 200) に足され，線がある |
| `Choose_Consumer_AddsLinkedNodeOnTheRight` | 炉 × 2 を (0, 0) に．溶湯の出口を押し，鋳型の行を選ぶ | 鋳型 × 1 が (280, 0) に足され，炉の溶湯 → その溶湯の線がある |
| `Choose_AvoidsOccupiedPlace` | 鋳型 × 2 を (400, 200) に，作業台を (120, 200) に置いてから，炉の行を選ぶ | 炉は (120, 340) に足される（作業台 226 × 110 の下） |
| `Closes_OnAnyRefresh`（Theory） | 開いたあと，`state.Apply(別の計画)`／`loc.Language = English`／`state.UnlockedOnly = false`／`state.SetDataset(同じデータ)` | どれも `IsOpen` 偽 |
| `English_UsesEnglishTexts` | English にしてから，鋳型 × 2 の溶湯の入口 | `Title` `Recipes that make Sample melt`．炉の行の `PerMachineText` `18 Sample melt per machine`．手入力の行の `Title` `Supply from a manual box`，`Detail` `24 Sample melt` |

- [ ] **Step 2: 実装して，通るのを見る**

- [ ] **Step 3: 壊して確かめる（最初から通ったものがあれば，2 か所まで）**

候補: 台数をいつも 1 にすると `Inlet_ListsProducers_…` が落ちる．捨てる入口にも手入力の行を出すと `DisposalInlet_…` が落ちる．

- [ ] **Step 4: コミット**

Commit: `feat(app): 丸を押したときの候補（作るレシピ・使うレシピ・手入力）を足す`

---

### Task 9: 左の一覧と検索（重）

**Files:**
- Modify: `src/YuukaDev.FactoryPlanner.Core/Candidates/RecipeCandidates.cs`
- Test（Core）: `tests/YuukaDev.FactoryPlanner.Core.Tests/Candidates/RecipeCandidatesTests.cs`（足す）
- Create: `src/YuukaDev.FactoryPlanner.App/Panels/RecipeSearch.cs`，`Panels/RecipeListViewModel.cs`
- Test: `tests/YuukaDev.FactoryPlanner.App.Tests/Panels/RecipeSearchTests.cs`，`Panels/RecipeListTests.cs`

**Interfaces:**
- Consumes: `PlannerState`，`DisplayText`，`RecipeItemView`（Task 3）．編集面（Task 6〜8）には依存しない（足す操作は，デリゲートで受け取る）．
- Produces（Core）:

```csharp
namespace YuukaDev.FactoryPlanner.Core.Candidates;

/// <summary>建物とレシピの組．</summary>
public sealed record BuildingRecipe(Building Building, Recipe Recipe);

// RecipeCandidates に足す
/// <summary>
/// 全部の建物とレシピの組（データセットの中の順）．unlockedOnly が真のときは，Producers / Consumers と同じ決まりで外す
/// （解放されていないと分かっている建物とレシピを外す．不明は外さない）．
/// </summary>
public static ImmutableArray<BuildingRecipe> All(Dataset dataset, bool unlockedOnly)
```

`Producers` / `Consumers` の中の走査（`Find`）は，`All` の結果をたどる形に直す（「解放済みだけ」の決まりを 1 か所にするため）．既存のテストは，そのまま通ること．

- Produces（アプリ）:

```csharp
namespace YuukaDev.FactoryPlanner.App.Panels;

/// 検索の当て方（左の一覧と，手入力の箱の製品の検索が使う）．
internal static class RecipeSearch
{
    /// 語に分ける．NFKC に直して（全角の英数字と空白を半角にする），空白で区切る．空の語は入れない．
    public static ImmutableArray<string> Words(string? text);
    /// 語の全部が haystack に含まれるか（haystack も NFKC に直す．大文字・小文字を区別しない）．語が無ければ真．
    public static bool Matches(string haystack, ImmutableArray<string> words);
    /// 検索の対象: 建物の名前と ID，レシピの ID，入出力の製品の名前と ID を，改行でつないだもの．名前は，いまの言語のもの．
    public static string Haystack(Building building, Recipe recipe, PlannerState state);
}

/// 左の一覧の 1 行．
internal sealed class RecipeRow
{
    public string BuildingId { get; }
    public string RecipeId { get; }
    public string Title { get; }                              // 建物の名前
    public string? IconPath { get; }                          // 建物の絵
    public ImmutableArray<RecipeItemView> Inputs { get; }     // DisplayText.RecipeItems
    public ImmutableArray<RecipeItemView> Outputs { get; }
    public string Detail { get; }                             // DisplayText.RecipeDetail（ツールチップ用）
    public bool IsLocked { get; }                             // 建物かレシピの IsUnlocked が false
}

internal sealed class RecipeListViewModel : ObservableObject
{
    /// addMachine（建物の ID，レシピの ID）と addManual は，編集面の AddMachine / AddManual につなぐ（Task 12）．
    public RecipeListViewModel(PlannerState state, Action<string, string> addMachine, Action addManual);
    public string SearchText { get; set; }
    public bool UnlockedOnly { get; set; }                    // state.UnlockedOnly と同じ値（どちらから変えても，そろう）
    public ImmutableArray<RecipeRow> Rows { get; }            // 作り直すたびに，丸ごと差し替えて PropertyChanged を 1 回上げる（1 行ずつ足さない）
    public bool IsEmpty { get; }                              // 行が無い（left.empty を出す）
    public ICommand AddCommand { get; }                       // 引数: RecipeRow
    public ICommand AddManualCommand { get; }
}
```

決まり:
- 行は `RecipeCandidates.All(state.Dataset, state.UnlockedOnly)` の順で，検索に当たるものだけ．
- 行を作り直すのは，データ・言語・「解放済みだけ」が変わったときと，`SearchText` が変わったとき．計画が変わっただけでは作り直さない（箱を足すたびに一覧が動かないように）．
- 検索の対象の文字は，行ごとに 1 回だけ作って覚える（1 文字打つたびに作り直さない）．

- [ ] **Step 1: テストを書く（落ちるのを見る）**

Core（`RecipeCandidatesTests` に足す．見本のデータ）:

| テスト | 期待 |
|---|---|
| `All_UnlockedOnly_SkipsLockedBuildingsAndRecipes` | 8 組．順に `SampleSmelter/SampleSmeltOre`，`SampleCaster/SampleCastPlate`，`SampleBench/SamplePartFromPlate`，`SampleVent/SampleVentFume`，`SampleBoiler/SampleBoil`，`SampleTurbine/SampleSpin`，`SampleDynamo/SampleGenerate`，`SampleMixer/SampleMixGel` |
| `All_IncludingLocked_ListsEverythingInDatasetOrder` | 10 組．2 つ目は `SampleSmelter/SampleSmeltOreRich`，最後は `SampleLab/SampleRefinePart` |
| `All_UnknownUnlockState_IsKept` | `isUnlocked` を書いていない建物とレシピ（既存の `Order_FollowsTheDataset_AndUnknownBuildingIsKept` と同じ作り方のデータ）は，`unlockedOnly: true` でも入る |

`RecipeSearchTests`:

| テスト | 入力 → 期待 |
|---|---|
| `Words_SplitOnSpaces_Normalized`（Theory） | `炉 溶湯` → [`炉`, `溶湯`]．`炉　溶湯`（全角の空白）→ 同じ．`  ` → 空．null → 空．`ＳＰＩＮ` → [`SPIN`] |
| `Matches_AllWords_IgnoringCaseAndWidth`（Theory） | haystack `見本の炉\nSampleSmelter`: 語なし → 真．[`smelter`] → 真．[`炉`, `SAMPLE`] → 真．[`炉`, `鋳型`] → 偽．haystack `ＡＢＣ`，[`abc`] → 真 |
| `Haystack_HasNamesAndIds` | 炉の `SampleSmeltOre`（日本語）→ `見本の炉`，`SampleSmelter`，`SampleSmeltOre`，`見本の鉱石`，`Sample_Ore`，`見本の煙`，`Sample_Fume` を含む．English にすると `Sample smelter` を含み，`見本の炉` を含まない |

`RecipeListTests`（見本のデータ，日本語．`added` は，`addMachine` に渡された組を覚えるリスト）:

| テスト | 手順 | 期待 |
|---|---|---|
| `Rows_UnlockedOnly_ListsEightInDatasetOrder` | 作るだけ | 8 行．1 行目: `Title` `見本の炉`，`RecipeId` `SampleSmeltOre`，`IconPath` は `SampleSmelter.png` で終わる，`IsLocked` 偽，`Inputs` は 2 つ（`見本の鉱石`・`24`，`見本の燃料`・`6`），`Outputs` は 3 つ，`Detail` `見本の鉱石 24 + 見本の燃料 6 → 見本の溶湯 18 + 見本のかす 6 + 見本の煙 12`．最後の行は `SampleMixer`（`IconPath` null） |
| `Rows_IncludingLocked_ListsTen_AndMarksLocked` | `UnlockedOnly = false` | 10 行．2 行目 `SampleSmeltOreRich` と最後の `SampleLab` は `IsLocked` 真．`state.UnlockedOnly` は偽 |
| `UnlockedOnly_FollowsState` | `state.UnlockedOnly = false` | `UnlockedOnly` は偽で，`PropertyChanged` が上がる．10 行 |
| `Search_ByBuildingName` | `SearchText = "炉"` | 1 行（`SampleSmelter`） |
| `Search_ByProductName_FindsMakersAndUsers` | `溶湯` | 2 行（`SampleSmelter`，`SampleCaster`） |
| `Search_ById_IgnoresCase` | `samplespin` | 1 行（`SampleTurbine`） |
| `Search_ByProductId` | `Sample_Fume` | 2 行（`SampleSmelter`，`SampleVent`） |
| `Search_AllWordsMustMatch` | `水 鉱石` | 1 行（`SampleMixer`） |
| `Search_FullWidthLettersAndSpace` | `ＳＡＭＰＬＥ　ｓｐｉｎ` | 1 行（`SampleTurbine`） |
| `Search_NoMatch_IsEmpty` | `zzz` | 0 行．`IsEmpty` 真 |
| `Search_UsesCurrentLanguage` | English にして `炉` → 0 行．`smelter` → 1 行．`かたまり`（英語の名前が無い製品）→ 1 行（`SampleMixer`） |
| `Add_PassesBuildingAndRecipe` | 2 行目（鋳型）で `AddCommand` | `added` は [(`SampleCaster`, `SampleCastPlate`)] |
| `AddManual_CallsDelegate` | `AddManualCommand` | `addManual` が 1 回 |
| `PlanChange_DoesNotRebuildRows` | 1 行目のインスタンスを覚えて，`state.Apply`（箱を足す） | 1 行目は同じインスタンス |
| `DatasetChange_RebuildsRows` | `state.SetDataset(null)` → `SetDataset(見本)` | 0 行で `IsEmpty` 真 → 8 行 |
| `LanguageChange_UpdatesTitles` | English | 1 行目の `Title` `Sample smelter`，`Inputs[0].Name` `Sample ore` |

- [ ] **Step 2: 実装して，通るのを見る**（Core の `dotnet test` も通ること）

- [ ] **Step 3: 壊して確かめる（最初から通ったものがあれば，2 か所まで）**

候補: `All` で建物の `IsUnlocked` を見ないと `All_UnlockedOnly_…` が落ちる．

- [ ] **Step 4: コミット**（2 つに分ける）

Commit: `feat(core): 建物とレシピの組を，解放の条件つきで全部出す関数を足す`
Commit: `feat(app): 左の一覧（レシピの検索と，箱を足す）の裏側を足す`

---

### Task 10: 右の収支（軽）

**Files:**
- Create: `src/YuukaDev.FactoryPlanner.App/Panels/BalanceViewModel.cs`
- Test: `tests/YuukaDev.FactoryPlanner.App.Tests/Panels/BalanceTests.cs`

**Interfaces:**
- Consumes: `PlannerState`，`DisplayText.Amount`（Task 3）．Core の `Balance`，`Totals`．
- Produces:

```csharp
internal enum BalanceGroupKind { Shortage, External, Surplus, Disposal }

internal sealed class BalanceRow
{
    public string ProductId { get; }
    public string Name { get; }
    public string? IconPath { get; }
    public string Value { get; }      // 不足は "−18"（U+2212），余りは "+48"，ほかは数字だけ
    public string Note { get; }       // 無ければ ""
}

internal sealed class BalanceGroup
{
    public BalanceGroupKind Kind { get; }
    public string Title { get; }      // right.shortage / right.external / right.surplus / right.disposal
    public ImmutableArray<BalanceRow> Rows { get; }
}

internal sealed class BalanceViewModel : ObservableObject
{
    public BalanceViewModel(PlannerState state);
    /// 行のある欄だけ．順は 不足，外から要る，余る・できる，捨てる．行の順は Core が返す順のまま．
    public ImmutableArray<BalanceGroup> Groups { get; }
    public bool IsEmpty { get; }            // 計画に箱が 1 つも無い（right.empty を出す）
    public string Machines { get; }         // right.machines.value
    public string Workers { get; }          // right.workers.value
    public string PowerConsumed { get; }    // right.kw
    public string PowerGenerated { get; }   // right.kw
}
```

行の文字（量は `DisplayText.Amount`）:

| 欄 | Value | Note |
|---|---|---|
| 不足 | `−` + `Shortage` | `right.shortage.note`（`Produced`，`Consumed`） |
| 外から要る | `Total` | `FromManual` が 0 なら `""`．`Unconnected` が 0 なら `right.external.manual`．どちらも 0 でなければ `right.external.partManual`（`FromManual`） |
| 余る・できる | `+` + `Surplus` | `""` |
| 捨てる | `Disposed` | `right.disposal.note`（`Headroom`） |

`state.Refreshed` のたびに作り直す（理由を問わない）．作った時点の計画も，すぐに写す．

- [ ] **Step 1: 実装する**

- [ ] **Step 2: テスト**

`BalanceTests`（見本のデータ，日本語）．計画 P は「手入力（出口 鉱石 30）→ 炉 × 2（鉱石）．炉の溶湯 → 鋳型 × 4．炉の煙 → 排気口 × 1」．

| テスト | 計画 | 期待 |
|---|---|---|
| `PlanP_ShowsFourGroupsInOrder` | P | 欄は 4 つ（`不足`，`外から要る`，`余る・できる`，`捨てる`）．不足: `見本の鉱石` `−18` `作る 30・使う 48`，`見本の溶湯` `−12` `作る 36・使う 48`．外から要る: `見本の鉱石` `30` `手入力の箱から`，`見本の燃料` `12` `""`．余る・できる: `見本の板` `+48`，`見本のもや` `+15`，`見本のかす` `+12`．捨てる: `見本の煙` `24` `余力 21`．鉱石の行の `IconPath` は `Sample_Ore.png` で終わる．`Machines` `7 台`，`Workers` `20 人`，`PowerConsumed` `160 kW`，`PowerGenerated` `0 kW`．`IsEmpty` 偽 |
| `EmptyGroups_AreHidden` | 炉 × 2 → 鋳型 × 2 | 欄は 2 つ（External，Surplus）．外から要る: 鉱石 `48`，燃料 `12`．余る・できる: 煙 `+24`，板 `+24`，かす `+12`，溶湯 `+12` |
| `External_PartlyManual_ShowsPart` | 手入力（鉱石 30）→ 炉 A × 1．炉 B × 1 はつながない | 外から要る: 鉱石 `48` `うち手入力の箱から 24`，燃料 `12` |
| `Disposal_Full_ShowsZeroHeadroom` | 炉 × 4 の煙 → 排気口 × 1 | 捨てる: 煙 `45` `余力 0`．余る・できるに 煙 `+3` がある |
| `Generator_ShowsGeneratedPower` | ボイラー → タービン → 発電機 × 2 | `PowerGenerated` `900 kW`，`PowerConsumed` `0 kW`，`Machines` `4 台`，`Workers` `6 人`．不足: `見本の回転力` `−500` `作る 500・使う 1000` |
| `Fractions_AndPower` | かくはん機 × 2 と 作業台 × 1（つながない） | 外から要る: 水 `50`，鉱石 `10`，板 `4.3`．余る・できる: ゲル `+30`，部品 `+2.6`．`PowerConsumed` `110 kW`，`Workers` `8 人` |
| `EmptyPlan_IsEmpty` | 箱なし | `IsEmpty` 真．欄は 0．`Machines` `0 台` |
| `MissingNode_IsNotCounted` | 機械 `Nope` × 3 → 鋳型 × 1（溶湯の線） | 例外なし．`Machines` `1 台`，`Workers` `2 人`，`PowerConsumed` `40 kW`．外から要る: 溶湯 `12` |
| `English_UsesEnglishTexts` | English にして，炉 × 2 → 鋳型 × 2 | 欄の題 `Needed from outside`，`Surplus / produced`．`Machines` `4`，`Workers` `16`．1 行目の `Name` `Sample ore` |
| `Refresh_FollowsPlanAndLanguage` | 箱を足す → 消す | `IsEmpty` が 偽 → 真．`PropertyChanged` が上がる |

- [ ] **Step 3: コミット**

Commit: `feat(app): 右の収支の裏側を足す`

---

### Task 11: 手入力の箱の窓の裏側（重）

**Files:**
- Create: `src/YuukaDev.FactoryPlanner.App/Panels/ManualEditorViewModel.cs`
- Test: `tests/YuukaDev.FactoryPlanner.App.Tests/Panels/ManualEditorTests.cs`

**Interfaces:**
- Consumes: `PlannerState`，`ManualEdit`，`AmountText`（Task 3），`RecipeSearch.Words` / `Matches`（Task 9）．
- Produces:

```csharp
/// 手入力の箱の 1 行．
internal sealed class ManualRowViewModel : ObservableObject
{
    public string ProductId { get; }
    public string Name { get; }
    public string? IconPath { get; }
    public string AmountText { get; set; }
    public bool IsValid { get; }              // AmountText.TryParseAmount で読める
}

/// 足せる製品の 1 つ．
internal sealed record ProductChoice(string ProductId, string Name, string? IconPath);

internal sealed class ManualEditorViewModel : ObservableObject
{
    /// node が null なら新しい箱（題は node.manual.defaultTitle の文字，行なし）．
    public ManualEditorViewModel(PlannerState state, ManualNode? node);
    public string Title { get; set; }
    public ObservableCollection<ManualRowViewModel> Inputs { get; }
    public ObservableCollection<ManualRowViewModel> Outputs { get; }
    public string SearchText { get; set; }
    public ImmutableArray<ProductChoice> Products { get; }         // 検索に当たる製品（データセットの順）．検索が空なら全部．検索のたびに，丸ごと差し替える
    public bool HasNoProducts { get; }                            // manual.noProducts を出す
    public ICommand AddInputCommand { get; }       // 引数: ProductChoice
    public ICommand AddOutputCommand { get; }      // 引数: ProductChoice
    public ICommand RemoveCommand { get; }         // 引数: ManualRowViewModel（どちらの側の行でも）
    public bool CanAccept { get; }                 // 全部の行の量が読める
    /// 「決定」で受け取る結果．CanAccept が偽なら null．
    public ManualEdit? Result();
}
```

決まり:
- 読み込み: 行は，箱の `Inputs`・`Outputs` の順．同じ側に同じ製品が 2 行以上あれば，量を足して 1 行にする（最初の行の位置）．量の文字は `AmountText.FormatAmount`．データに無い製品の行も残す（名前は ID）．
- 足す: その側に同じ製品の行があれば，何もしない．無ければ，量 `0` の行を最後に足す．入口と出口に同じ製品があるのは構わない．
- 検索: `RecipeSearch.Words(SearchText)` の全部が，製品の「名前 + 改行 + ID」に当たるもの．
- `Result`: 題は前後の空白を除く（空でもよい）．量は `AmountText.TryParseAmount` の値．行の順はそのまま．
- `CanAccept` は，行の `AmountText` が変わるたび・行を足す・消すたびに見直し，変わったら `PropertyChanged` を上げる．

- [ ] **Step 1: テストを書く（落ちるのを見る）**

`ManualEditorTests`（見本のデータ，日本語）:

| テスト | 手順 | 期待 |
|---|---|---|
| `New_StartsWithDefaultTitle_NoRows_AllProducts` | `node` null | `Title` `手入力`．行なし．`Products` は 13 個（最初は `Sample_Ore`・`見本の鉱石`・絵は `Sample_Ore.png` で終わる．最後は `Sample_Lump`・絵は null）．`CanAccept` 真．`Result()` は 題 `手入力`・行なし |
| `Existing_LoadsRows_FormatsAmounts_MergesDuplicates` | 題 `買う`，入口 [鉱石 10，鉱石 5，燃料 2.50]，出口 [水 0.1234] の箱 | `Title` `買う`．入口は 2 行（鉱石 `15`，燃料 `2.5`），出口は 1 行（水 `0.1234`） |
| `Existing_UnknownProduct_IsKept` | 出口 [`Nope` 3] | 行の `Name` `Nope`，`IconPath` null．`Result()` にも残る |
| `Search_FiltersProducts`（Theory） | `鉱石` → [`Sample_Ore`]．`sample_f` → [`Sample_Fuel`, `Sample_Fume`]．`zzz` → 空で `HasNoProducts` 真．空 → 13 個 | |
| `AddInput_AddsRowWithZero` | `AddInputCommand`（鉱石） | 入口に 1 行（鉱石 `0`）．出口は空 |
| `Add_SameProductTwiceOnOneSide_IsIgnored` | 鉱石を入口に 2 回 | 1 行 |
| `Add_SameProductOnBothSides_IsAllowed` | 鉱石を入口と出口に | 1 行ずつ |
| `Remove_RemovesRowFromItsSide` | 入口と出口に足して，出口の行を `RemoveCommand` | 入口 1 行，出口 0 行 |
| `Amount_Invalid_BlocksAccept`（Theory） | 行の `AmountText` に `abc`／`-1`／空／`1e3` | 行の `IsValid` 偽．`CanAccept` 偽（`PropertyChanged` が上がる）．`Result()` は null |
| `Amount_FixedAgain_AllowsAccept` | `abc` → `60` | `CanAccept` 真 |
| `Amount_FullWidth_IsRead` | `６０` と `２．５` | `Result()` の量は 60 と 2.5 |
| `Amount_RoundsToFourDecimals` | `1.23456` | 1.2346 |
| `Result_TrimsTitle_KeepsRowOrder` | 題 `  買う  `．燃料，鉱石の順に出口へ足す | 題 `買う`．出口の順は 燃料，鉱石 |
| `Result_EmptyTitle_IsAllowed` | 題を空にする | `Result()` の題は `""` |
| `English_UsesEnglishNames` | English にしてから作る（`node` null） | `Title` `Manual`．`Products[0].Name` `Sample ore` |

- [ ] **Step 2: 実装して，通るのを見る**

- [ ] **Step 3: 壊して確かめる（最初から通ったものがあれば，2 か所まで）**

候補: `CanAccept` をいつも真にすると `Amount_Invalid_BlocksAccept` が落ちる．

- [ ] **Step 4: コミット**

Commit: `feat(app): 手入力の箱の中身を変える窓の裏側を足す`

---

### Task 12: 全体の裏側（重）

**Files:**
- Create: `src/YuukaDev.FactoryPlanner.App/Shell/IDialogs.cs`，`Shell/MainViewModel.cs`
- Test: `tests/YuukaDev.FactoryPlanner.App.Tests/Shell/MainViewModelTests.cs`，`Shell/FakeDialogs.cs`

**Interfaces:**
- Consumes: Task 2〜11 の全部．Core の `PlanFile`，`PlanDocument`，`PlanFileException`．
- Produces:

```csharp
namespace YuukaDev.FactoryPlanner.App.Shell;

internal enum SaveChoice { Save, Discard, Cancel }

/// 窓を出す操作．裏側は，これを通してだけ窓を出す（テストは偽物を入れる）．
internal interface IDialogs
{
    string? PickOpenFile();                                  // 取り消しは null
    string? PickSaveFile(string suggestedName);              // 取り消しは null
    SaveChoice ConfirmSave(string documentName);
    void ShowError(string message);
    ManualEdit? EditManual(ManualEditorViewModel editor);    // 取り消しは null
}

internal sealed record DatasetOption(DatasetChoice Choice, string Label);
internal sealed record LanguageOption(UiLanguage Language, string Label);    // 「日本語」「English」
internal sealed record RecentFileItem(string Path, string Label);            // Label はファイル名

internal sealed class MainViewModel : ObservableObject
{
    public MainViewModel(PlannerState state, DatasetLibrary library, SettingsStore settings, IconCache icons, AppLog log, IDialogs dialogs);
    public PlannerState State { get; }
    public EditorViewModel Editor { get; }
    public RecipeListViewModel RecipeList { get; }
    public BalanceViewModel Balance { get; }
    public string Title { get; }                       // 「無題 — Factory Planner」「a.fplan* — Factory Planner」（— は U+2014）
    public string? FilePath { get; }
    public string Notice { get; }                      // 下の欄．無ければ ""
    public ObservableCollection<DatasetOption> Datasets { get; }
    public DatasetOption? SelectedDataset { get; set; }
    public bool HasNoUsableDataset { get; }            // 使えるデータセットが，一覧に 1 つも無い
    public bool ShowsGuide { get; }                    // 中央に案内を出す: HasNoUsableDataset で，計画に箱が無い
    public IReadOnlyList<LanguageOption> Languages { get; }
    public LanguageOption SelectedLanguage { get; set; }
    public ObservableCollection<RecentFileItem> RecentFiles { get; }
    public bool HasRecentFiles { get; }
    public ICommand NewCommand { get; }
    public ICommand OpenCommand { get; }
    public ICommand SaveCommand { get; }
    public ICommand SaveAsCommand { get; }
    public ICommand OpenRecentCommand { get; }         // 引数: RecentFileItem
    public ICommand UndoCommand { get; }
    public ICommand RedoCommand { get; }
    public ICommand ReloadDatasetsCommand { get; }
    public ICommand UseSampleCommand { get; }
    public WindowPlacement? InitialPlacement { get; }  // 設定にあった，窓の位置と大きさ
    /// 起動のとき 1 回．設定を読み，言語とデータセットを選び，fileToOpen があれば開く．
    public void Start(string? fileToOpen);
    /// 計画ファイルを開く（未保存の確認はしない）．開けたら真．
    public bool OpenFile(string path);
    /// 窓が前に出たとき．置いてあるデータセットが変わっていたら，読み直す．
    public void OnActivated();
    /// 窓を閉じてよいか（未保存なら聞く）．
    public bool CanClose();
    /// 設定を書く（閉じるとき．placement が null なら，前の値を保つ）．
    public void SaveSettings(WindowPlacement? placement);
}
```

決まり:
- **つなぐ**: `RecipeList` には `(b, r) => Editor.AddMachine(b, r)` と `() => Editor.AddManual()` を渡す．`Editor.RequestManualEdit` は `node => dialogs.EditManual(new ManualEditorViewModel(state, node))`．`Editor.Notice` は `Notice` に写す．
- **言語**（`Start`）: 設定の `Language` が読めればそれ．無ければ `Loc.FromCulture(CultureInfo.CurrentUICulture)`．`SelectedLanguage` を変えたら，`state.Loc.Language` を変え，データセットの一覧の文字を作り直し（選択は保つ），設定を書く．
- **データセット**（`Start`）: `library.List()` を一覧にする（文字は `DatasetLabels.For`）．選ぶのは，設定の `LastDatasetFolder` が使えるならそれ，駄目なら最初の使えるもの，無ければ選ばない．フォルダは，フルパスに直し，大文字・小文字を区別せずに比べる．一覧を作り直すときは，`Datasets` の中身を入れ替えてから，選択を入れる．
- **データセットを選ぶ**（`SelectedDataset` の setter）: null が来たら，何もしない（一覧を作り直す間に，画面の `ComboBox` が null を書いてくるため．選択なしにするのは，裏側の中からだけ）．使えるもので，`library.Load` が読めたら `state.SetDataset` して，設定に覚える．使えないもの・読めなかったものは選ばず（前の選択のまま．`PropertyChanged` は上げる），`Notice` に `notice.dataset.unusable`（その行の文字）．計画・履歴・「未保存」の印は変えない．
- **題**: ファイル名（無ければ `file.untitled`）+（`History.IsDirty` なら `*`）+ ` — Factory Planner`．履歴・ファイル・言語が変わったら作り直す．
- **新規**: 未保存なら聞く（下の「未保存の確認」）→ `History.Reset(Plan.Empty)`，ファイルなし，`Editor.SetView(PlanView.Default)`，`Notice` を空に．
- **開く**: 未保存なら聞く → `dialogs.PickOpenFile()` → `OpenFile`．
- **`OpenFile`**: `PlanFile.Load`．失敗は `dialogs.ShowError` で知らせ，ログに書き，偽を返す（計画・ファイル・印は変えない）: `PlanFileException` は `Error` で `error.open.broken` / `error.open.newer` / `error.open.invalid`（`{0}` はパス）．`IOException`・`UnauthorizedAccessException` は `error.open.io`（パス，例外の `Message`）．成功したら `History.Reset(計画)`，`FilePath` をフルパスに，`Editor.SetView(View)`，最近開いたファイルの先頭に足して設定を書く．
  データセット: ファイルに書いてあるゲーム名（`DatasetGameName`）が空でなければ，同じ `GameName` の使えるデータセットを選ぶ（いま選んでいるものが同じ名前なら，そのまま．無ければ一覧の最初の一致）．見つからなければ，いまの選択のまま，`Notice` に `notice.dataset.fallback`（ファイルの名前，いまのデータの `GameName`）．何も選んでいなければ `notice.dataset.missing`．
- **保存**: ファイルが無ければ「名前を付けて保存」と同じ．`PlanFile.Save(パス, new PlanDocument(state.Plan, ゲーム名, Editor.GetView()))`．ゲーム名は，選んでいるデータの `GameName`．選んでいなければ，開いたファイルに書いてあったもの（新規なら null）．失敗（`IOException`・`UnauthorizedAccessException`）は `error.save.io`（パス，`Message`）で知らせ，ログに書き，何も変えない．成功したら `History.MarkSaved()`，`Notice` に `notice.saved`（ファイル名），最近開いたファイルに足す．
- **名前を付けて保存**: `dialogs.PickSaveFile(いまのファイル名．無ければ file.untitled + ".fplan")`．取り消しなら何もしない．成功したら `FilePath` を新しいパスに．
- **最近開いたファイル**: 未保存なら聞く → `OpenFile`．開けなくて，そのファイルが無いときは，一覧から外して設定を書く．
- **未保存の確認**（新規・開く・最近・閉じる）: `History.IsDirty` が偽なら進む．真なら `dialogs.ConfirmSave(題の名前)`: `Save` → 保存して，成功なら進む．`Discard` → 進む．`Cancel` → やめる．
- **元に戻す・やり直し**: `History.Undo()` / `Redo()`．`CanExecute` は `CanUndo` / `CanRedo`（`History.Changed` で知らせ直す）．
- **データの読み直し**（`ReloadDatasetsCommand`）: `icons.Clear()` → 一覧を作り直す → 前と同じフォルダが使えるなら，読み直して `state.SetDataset`．無くなった・使えなくなったなら，選択なし（`state.SetDataset(null)`）．どちらも，計画・履歴・印は変えない．`Notice` に `notice.reloaded`．
- **`OnActivated`**: `library.Signature()` が，前に見た値（`Start` と読み直しのたびに覚える）と違うときだけ，読み直しと同じことをする．
- **見本**（`UseSampleCommand`）: `library.ExtractSample()`．null なら `dialogs.ShowError(error.sample)`．取り出せたら，一覧を作り直して見本を選ぶ．
- **知らせ**: `state.Refreshed` の理由に `Plan` があれば，`Notice` を空にする．
- **設定**: 言語・最後のデータセット・最近開いたファイルは，変わったときに `settings.Save`．窓は `SaveSettings` で．

- [ ] **Step 1: テストを書く（落ちるのを見る）**

`FakeDialogs`: `IDialogs` の偽物．次に返す値（`NextOpenFile`，`NextSaveFile`，`NextSaveChoice`，`NextManualEdit`）を持ち，呼ばれた記録（`Errors` の一覧，`ConfirmSaveCalls`，`PickOpenCalls`，`PickSaveCalls`，`EditManualCalls`）を残す．

`MainViewModelTests`（置き場所の根は `TempFolder`．データセットは `SampleData.CopyTo(paths.DatasetsRoot, 名前)`．「別の工場」は，写しの `dataset.json` の `見本の工場` を `別の工場` に書き換えたもの．「壊れたもの」は `dataset.json` が `not json` のフォルダ．日本語で始めるため，設定に `"language":"ja"` を書いておく）:

| テスト | 手順 | 期待 |
|---|---|---|
| `Start_NoDatasets_ShowsGuide` | データセットなしで `Start(null)` | `HasNoUsableDataset`・`ShowsGuide` は真．`Datasets` は空．`SelectedDataset` は null．`Title` `無題 — Factory Planner`．`State.HasDataset` 偽．窓は出ない |
| `Start_SelectsLastUsed_WhenUsable` | `A-factory` と `B-factory`．設定の `lastDatasetFolder` が B | B を選んでいる．`State.Dataset.FolderPath` が B |
| `Start_LastUsedMissing_FallsBackToFirstUsable` | 設定の `lastDatasetFolder` が無い場所．`0-bad`（壊れたもの）と `A-factory` | `A-factory` を選んでいる．`ShowError` は呼ばれない |
| `Start_SettingsBroken_UsesDefaults` | `settings.json` が `{ not json` | 例外なし．`ShowError` は呼ばれない．`RecentFiles` は空 |
| `Start_LanguageFromSettings` | 設定が `"language":"en"` | `State.Loc.Language` は English．`SelectedLanguage.Label` `English`．`Title` `Untitled — Factory Planner` |
| `Start_WithFile_OpensIt` | 先に `PlanFile.Save` したファイルを渡す | `FilePath` がそのパス．箱がある |
| `Start_WithMissingFile_ShowsError_StartsEmpty` | 無いパスを渡す | `Errors` が 1 件（`ファイルを開けません` を含む）．計画は空 |
| `SelectDataset_LoadsIt_AndRemembers` | A で始めて，B を選ぶ | `State.Dataset.FolderPath` が B．`settings.json` を読むと `LastDatasetFolder` が B |
| `SelectDataset_Unusable_KeepsCurrent_AndNotices` | A で始めて，`0-bad` の行を選ぶ | `SelectedDataset` は A のまま．`Notice` は `このデータは使えません` で始まる |
| `SelectDataset_KeepsPlanAndDirty` | 箱を足してから B を選ぶ | `State.Plan` は同じインスタンス．`History.IsDirty` 真 |
| `SelectDataset_Null_IsIgnored` | A を選んだ状態で `SelectedDataset = null` | A のまま．`State.HasDataset` 真 |
| `Title_ShowsFileNameAndDirtyMark` | 箱を足す → `a.fplan` に保存 → 箱を足す | `無題* — Factory Planner` → `a.fplan — Factory Planner` → `a.fplan* — Factory Planner` |
| `Save_Untitled_AsksPath_Writes_ClearsDirty` | 箱を足し，`Editor.SetView(new PlanView(120, -40, 0.5))`，`NextSaveFile` を一時フォルダの `a.fplan` にして `SaveCommand` | ファイルができる．`PickSaveCalls` は [`無題.fplan`]．`IsDirty` 偽．`Notice` `保存しました: a.fplan`．`RecentFiles[0].Path` がそのパス．`PlanFile.Load` すると `DatasetGameName` `見本の工場`，`View` (120, −40, 0.5) |
| `Save_Titled_DoesNotAsk` | 保存したあと，箱を足してもう一度 `SaveCommand` | `PickSaveCalls` は 1 件のまま．`IsDirty` 偽 |
| `Save_PickCancelled_KeepsDirty` | `NextSaveFile` が null | ファイルなし．`IsDirty` 真．`FilePath` null |
| `Save_Fails_ShowsError_KeepsDirtyAndPlan` | `NextSaveFile` を，同じ名前のフォルダがある場所にする | `Errors` が 1 件（`保存できません` を含む）．`IsDirty` 真．`State.Plan` は同じインスタンス．`FilePath` null |
| `SaveAs_ChangesFilePath` | `a.fplan` に保存したあと，`NextSaveFile` を `b.fplan` にして `SaveAsCommand` | `FilePath` が `b.fplan`．`PickSaveCalls` の 2 件目は `a.fplan`．両方のファイルがある |
| `Save_KeepsMissingNodes` | 下の JSON を `PlanFile.Deserialize` → `PlanFile.Save` したファイル（文字 T1）を `OpenFile` し，何も変えずに `SaveCommand` | 保存後のファイルの文字が T1 と同じ（データに無い機械・知らない種類の箱・その線・表示位置が，そのまま残る） |
| `Save_NoDataset_KeepsFileGameName` | データセットなし．ゲーム名 `どこかの工場` のファイルを開いて保存 | 保存後の `DatasetGameName` は `どこかの工場` |
| `Open_Dirty_Cancel_KeepsEverything` | 箱を足し，`NextSaveChoice = Cancel` で `OpenCommand` | `PickOpenCalls` は 0．`State.Plan` は同じインスタンス |
| `Open_Dirty_Discard_Opens` | `Discard`，`NextOpenFile` がファイル | 開く．`IsDirty` 偽．`ConfirmSaveCalls` は [`無題`] |
| `Open_Dirty_Save_SavesThenOpens` | `a.fplan` に保存済みで，箱を足す．`Save`，`NextOpenFile` が `b.fplan` | `a.fplan` に足した箱が書かれている．`FilePath` は `b.fplan` |
| `Open_Dirty_SaveFails_DoesNotOpen` | 未保存・無題．`Save`，`NextSaveFile` が null | `PickOpenCalls` は 0 |
| `Open_Broken_ShowsError_KeepsPlanAndDirty`（Theory） | 箱を足したあと `OpenFile`: 中身が `{ not json` → `壊れています`．`{"formatVersion":99,"nodes":[],"links":[]}` → `新しい版`．`{"formatVersion":1,"nodes":5,"links":[]}` → `中身がおかしい` | `OpenFile` は偽．`Errors` が 1 件で，その語とパスを含む．`State.Plan` は同じインスタンス．`IsDirty` 真．`FilePath` は前のまま |
| `Open_PickCancelled_DoesNothing` | `NextOpenFile` が null | 何も変わらない |
| `Open_SelectsDatasetByGameName` | A（見本の工場）と B（別の工場）．A を選んだ状態で，ゲーム名 `別の工場` のファイルを開く | B を選んでいる．`Notice` は空 |
| `Open_SameGameName_KeepsCurrentSelection` | A と `A2-factory`（どちらも見本の工場）．`A2-factory` を選んだ状態で，ゲーム名 `見本の工場` のファイルを開く | `A2-factory` のまま |
| `Open_DatasetNotFound_KeepsCurrent_AndNotices` | A だけ．ゲーム名 `どこかの工場` のファイル | A のまま．`Notice` `計画のデータ「どこかの工場」が無いので，「見本の工場」で開きました．` |
| `Open_DatasetNotFound_NoneSelected_Notices` | データセットなし | `Notice` `計画のデータ「どこかの工場」がありません．` |
| `Open_RestoresView_AndResetsHistory` | 表示位置 (120, −40, 0.5) のファイル | `Editor.ViewportLocation` (120, −40)，`ViewportZoom` 0.5．`History.CanUndo` 偽 |
| `Open_AddsToRecentFiles_NewestFirst_NoDuplicates` | a，b，a の順に開く | `RecentFiles` のパスは [a, b]．`HasRecentFiles` 真．`settings.json` にも同じ順 |
| `OpenRecent_MissingFile_ShowsError_AndRemovesIt` | a を開いたあと，a を消して，別のファイル b を開き，`OpenRecentCommand`（a） | `Errors` が 1 件．`RecentFiles` に a が無い．計画は b のまま |
| `New_Dirty_Cancel_KeepsPlan` | `Cancel` | 計画はそのまま |
| `New_ResetsPlanFileAndView` | ファイルを開いたあと `NewCommand` | 箱なし．`FilePath` null．`Title` `無題 — Factory Planner`．表示位置 (0, 0)・倍率 1．`IsDirty`・`CanUndo` は偽 |
| `UndoRedo_Commands_FollowHistory` | 箱を足す → `UndoCommand` → `RedoCommand` | 最初は `UndoCommand.CanExecute` 偽．足すと真（`CanExecuteChanged` が上がる）．戻すと箱 0・`RedoCommand.CanExecute` 真．やり直すと箱 1 |
| `Reload_KeepsPlanHistoryAndDirty_ReselectsSameDataset_ClearsIcons`（`Sta.Run` の中．絵を読むため） | A を選び，箱を 2 つ足す．`icons.Get(A の絵)` で 1 つ覚えさせる．A の `dataset.json` の `見本の炉` を `見本の大きな炉` に書き換えて `ReloadDatasetsCommand` | `State.Plan` は同じインスタンス．`IsDirty`・`CanUndo` は真．`SelectedDataset.Choice.FolderPath` は A．`State.BuildingName("SampleSmelter")` は `見本の大きな炉`．`icons.Count` は 0．`Notice` `データを読み直しました．` |
| `Reload_DatasetGone_SelectsNone_KeepsPlan` | A を選び，箱を足す．A のフォルダを消して読み直す | `SelectedDataset` null．`State.HasDataset` 偽．箱は残る（`Editor.Nodes[0].IsMissing` 真）．`HasNoUsableDataset` 真だが `ShowsGuide` は偽（箱があるため） |
| `OnActivated_ReloadsOnlyWhenSomethingChanged` | `OnActivated()` → A の `dataset.json` の更新時刻を 1 分先にして `OnActivated()` | 1 回目: `State.Dataset` は同じインスタンス．2 回目: 別のインスタンス |
| `UseSample_ExtractsAndSelects` | データセットなしで `UseSampleCommand` | `Datasets` は 1 件で，文字に `［見本］` を含む．それを選んでいる．`HasNoUsableDataset` 偽．`State.HasDataset` 真 |
| `UseSample_Failure_ShowsError` | `paths.SampleRoot` の場所にファイルを置いてから実行 | `Errors` が 1 件（`見本のデータを取り出せません` を含む） |
| `Language_Change_UpdatesLabelsTitleAndSettings` | `SelectedLanguage` を English に | `Title` `Untitled — Factory Planner`．データセットの文字が `見本の工場 (mods: 1` で始まる．選択は同じフォルダ．`settings.json` の `Language` は `en` |
| `Notice_FromEditor_IsShown_ThenClearedOnPlanChange` | 編集面で，出口から出口へ線を引く → 箱を足す | `Notice` `出口から入口へつないでください．` → `""` |
| `ManualEdit_GoesThroughDialogs` | `NextManualEdit` を入れて `RecipeList.AddManualCommand` | `EditManualCalls` が 1 件（渡された裏側の `Title` は `手入力`）．手入力の箱が足される |
| `AddFromRecipeList_AddsMachineNode` | `RecipeList.AddCommand`（1 行目） | 計画に炉の箱が 1 つ |
| `CanClose_Clean_IsTrue_WithoutAsking` | 変更なし | 真．`ConfirmSaveCalls` は 0 |
| `CanClose_Dirty_Cancel_IsFalse` / `_Discard_IsTrue` / `_SaveFails_IsFalse`（Theory でよい） | | 偽 / 真 / 偽 |
| `SaveSettings_WritesPlacement_AndNextStartReadsIt` | `SaveSettings(new WindowPlacement(10, 20, 1200, 800, false))` → 同じ根で新しく作って `Start` | 新しいほうの `InitialPlacement` が同じ値 |
| `SaveSettings_NullPlacement_KeepsPrevious` | 上のあと `SaveSettings(null)` | 設定の窓は前の値のまま |

`Save_KeepsMissingNodes` の JSON:

```json
{"formatVersion":1,"dataset":{"gameName":"見本の工場"},"view":{"x":120,"y":-40,"zoom":0.5},"nodes":[{"id":"n1","kind":"machine","building":"Nope","recipe":"NopeRecipe","count":3,"x":0,"y":0},{"id":"n2","kind":"group","x":40,"y":60,"label":"まとめ"},{"id":"n3","kind":"machine","building":"SampleCaster","recipe":"SampleCastPlate","count":1,"x":300,"y":0}],"links":[{"from":{"node":"n1","product":"Sample_Melt"},"to":{"node":"n3","product":"Sample_Melt"}}]}
```

- [ ] **Step 2: 実装して，通るのを見る**

- [ ] **Step 3: 壊して確かめる（最初から通ったものがあれば，2 か所まで）**

候補: 保存の失敗のあとに `MarkSaved` を呼ぶと `Save_Fails_…` が落ちる．読み直しで `History.Reset` すると `Reload_Keeps…` が落ちる．

- [ ] **Step 4: コミット**

Commit: `feat(app): 開く・保存・データの切り替え・設定をまとめる，全体の裏側を足す`

---

### Task 13: 見た目の土台と，編集面の画面（重）

**Files:**
- Create: `src/YuukaDev.FactoryPlanner.App/Themes/Colors.xaml`，`Themes/Controls.xaml`，`Views/IconConverter.cs`，`Views/TextBoxCommit.cs`，`Views/EditorView.xaml`，`Views/EditorView.xaml.cs`
- Test: `tests/YuukaDev.FactoryPlanner.App.Tests/ViewHost.cs`，`RepositoryPaths.cs`（補助），`Views/ThemeTests.cs`，`Views/IconConverterTests.cs`，`Views/TextBoxCommitTests.cs`，`Views/EditorViewTests.cs`

**Interfaces:**
- Consumes: Task 6〜8 の裏側（`EditorViewModel`，`NodeViewModel`，`PortViewModel`，`LinkViewModel`，`PendingLinkViewModel`，`CandidatesViewModel`，`CandidateItem`，`NodePlacement` の定数），`IconCache.Shared`（Task 5），`TextExtension`（Task 2），`RecipeItemView`（Task 3）．
- Produces:
  - `EditorView`（`UserControl`．`DataContext` は `EditorViewModel`）．
  - `Themes/Colors.xaml` と `Themes/Controls.xaml` の資源の鍵（下の表．Task 14 が使う）．
  - `IconConverter`（`IValueConverter`．絵のファイルの場所 → `IconCache.Shared.Get` の結果．文字列でなければ null）．
  - `TextBoxCommit`（添付プロパティ）:

```csharp
namespace YuukaDev.FactoryPlanner.App.Views;

/// TextBox を「Enter で確定，Esc で取り消し」にする．
public static class TextBoxCommit
{
    public static readonly DependencyProperty CommitCommandProperty;      // ICommand．Enter と，フォーカスが外れたときに実行
    public static readonly DependencyProperty RevertCommandProperty;      // ICommand．Esc で実行
    public static readonly DependencyProperty SelectAllOnFocusProperty;   // bool．フォーカスが入ったら全部を選ぶ
    // それぞれの Get… / Set…
}
```

  - テストの補助:

```csharp
/// 画面の外の窓（Left = -32000，ShowActivated = false，ShowInTaskbar = false）に部品を載せて出す．Sta.Run の中で使う．
internal sealed class ViewHost : IDisposable
{
    public ViewHost(FrameworkElement content, double width = 1100, double height = 640);
    public Window Window { get; }
    /// たまっている結び付け・配置・描画を，全部済ませる（ApplicationIdle まで回す）．
    public void Flush();
    public void Dispose();   // 窓を閉じる
}

internal static class RepositoryPaths
{
    public static string Root { get; }         // テストの出力から上へたどって，FactoryPlanner.slnx のあるフォルダ
    public static string AppSource { get; }    // <Root>\src\YuukaDev.FactoryPlanner.App
}
```

**資源の決まり:**
- `Controls.xaml` が `Colors.xaml` を取り込む．各 View と窓は，自分の `Resources` に `Themes/Controls.xaml` を取り込む（`<ResourceDictionary Source="/FactoryPlanner;component/Themes/Controls.xaml" />`．アセンブリ名は `FactoryPlanner`）．`Application` の資源には頼らない（テストは `Application` を作らないため）．
- 画面のテストは，`new PlannerState(Loc.Instance)` で裏側を作り，始めに `Loc.Instance.Language = Japanese` にして，終わりに Japanese へ戻す（`{l:Text …}` が `Loc.Instance` を見るため．`Loc.Instance` を書き換えるのは `Sta.Run` の中だけ）．

`Colors.xaml` の鍵（`SolidColorBrush`．どれも `Freeze`）:

| 鍵 | 値 | 使う所 |
|---|---|---|
| `BgBrush` | `#15181c` | 窓の地 |
| `PanelBrush` | `#1e2329` | 左右の欄 |
| `BarBrush` | `#1a1e24` | 上の帯，下の知らせ |
| `CardBrush` | `#272d35` | 箱，ボタン |
| `Card2Brush` | `#313842` | 箱の上の段 |
| `ManualCardBrush` | `#222830` | 手入力の箱 |
| `PopupBrush` | `#20262d` | 候補，メニュー，ツールチップ |
| `FieldBrush` | `#14171b` | 入力欄，台数の欄 |
| `LineBrush` | `#3b434e` | 枠線，絵が無いときの四角 |
| `TextBrush` | `#e8ebef` | 文字 |
| `MutedBrush` | `#98a2b0` | 控えめな文字 |
| `AccentBrush` | `#5aa9e6` | 選択，「外から」，候補の枠 |
| `WarnBrush` | `#ff7a6b` | 不足 |
| `OkBrush` | `#62d394` | 余り |
| `DumpBrush` | `#d2b55b` | 捨てる，余力 |
| `OnAccentBrush` | `#0d1116` | 色の付いた地の上の文字 |
| `CanvasBrush` | `#171b20` | 編集面の地，つながっていない丸の中 |
| `CanvasDotBrush` | `#2a313a` | 編集面の点 |
| `WireBrush` | `#7f8a99` | 線 |
| `DotBrush` | `#8b95a3` | 丸の縁，つながっている丸の中 |
| `WireLabelBrush` | `#0f1215` | 線の上の文字の地 |
| `WireLabelEdgeBrush` | `#56606d` | その縁 |
| `WarnSoftBrush` / `WarnEdgeBrush` | `#29ff7a6b` / `#80ff7a6b` | 不足の札の地 / 縁 |
| `OkSoftBrush` / `OkEdgeBrush` | `#2162d394` / `#6662d394` | 余りの札 |
| `AccentSoftBrush` / `AccentEdgeBrush` | `#215aa9e6` / `#665aa9e6` | 「外から」の札 |
| `DumpSoftBrush` / `DumpEdgeBrush` | `#21d2b55b` / `#66d2b55b` | 余力の札 |

`Controls.xaml` の鍵:

| 鍵 | 中身 |
|---|---|
| `AppFont`（`FontFamily`） | `Noto Sans JP, Meiryo UI`．基本の大きさは 13 |
| `IconConverter` | `IconConverter` の 1 つ |
| `IconBox`（`ContentControl` の `Style`） | `Content` に絵の場所を入れる．絵があれば絵（`Uniform`），無ければ `LineBrush` の角丸の四角．大きさは使う側が決める．フォーカスを取らない |
| `BarButton`（`Button`） | 角丸 6，縁 `LineBrush`，地 `CardBrush`，12 px，余白 3 × 10．押せないときは文字を `MutedBrush` |
| `RowButton`（`Button`） | 一覧の 1 行．ふだんは地なし，マウスが乗ると 地 `CardBrush`・縁 `LineBrush`・角丸 8．中身は左寄せ |
| `Badge`（`Border`） | 角丸 9，高さ 16，左右の余白 6，10.5 px |
| 型に付く既定の `Style` | `TextBox`（地 `FieldBrush`，縁 `LineBrush`，角丸 6，文字 `TextBrush`，選択の色 `AccentBrush`），`CheckBox`，`ComboBox` と `ComboBoxItem`（押せない項目は `MutedBrush`），`Menu`・`MenuItem`・`Separator`，`ToolTip`，`ScrollBar`（細く，暗く） |

**`EditorView` の作り:**

```
Grid
├ nodify:NodifyEditor x:Name="Editor"      箱・線・引いている線
├ TextBlock（editor.empty）                 箱が 1 つも無いときだけ．まん中．マウスに反応しない
└ Canvas x:Name="Overlay"                   地なし（空いた所はマウスを通す）
   └ Border x:Name="CandidatesPanel"       候補．幅 238．Candidates.IsOpen のときだけ見える
```

- `NodifyEditor` の結び付け: `ItemsSource="{Binding Nodes}"`，`Connections="{Binding Links}"`，`SelectedItems="{Binding SelectedNodes}"`，`SelectedConnections="{Binding SelectedLinks}"`，`PendingConnection="{Binding Pending}"`，`ViewportLocation` と `ViewportZoom` は `Mode=TwoWay`，`ItemsDragCompletedCommand="{Binding DragCompletedCommand}"`，`RemoveConnectionCommand="{Binding RemoveLinkCommand}"`，`DisconnectConnectorCommand="{Binding DisconnectPortCommand}"`．`MinViewportZoom="0.25"`，`MaxViewportZoom="2"`，`GridCellSize="20"`．`ViewportUpdated` で `ViewportSize` を裏側へ写す（最初の配置のあとにも 1 回写す）．
- 箱の位置: `ItemContainerStyle` に `<Setter Property="Location" Value="{Binding Location}" />`．選んだ箱の枠は `SelectedBrush` を `AccentBrush` に．
- 地: `CanvasBrush` の上に，20 px 間隔の点（`CanvasDotBrush`）．点は `DrawingBrush`（`TileMode="Tile"`，`ViewportUnits="Absolute"`，`Viewport="0 0 20 20"`）にして，その `Transform` を `Editor.ViewportTransform` に結び付ける（移動と拡大縮小に付いてくる）．
- 丸: `nodify:Connector`．`Anchor="{Binding Anchor, Mode=OneWayToSource}"`，`IsConnected="{Binding IsConnected}"`．見た目は 11 px の丸（縁 2 px `DotBrush`．中は，つながっていれば `DotBrush`，いなければ `CanvasBrush`．不足の入口は縁も中も `WarnBrush`）．**テンプレートの中の丸に `x:Name="PART_Connector"` を付ける**（Nodify は，この名前の部品のまん中を線の端にする）．丸のまん中が，箱の左右の縁の上に来るように置く（入口は左へ，出口は右へはみ出す）．`CanConnect` が偽の口（量が決まっていない出口，データに無い箱の口）は，丸を `IsEnabled="False"` にして薄く出す．
- 線: `nodify:Connection`．`Source="{Binding Source.Anchor}"`，`Target="{Binding Target.Anchor}"`，`Text="{Binding Label}"`，`nodify:BaseConnection.IsSelectable="True"`．太さ 2，色 `WireBrush`，矢じりなし（`ArrowSize="0,0"`）．文字は 11 px・`TextBrush`，地 `WireLabelBrush`（`TextBackground`，`TextCornerRadius`，`TextPadding`）．`IsDisposal` なら 色 `DumpBrush`・点線（`StrokeDashArray="5 4"`）．`IsInactive` なら不透明度 0.45．選んだ線（`nodify:BaseConnection.IsSelected`）は `AccentBrush`．
- 引いている線: `nodify:PendingConnection`．`StartedCommand="{Binding StartedCommand}"`，`CompletedCommand="{Binding CompletedCommand}"`，`AllowOnlyConnectors="True"`．色 `AccentBrush`．
- 箱（幅 226．`NodePlacement` の定数と同じ寸法にする）:
  - 上の段（高さ 46，地 `Card2Brush`，下に 1 px の線）: 絵 34 px，名前（13 px・太字）と 要約（10.5 px・`MutedBrush`）．どちらも 1 行で，はみ出したら `…`．ツールチップに `Detail`．右に 台数の欄（`×` と，幅 44 の `TextBox`．`HasCount` のときだけ）．手入力の箱は，台数の代わりに鉛筆のボタン（`✎`．`EditCommand`．ツールチップ `node.manual.edit`）．
  - 台数の欄: `Text="{Binding CountText, UpdateSourceTrigger=PropertyChanged}"`，`IsEnabled="{Binding IsCountEditable}"`，`TextBoxCommit.CommitCommand="{Binding CommitCountCommand}"`，`TextBoxCommit.RevertCommand="{Binding RevertCountCommand}"`，`TextBoxCommit.SelectAllOnFocus="True"`．ツールチップは `node.count`．
  - 口の行（高さ 26．口の部分の上下の余白は 5 ずつで，箱の縁の 1 px × 2 と合わせて `PortsPadding` の 12 になる）: 入口は 左から 丸・絵 20 px・名前・量（太字）・札．出口は 右から 丸・絵・名前・量・札．名前は，はみ出したら `…`．
  - 札（`Badge`）: 不足は `Warn…`，「外から」は `Accent…`，余力は `Dump…`，余りは `Ok…`．文字は `BadgeText`．
  - 「あと k 台」（`HasHint` のときだけ．高さ 20，10.5 px，`WarnBrush`）: その入口の行のすぐ下に `Hint`．
  - 手入力の箱: 縁を破線，地を `ManualCardBrush` に．データに無い箱（`IsMissing`）: 要約の所に `node.missing`，口の部分を不透明度 0.55 に．幻の口（`IsPhantom`）は名前を `MutedBrush` に．
  - 角丸 9，縁 1 px `LineBrush`，影．
- 候補（`CandidatesPanel`）: 地 `PopupBrush`，縁 1 px `AccentBrush`，角丸 9，影，余白 8．上に 絵 18 px と `Title`．行（`RowButton`．`ChooseCommand`，引数はその行）: 絵 34 px，`Title`（12.5 px・太字）と 右に `CountText`，その下に 入出力の絵 18 px（`Inputs` `→` `Outputs`），その下に `PerMachineText`（11 px・`MutedBrush`）．手入力の行（`IsManual`）は，絵の列なしで `Title` と `Detail`．未解放の行（`IsLocked`）は `left.locked` を添える．下に `Hint` と `HiddenText`（11 px・`MutedBrush`．空なら出さない）．行が多いときは，欄の中で縦にスクロールする（欄の高さは 340 まで）．
- 候補の場所（コードビハインド．`Candidates.IsOpen` が真になったときに決める）: 画面の上の点 p =（`Candidates.Anchor` − `ViewportLocation`）× `ViewportZoom`．入口なら 左 = p.X − 16，出口なら 左 = p.X − 欄の幅 + 16．上 = p.Y + 14．そのあと，欄の全体が `EditorView` の中に収まるように，左と上を寄せる．
- マウスとキー（コードビハインド）:
  - `EditorView` の中を押したとき（`PreviewMouseDown`）: 候補が開いていて，押した所が候補の欄の外なら，候補を閉じる（押した操作そのものは止めない）．押した所が `TextBox` の中でなく，キーボードのフォーカスが `EditorView` の外にあれば，`Editor` にフォーカスを移す（左の検索欄にフォーカスが残って，`Delete` が効かないのを防ぐ）．
  - `EditorView` の `InputBindings`: `Delete` → `DeleteSelectionCommand`．`Esc` → 候補を閉じる．
- `TextBoxCommit` の動き: `Enter` → 結び付けを確定（`UpdateSource`）→ `CommitCommand` → フォーカスを，上へたどって最初に見つかったフォーカスできる部品へ移す．`Esc` → `RevertCommand` → 同じくフォーカスを移す．フォーカスが外れたとき → `CommitCommand`（`Esc` で取り消したあとは実行しない）．どちらのキーも，処理したら `Handled` にする．

- [ ] **Step 1: テストを書く（落ちるのを見る）**

`ThemeTests`:

| テスト | 確かめること |
|---|---|
| `Colors_AreOnlyInColorsXaml` | `RepositoryPaths.AppSource` の下の `*.xaml`（`Themes\Colors.xaml` を除く）に，`#` + 16 進 6 桁か 8 桁の色が無い（コメントは除く） |
| `Xaml_HasNoHardCodedJapanese` | 同じ `*.xaml` の，コメントを除いた部分に，ひらがな・カタカナ・漢字が無い（`日本語` だけは許す） |
| `Controls_LoadsWithoutApplication`（`Sta.Run`） | `Controls.xaml` を読み込めて，上の 2 つの表の鍵が全部ある |

`IconConverterTests`（`Sta.Run`）: 見本の絵の場所 → `ImageSource`（null でない）．無いファイル・null・文字列でない値 → null．例外を出さない．

`TextBoxCommitTests`（`Sta.Run`．`ViewHost` に `TextBox` を載せ，`RaiseEvent` で `KeyDown` を起こす）:

| テスト | 手順 | 期待 |
|---|---|---|
| `Enter_UpdatesSource_ThenRunsCommit` | 文字を `5` にして `Enter` | 結び付けた値が `5` になってから，`CommitCommand` が 1 回．`Handled` |
| `Escape_RunsRevert_NotCommit` | `Esc` | `RevertCommand` が 1 回，`CommitCommand` は 0 回 |
| `LostFocus_RunsCommit` | `LostFocus` を起こす | `CommitCommand` が 1 回 |
| `NoCommands_DoesNothing` | 添付プロパティなしで `Enter` | 例外なし．`Handled` でない |

`EditorViewTests`（`Sta.Run`．見本のデータ，日本語．`ViewHost` は 1100 × 640．計画 P は Task 10 と同じで，箱を (20, 80) 手入力，(260, 40) 炉，(540, 40) 鋳型，(540, 340) 排気口 に置く）:

| テスト | 手順 | 期待 |
|---|---|---|
| `PlanP_Renders_WithoutBindingErrors` | P を出して `Flush` | `BindingErrorWatch.Messages` は空．`ItemContainer` が 4 つ．`WindowShot.Save(view, "editor-plan-p")` のファイルが 0 バイトより大きい |
| `NodeSize_MatchesTheEstimate` | P | どの箱の入れ物も，`ActualWidth` は 226 ± 2，`ActualHeight` は その箱の `EstimatedSize.Height` ± 6（足す場所の計算が，見た目の大きさと合っていること） |
| `Anchors_SitOnTheNodeEdges` | P | つながっている入口の `Anchor.X` は 箱の `Location.X` ± 4．出口は `Location.X + 226` ± 4．`Anchor.Y` は 箱の `Location.Y + 46` より下で，箱の下端より上 |
| `ViewportSize_IsMirrored` | 出して `Flush` | `editor.ViewportSize` の幅と高さが 0 より大きい |
| `ViewportBinding_IsTwoWay` | `editor.SetView(new PlanView(100, 50, 0.5))` → `Flush` | `Editor.ViewportLocation` は (100, 50)，`ViewportZoom` は 0.5．`Editor.ViewportZoom = 1` にすると，裏側も 1 |
| `ZoomLimits_AreSet` | — | `Editor.MinViewportZoom` 0.25，`MaxViewportZoom` 2，`GridCellSize` 20 |
| `EmptyPlan_ShowsHint_UntilANodeIsAdded` | 箱なし → 箱を足す | `左の一覧から選ぶと，ここに箱が足されます．` の `TextBlock` が 見える → 見えない |
| `MissingNode_ShowsNotice_AndLocksCount` | データに無い機械 `Nope` × 3 | 箱の中に `このデータに無い` の `TextBlock`．台数の `TextBox` は `IsEnabled` 偽で，文字は `3` |
| `ManualNode_HasEditButton_NoCount` | 手入力の箱 | 鉛筆のボタンがあり，`Command` が `EditCommand`．台数の `TextBox` は無い |
| `Badges_AndHint_AreShown` | P | 文字 `不足 −18`，`不足 −12`，`外から`，`余力 21`，`余り +48`，`見本の炉をあと 1 台で足りる` の `TextBlock` が，それぞれ見える |
| `UnknownQuantityPort_IsDisabled` | かくはん機 × 1 | かたまりの出口の丸は `IsEnabled` 偽．量の文字は `?` |
| `Candidates_ShowWhenOpen_ListItems_AndHideWhenClosed` | 鋳型 × 2 を (400, 200) に．`editor.Candidates.Open(溶湯の入口)` → `Flush` | `CandidatesPanel` が見える．中に `見本の溶湯 を作るレシピ`，`見本の炉`，`× 2`，`手入力の箱で入れる` の文字．`WindowShot.Save(view, "editor-candidates")`．`Close()` → `Flush` で見えなくなる |
| `Candidates_ArePlacedNearThePort` | 出して `Flush` したあとで，つながっていない溶湯の入口の `Anchor` を (500, 300) にして開く（表示位置 (0, 0)，倍率 1） | `Canvas.GetLeft(CandidatesPanel)` は 484，`Canvas.GetTop` は 314 |
| `Candidates_StayInsideTheView` | `Anchor` を (1090, 630) にして開く | 欄の右端 ≤ 1100，下端 ≤ 640，左 ≥ 0，上 ≥ 0 |
| `KeyBindings_AreRegistered` | — | `EditorView.InputBindings` に `Delete`（`DeleteSelectionCommand`）と `Escape` がある |
| `English_ShowsEnglishTexts` | `Loc.Instance.Language = English` → `Flush` | `Sample smelter` と `external` の文字がある．`見本の炉` は無い．`WindowShot.Save(view, "editor-plan-p-en")`．終わりに Japanese へ戻す |

- [ ] **Step 2: 実装して，通るのを見る**

- [ ] **Step 3: 絵を見て直す**

`%TEMP%\FactoryPlannerTests\shots\editor-plan-p.png`，`editor-candidates.png`，`editor-plan-p-en.png` を開いて，見本（`docs/superpowers/specs/assets/2026-12-27-editor-mockup.html`）と見比べる．確かめること: 文字が切れていない・重なっていない，丸が箱の縁の上にある，線が丸のまん中から出ている，線の上の文字が読める，札の色が種類ごとに違う，捨てる線が点線，候補が箱の上に重なって出ている．違っていたら直して，撮り直す．報告に，3 枚の場所と，見て直した点を書く．

- [ ] **Step 4: コミット**

Commit: `feat(app): 色と部品の見た目，編集面の画面を足す`

---

### Task 14: 枠・左右の欄・手入力の窓・起動（重）

**Files:**
- Create: `src/YuukaDev.FactoryPlanner.App/Views/RecipeListView.xaml(.cs)`，`Views/BalanceView.xaml(.cs)`，`Views/EmptyStateView.xaml(.cs)`，`Views/ManualEditorWindow.xaml(.cs)`，`Shell/WindowsDialogs.cs`
- Modify: `MainWindow.xaml`，`MainWindow.xaml.cs`，`App.xaml.cs`
- Test: `tests/YuukaDev.FactoryPlanner.App.Tests/Views/RecipeListViewTests.cs`，`Views/BalanceViewTests.cs`，`Views/ManualEditorWindowTests.cs`，`MainWindowTests.cs`（作り直す）

**Interfaces:**
- Consumes: Task 12 の `MainViewModel`，`IDialogs`，`SaveChoice`．Task 9〜11 の裏側．Task 13 の資源と `EditorView`．Task 4 の `AppPaths.Default`，`AppLog`，`SettingsStore`，`WindowPlacement`．Task 5 の `DatasetLibrary`，`IconCache.Shared`．
- Produces:
  - `MainWindow`: コンストラクタは `internal MainWindow(MainViewModel viewModel)` の 1 つ（引数なしのものは消す）．`internal void ApplyPlacement(WindowPlacement? saved, Rect screen)`，`internal WindowPlacement CurrentPlacement()`．
  - `ManualEditorWindow`: `internal ManualEditorWindow(ManualEditorViewModel viewModel)`．「決定」で `DialogResult = true`．
  - `WindowsDialogs(Func<Window?> owner, Loc loc) : IDialogs`．
  - `RecipeListView`（`DataContext` は `RecipeListViewModel`），`BalanceView`（`BalanceViewModel`），`EmptyStateView`（`MainViewModel`）．

**窓の作り（`MainWindow`）:**

```
Grid（行: 上の帯 / 本体 / 知らせ）
├ 上の帯（地 BarBrush，下に線）
│   [ファイル ▾] [↶ 元に戻す] [↷ やり直し]   （空き）   データ [一覧 ▾] [⟳]   単位 月あたり   [日本語 ▾]
├ 本体（列: 252 / * / 266）
│   RecipeListView │ EditorView + EmptyStateView（ShowsGuide のときだけ，上に重ねる） │ BalanceView
└ 知らせ（高さ 24，地 BarBrush，上に線，12 px・MutedBrush）: Notice
```

- 題は `Title` に結び付ける．最初の大きさは 1400 × 860，最小は 900 × 560．
- 上の帯の文字: `menu.file` + ` ▾`，`↶ ` + `bar.undo`，`↷ ` + `bar.redo`，`bar.dataset`，`bar.unit`，`bar.perMonth`．言語の一覧のツールチップは `bar.language`．
- 「ファイル」は `Menu`: `menu.new`（`Ctrl+N`），`menu.open`（`Ctrl+O`），`menu.save`（`Ctrl+S`），`menu.saveAs`（`Ctrl+Shift+S`），区切り，`menu.recent`（中身は `RecentFiles`．`Label` を出し，ツールチップに `Path`．`OpenRecentCommand`，引数はその項目．`HasRecentFiles` が偽なら押せない）．
- データの一覧は `ComboBox`: `ItemsSource="{Binding Datasets}"`，`SelectedItem="{Binding SelectedDataset}"`，出す文字は `Label`．使えない項目（`Choice.IsUsable` が偽）は押せない（`ItemContainerStyle` で `IsEnabled`）．幅は 220〜360．`⟳` は `ReloadDatasetsCommand`（ツールチップ `bar.reload`）．
- 選択が受け付けられなかったとき（裏側の `SelectedDataset` が，`ComboBox` の選択と違うまま）は，`SelectionChanged` のあと `Dispatcher.BeginInvoke` で，`ComboBox` の選択を裏側の値に戻す．
- 言語の一覧は `ComboBox`: `Languages` / `SelectedLanguage`，出す文字は `Label`．
- 窓の `InputBindings`: `Ctrl+Z` → `UndoCommand`，`Ctrl+Y` と `Ctrl+Shift+Z` → `RedoCommand`，`Ctrl+S` → `SaveCommand`，`Ctrl+Shift+S` → `SaveAsCommand`，`Ctrl+O` → `OpenCommand`，`Ctrl+N` → `NewCommand`．
- `OnActivated` で `viewModel.OnActivated()`．`Closing` で，`viewModel.CanClose()` が偽なら閉じるのをやめ，真なら `viewModel.SaveSettings(CurrentPlacement())`．
- `ApplyPlacement(saved, screen)`: `saved?.FitTo(screen)` が null でなければ，`WindowStartupLocation = Manual` にして，左・上・幅・高さを入れ，`IsMaximized` なら最大化する．null なら `CenterScreen` のまま．
- `CurrentPlacement()`: 位置と大きさは `RestoreBounds`（空のときは `Left`・`Top`・`Width`・`Height`）．`IsMaximized` は `WindowState == Maximized`．

**左（`RecipeListView`）:** 上から，検索の欄（`SearchText`，`UpdateSourceTrigger=PropertyChanged`．空のとき，薄く `left.search`），`left.unlockedOnly` のチェック（`UnlockedOnly`），`left.addManual` のボタン（`AddManualCommand`），行の一覧，`left.hint`（11 px・`MutedBrush`）．行（`RowButton`．`AddCommand`，引数はその行．ツールチップに `Detail`）: 建物の絵 34 px，`Title`（12.5 px・太字．未解放なら `left.locked` を添える），入出力の絵 18 px（`Inputs` `→` `Outputs`），`Detail`（11 px・`MutedBrush`．折り返す）．行が無いときは `left.empty`．一覧は仮想化する（`VirtualizingStackPanel`，`VirtualizingPanel.ScrollUnit="Pixel"`．行が 1000 あっても，検索が引っかからないように）．

**右（`BalanceView`）:** `right.title` と `right.subtitle`．欄ごとに，題（11 px・`MutedBrush`，下に線）と行（高さ 25: 絵 20 px，`Name`，`Note`（10.5 px・`MutedBrush`），`Value`（太字．色は 不足 `WarnBrush`，外から要る `AccentBrush`，余る・できる `OkBrush`，捨てる `DumpBrush`））．その下に，線を引いて合計の 4 行（`right.machines` / `Machines`，`right.workers` / `Workers`，`right.power.consumed` / `PowerConsumed`，`right.power.generated` / `PowerGenerated`）．`IsEmpty` のときは，欄の代わりに `right.empty`（合計は出したまま）．縦にスクロールできる．

**案内（`EmptyStateView`）:** まん中に `empty.title`（16 px），`empty.body`（改行のまま），ボタン 2 つ（`empty.sample` → `UseSampleCommand`，`bar.reload` → `ReloadDatasetsCommand`）．地は `CanvasBrush`（下の編集面を隠す）．

**手入力の窓（`ManualEditorWindow`）:** 題は `manual.window`．560 × 620，持ち主のまん中（`CenterOwner`），タスクバーに出さない．上から: `manual.title` と題の欄（`Title`）．`manual.inputs` の行の一覧，`manual.outputs` の行の一覧（行: 絵 20 px，`Name`，量の欄（`AmountText`，`UpdateSourceTrigger=PropertyChanged`．`IsValid` が偽なら縁を `WarnBrush` に），`manual.perMonth`，`manual.remove` のボタン（`RemoveCommand`，引数はその行）．行が無ければ `manual.noRows`）．`manual.search` の欄（`SearchText`）と，製品の一覧（行: 絵，`Name`，`manual.addInput` と `manual.addOutput` のボタン（引数はその製品）．仮想化する．無ければ `manual.noProducts`）．下に，`CanAccept` が偽のときだけ `manual.invalid`（`WarnBrush`），右下に `manual.ok`（`IsDefault`．`CanAccept` が偽なら押せない）と `manual.cancel`（`IsCancel`）．

**`WindowsDialogs`:**
- `PickOpenFile`: `OpenFileDialog`（`Filter` は `file.filter`）．`PickSaveFile`: `SaveFileDialog`（同じ `Filter`，`DefaultExt` は `PlanFile.Extension`，`AddExtension`，`FileName` は引数）．どちらも，選ばれたらフルパス，取り消しなら null．
- `ConfirmSave`: `MessageBox`（`confirm.save`，題は `app.title`，はい・いいえ・キャンセル）→ `Save` / `Discard` / `Cancel`（閉じるボタンは `Cancel`）．
- `ShowError`: `MessageBox`（題は `app.title`，警告の印）．
- `EditManual`: `new ManualEditorWindow(editor) { Owner = owner() }.ShowDialog()` が真なら `editor.Result()`，ほかは null．
- どれも，`owner()` が null なら，持ち主なしで出す．
- 窓を出すので，自動のテストは書かない（最後に，作者が手で確かめる）．

**起動（`App.xaml.cs`）:** `OnStartup` で，`AppPaths.Default` → `AppLog` → `SettingsStore` → `DatasetLibrary` → `new PlannerState(Loc.Instance)` → `new WindowsDialogs(() => MainWindow, Loc.Instance)` → `new MainViewModel(state, library, settings, IconCache.Shared, log, dialogs)` → `Start(最初の引数．無ければ null)` → `new MainWindow(viewModel)` → `ApplyPlacement(viewModel.InitialPlacement, 全部のモニターを合わせた四角（SystemParameters.VirtualScreen…）)` → `MainWindow = window` → `Show()`．`DispatcherUnhandledException`: ログに書き（`log.Error`），`error.fatal`（`log.CurrentFile`）を `MessageBox` で出して，`Shutdown(1)`（`Handled = true`）．起動の途中の例外も，同じ扱いにする．

- [ ] **Step 1: テストを書く（落ちるのを見る）**

どれも `Sta.Run` の中．裏側は，一時フォルダの根で本物を組む（`AppPaths(根)`，`AppLog`，`SettingsStore`，`DatasetLibrary`，`PlannerState(Loc.Instance)`，Task 12 の `FakeDialogs`，`IconCache.Shared`）．設定に `"language":"ja"` を書いておく．データセットは `SampleData.CopyTo(paths.DatasetsRoot, "A-factory")`．窓は，`Left = -32000`・`ShowActivated = false`・`ShowInTaskbar = false` にしてから `Show()` し，終わりに（未保存の確認が出ないよう，計画を保存済みにするか `FakeDialogs` を `Discard` にして）閉じる．

`MainWindowTests`（Task 1 の `Window_CanBeCreated` は，この形に直す．`Sample_IsEmbedded` はそのまま）:

| テスト | 手順 | 期待 |
|---|---|---|
| `Window_CanBeCreated` | 裏側を組んで `new MainWindow(vm)` | 例外なし．`Title` は `無題 — Factory Planner` |
| `PlanP_Renders_WithoutBindingErrors` | `Start(null)` → 計画 P を `State.Apply` → 1280 × 760 で出して `Flush` | `BindingErrorWatch.Messages` は空．`EditorView`・`RecipeListView`・`BalanceView` が 1 つずつある．`WindowShot.Save((FrameworkElement)window.Content, "main-plan-p")` |
| `Title_FollowsViewModel` | 箱を足す | `window.Title` は `無題* — Factory Planner` |
| `NoDataset_ShowsGuide` | データセットなしで `Start(null)` して出す | `EmptyStateView` が見える．`データがありません` と `見本のデータで試す` の文字．`WindowShot.Save(…, "main-empty")` |
| `Guide_HidesAfterUsingSample` | 上のあと `UseSampleCommand` → `Flush` | `EmptyStateView` が見えない．データの `ComboBox` の選択の文字に `［見本］` |
| `DatasetCombo_DisablesUnusableItems` | `A-factory` と，壊れた `0-bad` | 壊れたほうの `ComboBoxItem` は `IsEnabled` 偽．使えるほうは真（`ComboBox` を開かずに，`ItemContainerGenerator` で入れ物を作らせて確かめるか，`ItemContainerStyle` を項目に当てて確かめる） |
| `DatasetCombo_ResyncsWhenSelectionIsRejected` | `combo.SelectedItem = 壊れたほうの項目` → `Flush` | `combo.SelectedItem` は 前の項目に戻っている |
| `Reload_KeepsComboSelection` | `ReloadDatasetsCommand` → `Flush` | `combo.SelectedItem` は null でなく，同じフォルダの項目 |
| `English_SwitchesAllTexts` | `SelectedLanguage` を English に → `Flush` | `Balance`，`Unlocked only`，`Sample smelter`，`File` の文字がある．`収支` は無い．`WindowShot.Save(…, "main-plan-p-en")`．終わりに Japanese へ戻す |
| `KeyBindings_AreRegistered` | — | 窓の `InputBindings` に (`Z`, Ctrl)・(`Y`, Ctrl)・(`Z`, Ctrl+Shift)・(`S`, Ctrl)・(`S`, Ctrl+Shift)・(`O`, Ctrl)・(`N`, Ctrl) があり，それぞれの `Command` が上の表のもの |
| `Notice_IsShown` | 保存（`FakeDialogs.NextSaveFile` に一時フォルダの `a.fplan`） | 下の欄に `保存しました: a.fplan` |
| `ApplyPlacement_UsesSavedBounds` | `ApplyPlacement(new WindowPlacement(100, 80, 1200, 800, false), new Rect(0, 0, 1920, 1080))`（出す前） | `Left` 100，`Top` 80，`Width` 1200，`Height` 800，`WindowStartupLocation` は `Manual` |
| `ApplyPlacement_Maximized` | `IsMaximized` が真のもの | `WindowState` は `Maximized` |
| `ApplyPlacement_OffScreenOrNull_KeepsDefault`（Theory） | `new WindowPlacement(5000, 5000, 800, 600, false)`／null | `WindowStartupLocation` は `CenterScreen`．`Width` 1400，`Height` 860 |
| `CurrentPlacement_ReadsTheWindow` | 800 × 600 にして出す | `Width` 800，`Height` 600，`Left` −32000，`IsMaximized` 偽 |
| `Closing_Dirty_Cancel_KeepsTheWindowOpen` | 箱を足し，`FakeDialogs.NextSaveChoice = Cancel` で `Close()` | 窓は開いたまま（`IsVisible` 真）．`ConfirmSaveCalls` が 1 件 |
| `Closing_Clean_SavesPlacement` | 変更なしで `Close()` | `settings.json` を読むと，`Window` が null でない |

`RecipeListViewTests`:

| テスト | 手順 | 期待 |
|---|---|---|
| `Rows_Render_WithIconsAndTexts` | 見本のデータで出す（幅 252） | `BindingErrorWatch` は空．`見本の炉` と `見本の鉱石 24 + 見本の燃料 6 → 見本の溶湯 18 + 見本のかす 6 + 見本の煙 12` の文字 |
| `Search_TypingFiltersRows` | 検索の `TextBox.Text = "鋳型"` → `Flush` | 裏側の `SearchText` が `鋳型`．行のボタンが 1 つ |
| `RowClick_AddsMachine` | 1 行目のボタンの `Command.Execute(CommandParameter)` | `addMachine` が (`SampleSmelter`, `SampleSmeltOre`) で呼ばれる |
| `NoRows_ShowsEmptyText` | 検索 `zzz` | `当てはまるレシピがありません．` が見える |
| `ManyRows_AreVirtualized` | 建物 600 個（レシピ 1 つずつ）の `Dataset` をコンストラクタで作って出す（高さ 600） | 作られた行のボタンが 100 個より少ない |

`BalanceViewTests`:

| テスト | 手順 | 期待 |
|---|---|---|
| `PlanP_Renders` | 計画 P（幅 266） | `BindingErrorWatch` は空．`不足`，`−18`，`作る 30・使う 48`，`外から要る`，`手入力の箱から`，`余る・できる`，`+48`，`捨てる`，`余力 21`，`7 台`，`20 人`，`160 kW` の文字 |
| `Empty_ShowsHint_AndTotals` | 箱なし | `箱を足すと，ここに収支が出ます．` と `0 台` |

`ManualEditorWindowTests`（`ShowDialog` は呼ばない．画面の外に `Show()` して確かめる）:

| テスト | 手順 | 期待 |
|---|---|---|
| `Renders_WithoutBindingErrors` | 題 `買う`，出口 [鉱石 60] の箱で作って出す | `BindingErrorWatch` は空．`買う`，`見本の鉱石`，`60`，`入口（使う量）`，`（行なし）` の文字．`WindowShot.Save(…, "manual-editor")` |
| `InvalidAmount_DisablesOk_AndShowsMessage` | 行の量を `abc` に → `Flush` | 「決定」のボタンは `IsEnabled` 偽．`量は，0 以上の数で入れてください．` が見える |
| `Search_FiltersProducts` | 検索の欄に `鉱石` | 製品の行が 1 つ |

- [ ] **Step 2: 実装して，通るのを見る**

- [ ] **Step 3: 絵を見て直す**

`main-plan-p.png`，`main-plan-p-en.png`，`main-empty.png`，`manual-editor.png` を開いて，見本と見比べる．確かめること: 3 つの欄の幅と境の線，上の帯の並び，文字が切れていない（英語でも），右の数字が右にそろっている，案内がまん中にある．違っていたら直して，撮り直す．報告に，4 枚の場所と，見て直した点を書く．

- [ ] **Step 4: 壊して確かめる（最初から通ったものがあれば，2 か所まで）**

候補: `Closing` で `CanClose` を見ないと `Closing_Dirty_Cancel_…` が落ちる．`BeginInvoke` の戻しを外すと `DatasetCombo_Resyncs…` が落ちる．

- [ ] **Step 5: コミット**（2 つに分ける）

Commit: `feat(app): 左の一覧・右の収支・手入力の窓・案内の画面を足す`
Commit: `feat(app): 窓の枠と起動をつなぐ`

---

### Task 15: 発行のスクリプトと README（軽）

**Files:**
- Create: `tools/publish.ps1`，`README.md`

- [ ] **Step 1: `tools/publish.ps1`**

BOM つきの UTF-8，CRLF（`tools\install.ps1` と同じ）．リポジトリの根で，次を動かす．失敗したら，0 でない終了コードで止まる．終わったら，できた EXE の場所と大きさを出す．

```
dotnet publish src\YuukaDev.FactoryPlanner.App\YuukaDev.FactoryPlanner.App.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:DebugType=embedded -o artifacts\FactoryPlanner
```

出力は `artifacts\FactoryPlanner\FactoryPlanner.exe`（`artifacts/` は追跡しない）．

- [ ] **Step 2: 発行を確かめる**

Run: `pwsh -NoProfile -File tools\publish.ps1`
Expected: 終了コード 0．`artifacts\FactoryPlanner\` に `FactoryPlanner.exe` があり，ほかに DLL が無い．EXE は 20 MB より小さい（.NET を含んでいない）．**EXE は起動しない**（本物の置き場所に，設定とログを書くため．起動は，最後に作者が確かめる）．

- [ ] **Step 3: `README.md`**

日本語で，作者の雛形（`~/.claude/CLAUDE.md` の「Raadme Template」）の順に書く．入れるもの:
- 一言の説明．バッジは，ライセンス（GPL-3.0）と .NET 11 だけ（CI はまだ無いので，付けない）．
- 画面の画像の場所は `./SampleImage/main.png`（画像は，作者が撮って置く．置くまでは，その旨を 1 行書く）．
- 概要と「なぜ作ったのか」，主な機能（箱と線，台数，収支，候補，手入力の箱，保存，データの切り替え，日本語と英語），技術スタックの表，アーキテクチャ（MOD → データセット → アプリ，の図と，設計書へのリンク）．
- はじめ方: 前提（Windows，.NET 11 Desktop Runtime．データを書き出すには，ゲーム本体と書き出し MOD）．入れ方（`tools\publish.ps1`．MOD は `tools\install.ps1`）．使い方（ゲームでセーブを読み込む → アプリを開く．ゲームが無くても，見本のデータで試せる）．テストの動かし方．
- 非公式であること（開発元とは関係が無い）．外部へ通信しないこと．ゲームのファイル・画像・数字は，リポジトリに入っていないこと（データは，自分のゲームから MOD が書き出す）．
- ライセンス（`GPL-3.0-only`）．

- [ ] **Step 4: コミット**

Commit: `chore(tools): 発行のスクリプトを足す`
Commit: `docs: README を足す`

---

## 実行の順

同じチェックアウトでは，実装は 1 体ずつ．並行にするのは，触るファイルが重ならない下の 3 組だけで，それぞれ worktree（作業ブランチの HEAD から切る）で動かす．

1. Task 1（本体）
2. Task 2・3（1 体）
3. 並行: **A** Task 4・5（`Services/`）／**B** Task 6・7・8（`Editor/`）／**C** Task 9・10・11（Core の `RecipeCandidates` と `Panels/`）
4. Task 12（1 体）
5. レビュー 1 回目（裏側の全部）
6. Task 13・14（1 体）
7. Task 15（本体）
8. 最後のレビュー（ブランチ全体）

## 最後に，作者が手で確かめること

設計書の「実機での確かめ方」の 10〜17 と，自動のテストで見られないもの．ゲームは終了しておく．

1. `tools\publish.ps1` で作った `artifacts\FactoryPlanner\FactoryPlanner.exe` が，ダブルクリックで動く（17）．
2. MOD が書き出したデータが，上の一覧に出て，選べる．アイコンと日本語の名前が出る（10）．データが 1 つも無いときは，案内と「見本のデータで試す」が出る．
3. 見本と同じ計画（鉱山 → 溶鉱炉 → 鋳造施設 → 組立工場 II，煙突）を組み，数字が見本と合う（11）．
4. 箱の移動・範囲選択・接続・候補・台数の変更・削除と，元に戻す・やり直しが，引っかからずにできる（12）．箱が 100 個を超えても重くならない．
5. キー: `Ctrl+Z`／`Ctrl+Y`／`Ctrl+Shift+Z`／`Ctrl+S`／`Ctrl+Shift+S`／`Ctrl+O`／`Ctrl+N`／`Delete`．検索の欄や台数の欄に打っている間は，`Delete` と `Ctrl+Z` が，その欄の中だけに効く．台数を確定したあと，続けて `Ctrl+Z` で戻せる．
6. 丸を押すと候補が出て，外を押すか `Esc` で消える．丸から丸へ引くと線になる．線は，選んで `Delete`，または `Alt` + クリックで消える．
7. 検索の欄と，手入力の窓の欄に，日本語を IME で打てる（13）．変換の途中で，一覧が変に動かない．
8. 言語を英語に切り替えると，画面とデータの名前が英語になる（14）．文字が切れていない．
9. 保存して，アプリを閉じ，開き直すと，同じ計画・同じ表示位置で出る（15）．未保存で閉じると聞かれる．ファイルの選択の窓と，確認の窓が出る．
10. データを別のセーブのものに切り替えると，無い箱が「このデータに無い」になり，計画は消えない（16）．
11. アプリを開いたまま，ゲームでセーブを読み込み直す → アプリに戻ると，データが読み直される（計画はそのまま）．
12. 窓の位置と大きさが，次の起動で戻る．モニターを外したあとでも，画面の中に出る．
13. 見た目: 色・文字の大きさ・余白が，見本から大きく外れていない．アイコンがぼやけていない．
14. 未保存の計画があるまま，Windows を終了（またはサインアウト）しようとすると，止まる（Windows が，終了を妨げているアプリとして出す）．「キャンセル」で戻ると，アプリも計画もそのまま残っている．保存したあとは，止まらずに終わる．
15. 最大化したまま閉じると，次の起動も最大化で出る．タスクバーを左や上に置いていても，窓の位置がずれない（12 の続き）．
16. 計画ファイル（`.fplan`）を `FactoryPlanner.exe` にドラッグして起動すると，その計画が開く．壊れたファイルを渡すと，エラーの窓が出て，アプリは空の計画で動き続ける．
17. 手入力の箱の窓: 「決定」と「取消」が効く．`Tab` で量の欄に入ると全部が選ばれていて，そのまま打てば置き換わる（「0」の後ろに付いて 10 倍にならない）．全角の数字でも，量と台数が読める．製品の検索の欄で，日本語の変換を `Enter` で確定しても，窓が閉じない．窓をいちばん小さくしても，行の一覧・製品の一覧・「決定」が見える．
18. 台数の欄: 別の箱を選んだまま，ある箱の台数を打って `Enter`（または `Esc`）を押しても，箱の選択が変わらない．キーを押しっぱなしにしても同じ．
19. 候補から箱を足した直後に `Delete` を押すと，足した箱が消える（編集面を押し直さなくてよい）．箱を選んだまま候補を `Esc` で閉じても，選択は残る（もう一度 `Esc` を押すと外れる）．
20. 台数を打ったまま，右の収支・下の帯・上の帯の空いた所を押すと，打った台数が確定する．
21. 候補の欄の文字がにじんでいない．メニュー・データの一覧・ツールチップの色が，暗い見た目に合っている．
22. 左の一覧と候補の欄で，マウスのホイールが効く．編集面の背景の点が，移動・拡大縮小に付いてくる．箱を引くと，20 刻みで止まる．
23. 箱が 100 個を超えても，移動・拡大縮小が重くない（全部の箱に，ぼかした影が付いている．重ければ，影を軽くする）．

確かめた結果は，設計書の「実機での確かめ方」に書き足す．

## 設計書との対応

| 設計書 | Task |
|---|---|
| 構成（Core と App．候補・最小の台数・まとめて足す，は Core） | 1，8（Core の関数を使う），9（`All` を足す） |
| 画面: 上（ファイル，元に戻す・やり直し，データ，単位，言語） | 12，14 |
| 画面: 左（検索，解放済みだけ，手入力の箱，建物 × レシピの一覧） | 9，14 |
| 画面: 中央（箱と線．拡大縮小と移動） | 6，7，13 |
| 画面: 右（収支と合計） | 10，14 |
| 箱（上の段，口の行，札，「あと k 台」，`?`，データに無い箱） | 6，13 |
| 手入力の箱（題，行，製品の検索） | 6，7，11，14 |
| 線（同じ製品だけ，流量，点線，消す） | 6，7，13 |
| 候補（作るレシピ・使うレシピ・手入力，台数） | 8，13 |
| 数字の出し方 | 3 |
| その他の操作（移動，範囲選択，まとめての移動・削除，キー） | 7，13，14 |
| 元に戻す・やり直しの対象 | 3，7，12 |
| 見た目（暗い色，フォント） | 13，14 |
| 計算 | 計画 A（アプリは `PlannerState.Result` を出すだけ: 3，6，10） |
| 計画ファイル（開く・保存，知らない `kind`，新しい版，壊れた JSON，未保存の確認） | 12（読み書きそのものは計画 A） |
| データの切り替え（一覧，計画のゲーム名で選ぶ，読み直し，案内と見本，版が合わない） | 5，12，14 |
| 言語（その場で切り替え，最初の言語，名前の代わり，検索） | 2，3，9，12 |
| 設定とログ | 4，12，14 |
| 見本のデータ（EXE に入れる） | 1，5 |
| リポジトリ（`src`・`tests`・`tools`，README） | 1，15 |
| 配り方（`publish.ps1`，.NET を入れない EXE，新しい版の .NET） | 1（`RollForward`），15 |
| テスト: 画面の後ろ側（検索，解放済みだけ，候補，言語，データの切り替え） | 6，8，9，12 |
| 実機での確かめ方 10〜17 | 「最後に，作者が手で確かめること」 |

設計書の「後回し」（線を空いた所に落として候補，コピー・貼り付け，レシピの入れ替え，整列，台数の小数，単位の切り替え，データセットを消すボタン，関連付け，自動保存，アプリのアイコン）は，この計画では作らない．

## 実行の結果（2026-12-28）

- ブランチ `feature/1-foundation`．計画 B のコミットは `15395f2` のあとから．push していない．
- ビルドは警告 0．テストは 1104 件・失敗 0（Core 473，App 631）．Core の行カバレッジ 99.19%，分岐 98.33%．
- `tools\publish.ps1` → `artifacts\FactoryPlanner\` に `FactoryPlanner.exe` だけ（約 0.8 MB．動かすには .NET 11 の Desktop Runtime が要る）．
- **EXE は，まだ一度も起動していない．** 起動すると，本物の置き場所（`%LOCALAPPDATA%\FactoryPlanner`）に設定とログを書くので，作者の手で行う．上の「最後に，作者が手で確かめること」は，全部これから．
- レビューは 2 回: 裏側の全部（Task 12 のあと）と，画面と起動（最後）．最後のレビューは，重要な指摘 4 件・小さい指摘 9 件．重要な 4 件と，小さい指摘のうち 10 件（前から後回しにしていたものを含む）を 1 回で直し，直しだけの再レビューを 1 回した．結果は「全部直っていて，新しい重要な指摘は無い」．再レビューが見つけた小さい後退 1 件（候補を `Esc` で閉じると，箱の選択も外れる）は，そのあと直した（`907825f`．この 1 コミットだけは，レビューを受けていない．テストを先に書いて，直す前は落ちるのを見た）．
- 見た目は，テストが書き出す絵（`%TEMP%\FactoryPlannerTests\shots\`）を，見本（`docs/superpowers/specs/assets/2026-12-27-editor-mockup.html`）と見比べた．上の帯・左の一覧・箱と丸と札・線・右の収支の並びは，見本どおり．

## 実行のときに決めたこと

計画と設計書が答えていない所を，実行の途中で決めたもの（決めたこと — 理由 — 違っていた場合）．作業用の台帳から写した．違っていれば，ここを見て直す．

1. 候補は，別の窓（Popup）ではなく，編集面の上に重ねる欄にする — Popup は画面の写しに出ないので，絵で確かめられない．画面の端で位置がずれやすい — 違っていたら，候補は編集面の外へはみ出せない（欄は編集面の中に寄せる）．
2. 各 View が，自分の Resources に `Themes/Controls.xaml` を取り込む（`App.xaml` に置かない） — テストは `Application` を作らない — 違っていたら，同じ辞書が View の数だけ読まれる（起動が少し遅くなる程度）．
3. 画面の文言の言語は `Loc.Instance`（プロセスに 1 つ）で持ち，裏側は `Loc` をコンストラクタで受ける — XAML の `{l:Text}` が静的な 1 つを見る必要がある — 違っていたら，画面のテストどうしが言語で干渉する（`Sta.Run` の中でだけ変える決まり）．
4. 箱の上の段の要約は，「先頭の製品 1 つ + 電力」（電力を「出力の先頭 1 つ」に数えない） — 製品も出す発電のレシピで，電力が要約から消えると，何の箱か分からない — 違っていたら，要約の 1 行が少し長いだけ．
5. 量の読み方（`AmountText.TryParseAmount`）は，ちょうど半分を 0 から遠い方へ丸め，上限（999999999）は丸める前の値で見る — Core の `QuantityFormat` と同じ丸め — 違っていたら，999999999.00001 のような入力が「読めない」になる．
6. 手入力の箱の窓は，触っていないものを，そのまま返す: 欄の文字が読み込んだときのままの行は元の量（丸めない），題も，箱にあったときのままなら空白を除かない，同じ製品の行が 2 つある箱も，その側を触らなければ 1 行にまとめない — 設計書の「開いた計画の中身を，黙って書き換える」に当たるのを防ぐ．何も触らずに「決定」しても，「未保存」にならない — 違っていたら，手で書いた計画ファイルの，桁の多い量・前後の空白・重なった行が，窓を通しても残る（計算の結果は同じ）．
7. 覚えていた窓の上端が画面より上にはみ出していたら，画面の上端に合わせる — タイトルバーが画面の外だと，マウスで窓を動かせない — 違っていたら，窓が前より少し下に出るだけ．
8. 窓の値が有限でない（NaN・無限大）ときは，窓の項目だけを書かない・前の値を保つ — 窓の値 1 つのせいで，言語や最近開いたファイルまで保存できなくなるのを防ぐ — 違っていたら，その回の窓の位置が保存されないだけ．
9. 絵の場所（ID → ファイル）は，データを選び直すまで覚える — 箱 200 個・線 400 本の計画で，1 回の変更が約 150 ms かかり，その大半がファイルの有無の確認だった（直したあとは 17 ms） — 違っていたら，MOD がアイコンを書いている最中に読んだデータでは，絵が「無い」と覚えたままになる（窓が前に出たときの読み直しで直る）．
10. 端の箱が無い線（描かない線）でも，自分の側に口が無ければ，薄い丸（幻の丸）を出す — 手で書いた計画ファイルでしか起きない．「何かがつながっている」ことの目印になる（幻の丸は押せない．その線を消すには，実在する側の丸を `Alt` + クリックするか，箱ごと消す） — 違っていたら，線のつながっていない薄い丸が 1 つ見える．
11. 新規・開くでは，編集面の選択を空にする — 箱の ID は n1，n2… と振るので，前の計画の選択が残り，そのまま `Delete` を押すと，開いたばかりの計画の箱が消える — 違っていたら，選択が無い状態から始まるだけ．
12. データを何も選んでいないときの読み直しは，(1) 計画のゲーム名と同じデータがあれば，それ，(2) 無くて，計画に箱が無ければ，起動と同じ決まり，(3) どちらでもなければ，選ばないまま — 初めて使う人が，案内どおりにゲームでセーブを読み込んで戻ると，何も選ばれず，左の一覧が空のままになるのを防ぐ．(3) は，箱のある計画を，黙って別のセーブのデータで計算し直さないため — 違っていたら，箱のある計画で，利用者が一覧から自分で選ぶ手間が 1 回増える．
13. 言語を切り替えたら，下の知らせを空にする．使えるデータを選び直したら，「使えません」の知らせを消す — 前の文が残る — 違っていたら，直前に出た知らせが 1 つ消える．
14. `MainViewModel` を，partial class で 3 ファイルに分ける（本体・`Files`・`Datasets`）．テストも同じ 3 つ — 620 行になった．2 段目以降もここに足す — 違っていたら，1 つのクラスが 3 ファイルにまたがるだけ．
15. 開く・保存の失敗に `ArgumentException`・`NotSupportedException` も含める．保存できたら，ファイルのゲーム名の覚えを書いた値にする．起動で代わりに選んだデータも「最後に使ったもの」に書く — 落ちない・余計に読み直さない・ゲーム名を失わない側 — 違っていたら，使えない文字のパスで，窓の文がやや一般的になる程度．
16. 打ちかけの台数は，入力欄の外を押したら確定する（編集面の中でも，右の収支・下の帯・上の帯の空いた所でも）．`Ctrl+S`／`Ctrl+O`／`Ctrl+N` の前，窓を閉じる前，メニューへ移ったときも同じ — 台数を打ったまま箱を押して `Delete` を押すと，箱ではなく欄の文字が消える．古い台数のまま保存される．打った値が黙って消える — 違っていたら，捨てるつもりの打ちかけが確定される（`Esc` で捨てられる．`Ctrl+Z` で戻せる）．
17. 窓の位置と大きさは，ふつうの状態では `Left`・`Top`・`Width`・`Height` を読み，最大化・最小化のときだけ `RestoreBounds` を読む — `RestoreBounds` は，窓がどのモニターにも無いと，作業領域の座標のまま返す（タスクバーが左の PC で 48 ずれた） — 違っていたら，覚えた窓の位置が，次の起動でタスクバーの幅だけずれる（上の「手で確かめること」の 12・15）．
18. データの一覧の「受け付けなかった選択を戻す」処理は，外してもテストが落ちないが，残す — 古い WPF の既知の不具合への保険で，害が無い — 違っていたら，要らないコードが数行残る．
19. 画面の細部は，実装者の判断を採った: 線の上の数字の地と縁（Nodify の線の派生クラス `LabeledConnection`），線は丸のまん中から出す，丸の押せる範囲は 17×17，`Esc` は候補が開いているときだけ，データに無い箱の題は控えめな色，最近開いたファイルは `Click` で開く，予期しないエラーの窓は 1 回だけ — 絵で確かめた — 違っていたら，見た目の直しで済む．
20. 台数の欄で押した `Enter`・`Esc` と，候補を閉じた `Esc` は，離したときの知らせを編集面が止める（それ以外の `Enter`・`Esc` は，そのまま Nodify へ流す） — Nodify は，箱の上で離した `Enter` で選択を反転し，`Esc` で選択を全部外す．止めないと，台数を確定しただけで選んでいた箱が変わり，次の `Delete` で意図しない箱が消える．候補を閉じただけで，選択も外れる — 違っていたら，欄で押して欄の外で離したキーが，Nodify に届かないだけ．候補が開いているときの `Esc` は，1 回目で候補だけが閉じ，2 回目で選択が外れる．
21. 候補から箱を足したら，フォーカスを編集面へ移す — 候補の欄が消えると，フォーカスが窓へ移り，足したばかりの箱を `Delete` で消せない — 違っていたら，候補を選んだあとの `Tab` の順が，編集面から始まる．
22. Windows の終了（シャットダウン・サインアウト）は，未保存の計画があれば止める（`App.OnSessionEnding`．アプリの窓は出さない） — WPF は，Windows の終了のときは「閉じるのをやめる」が効かず，保存を聞く窓で「取消」を選んでも終わってしまう — 違っていたら，未保存のたびに Windows の終了が止まる（保存するか，アプリを閉じて「保存しない」を選べば進む）．自動のテストは無い（テストでは `Application` を作らない）．
23. 手入力の窓の量の欄は，入ったら全部を選ぶ．製品の検索の欄の `Enter` は，「決定」にしない — 足したばかりの行は「0」で，その後ろに打つと 10 倍の量になる．日本語入力の確定の `Enter` で窓が閉じる — 違っていたら，検索の欄から `Enter` で決定できない（ボタンを押す）．
24. 手入力の箱の絵は，出す製品の先頭（無ければ，使う製品の先頭）の絵にする — 見本がそうだった．空の四角だと，何の箱か分かりにくい — 違っていたら，絵の直しで済む．
25. 手入力の窓は，行の一覧と製品の一覧で，高さを 3:2 に分ける（行の一覧は中身の高さまで．製品の一覧は 98 以上） — 窓をいちばん小さくすると，製品の一覧と「決定」が隠れた — 違っていたら，行が多いときの行の一覧が，前（230 で止める）より少し高い．
26. 画面のテストは，偽のキー・マウスを上げる前に，そのスレッドの「押下の表」を空にする（`ThreadKeys`） — WPF のキーの割り当ては，上げた知らせではなく，スレッドごとの押下の表で `Shift`・`Ctrl`・`Alt` を見る．作者が PC でキーを押している最中にテストが動くと，`Delete`・`Esc` のテストが数回に 1 回落ちた（表に `Shift` を入れると，同じ 3 件が必ず落ちた） — 違っていたら，原因が別にもあって，また落ちる（落ちたテストの名前から調べ直す）．

進め方について決めたこと:

- Task ごとのレビューはせず，2 回にまとめた（利用者の決まり）．1 回目の小さい指摘のうち，安く直せるものは，その場で 1 体にまとめて直した．
- 画面（Task 13・14）は，1 回目のレビューの結果を待たずに，別の作業用の写しで始めた — 画面は裏側の公開する名前に結び付くだけ — 取り込みで衝突は無かった．
- 最後の直しは，画面を作った実装者に続けて任せた — フォーカスとキーのテストの書き方（窓を前に出さない確かめ方）を知っている．
- 作業用のフォルダ（`.superpowers/sdd/2026-12-28-foundation-b-app`．追跡していない）は，作者の手での確かめが終わるまで消さない — レビューの報告を見返すため．

### 後回しにした小さい指摘

レビューと実装で「あとでよい」となったもの．直していない．

編集面:

- 相手の箱が計画に無い線（手で書いた計画ファイルでしか起きない）は，薄い丸（押せない）で目印だけ出る．丸の `Alt` + クリックは，描いていない線も一緒に消す（元に戻せる．描いていない線を消す，箱ごと消す以外の唯一の手段）．
- 手入力の箱に極端に大きい量を入れると，候補から，台数の欄の上限（999999）を超える台数の箱を足せる（表示と計算はできる）．
- 候補の位置は，押した丸の位置の写し．丸を押す以外の経路から開くと，左上に出る（いまは，その経路が無い）．
- 左の一覧から箱を足した直後は，フォーカスが左に残るので，`Delete` は編集面を押すまで効かない．
- 台数を打ったまま別のアプリへ移り，その間にデータが書き直されると，確定していない値は捨てられる．
- 見本では，「あと k 台」の文の頭に丸い印があった．いまは赤い字だけ．
- 全部の箱に，ぼかした影が付く．箱が多いときの重さは，測っていない（上の「手で確かめること」の 23）．
- `EditorViewModel.cs` は 382 行．分けるなら，表示の作り直しと操作が境目．
- 絵を撮るテストの計画は，手入力の箱と炉の間が狭く，線の上の数字が箱の縁に半分隠れる（テストのデータだけ）．

左の一覧・右の収支・手入力の窓:

- 検索の対象は，製品・建物・レシピの名前と ID．「電力」と打っても，発電機は出ない．
- 検索は，打つたびに全部の行の文字を正規化し直す（1,000 行で数 ms の見込み．測っていない）．
- 電力が 0 より大きく 0.05 kW 未満だと，`<0.1 kW` と出る（実データでは起きない見込み）．
- 同じ製品の行の合計が大きすぎる（decimal を超える）箱は，その行を直すまで「決定」できない．

起動・設定・データ:

- アプリを 2 つ同時に起動すると，ログの 1 行が落ちることがある．
- 設定のファイルが一時的に読めないと，既定の値で始まり，次に設定を書いたとき，最近開いたファイル・言語・窓の位置が消える．
- データの一覧の変化を見る印（`DatasetLibrary.Signature`）は，「何も無い」と「失敗した」がどちらも空文字（読み直しが 1 回増えるだけ）．
- 一度も保存していない，箱のある計画で，選んでいたデータが一度消えて戻ると，読み直しても選ばないまま（一覧から選べば戻る）．
- 予期しないエラーで終わるときも，未保存なら保存を聞く（このとき「取消」は効かない）．
- 最大化したまま最小化して，タスクバーから閉じると，次は通常の大きさで開く．

## 次の段への申し送り

- 状態は `PlannerState` に 1 つ．画面の裏側は `Refreshed(RefreshReason)` を受けて作り直すだけ．新しい欄を足すときも，同じ形にする．
- `MainViewModel` は 3 ファイル（`MainViewModel.cs`，`.Files.cs`，`.Datasets.cs`）．窓・ファイル選択は `IDialogs` の後ろ．テストは `FakeDialogs`．
- 並びの差し替えは `Mvvm/CollectionSync.Reconcile`（同じものは作り直さない．選択と結び付けが保たれる）．
- 入力欄を足すときは，`Views/TextBoxCommit` の添付プロパティ（`CommitCommand`・`RevertCommand`・`SelectAllOnFocus`）を使う．確定は，フォーカスが外れたとき・`Enter`・窓の側からの `CommitPending`／`CommitAndLeave`．編集面の中に欄を足したら，`Enter`・`Esc` の「離し」が Nodify に届かないことを確かめる（上の 20）．
- 画面のテストは，`Sta.Run` の中で，画面の外の窓（`ViewHost`）に出し，`BindingErrorWatch` で結び付けの誤りを見張り，`WindowShot` で絵を書き出す．**作者が PC を使っている最中でも動くように，窓を前に出さない．** 偽のキー・マウスを上げる補助は，上げる前に `ThreadKeys.ReleaseAll()` を呼ぶ（上の 26）．
- 箱 200 個・線 400 本の計画の作り直しは 17 ms（`LargePlan_RefreshStaysFast`）．2 段目で「目標量から自動でチェーンを組む」を足すときの目安になる．
- 候補の出し方（`RecipeCandidates.Producers` / `Consumers` / `All`）は Core にある．2 段目の自動のチェーンは，ここから始められる．
