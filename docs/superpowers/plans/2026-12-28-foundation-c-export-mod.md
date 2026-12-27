# 書き出し MOD（計画 C）Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** ゲームの中で動く小さな MOD（`FactoryPlannerExport`）が，セーブのロードのあとと，解放が変わったときに，建物・レシピ・製品・名前・アイコンを `%LOCALAPPDATA%\FactoryPlanner\datasets\<ゲーム名>\` に書き出す．

**Architecture:** 3 つに分ける．(1) 本体の型に依存しないライブラリ `YuukaDev.FactoryPlanner.Export`（netstandard2.0）: 読んだままの値（`RawSnapshot`）を `dataset.json` の形に組み立てる，ファイル名を決める，置き換えで書く，書き出しの進行（いつ読み，いつ書くか）を受け持つ．ここはテストで固める．(2) MOD のプロジェクト `mod/FactoryPlannerExport`（net48）: 本体の値を `RawSnapshot` に写す `GameReader`，アイコンを PNG にする `IconRenderer`，入口．(1) と `DatasetFormat` のソースを取り込んで，DLL を 1 つにする．ここはビルドと実機で確かめる．(3) `tools/` のスクリプト（入れる・外す・突き合わせる）．

**Tech Stack:** C#（共有のソースは net48 でコンパイルできる書き方），.NET SDK 11，xunit v3（既存の `Core.Tests`），PowerShell 7．MOD は本体の `Mafi.dll` / `Mafi.Core.dll` / `Mafi.Base.dll` / `Mafi.Unity.dll` / `UnityEngine.CoreModule.dll` / `UnityEngine.ImageConversionModule.dll` を参照する（同梱しない）．

**Spec:** `docs/superpowers/specs/2026-12-27-factory-planner-foundation-design.md`（「データセット」「書き出し MOD」「実装の最初に確かめること」と，その下の「確かめた結果」）．計画 A の末尾の「MOD（計画 C）」の申し送りも読む: `docs/superpowers/plans/2026-12-28-foundation-a-core.md`．

## Global Constraints

- してはいけないこと（設計書から）: ゲームが起動していることを前提にする／ゲームの DLL をゲームの外で実行する・本体の保護を回避する／ゲームのファイルと，実機から書き出したデータセットを，リポジトリに入れる／無効な MOD の建物・レシピ・製品を混ぜる／MOD がゲームの状態を変える・セーブに何かを保存する／MOD が，ゲームのフォルダや，ほかの MOD のフォルダに書く／外部へ通信する／MOD の ID や名前に「COI」「Captain of Industry」を入れる／MOD の失敗でゲームを止める（例外は捕まえてログに書き，その回の書き出しをあきらめる）．
- 実装者とテストが書いてよい場所は，リポジトリの中と `%TEMP%\FactoryPlannerTests\` の下だけ．`%LOCALAPPDATA%\FactoryPlanner` と `%APPDATA%\Captain of Industry` には書かない（`tools\install.ps1` と `uninstall.ps1` は，`-ModsDir` で一時フォルダを指して動かす．本物の置き先では動かさない）．
- ゲームを起動しない・終了させない・操作しない．本体の Web API の `/command` は呼ばない．本体の DLL は，ビルドで参照するだけ．逆コンパイルしない．
- テストと例のデータは架空のものだけ（`Sample_…` など）．ゲームの ID・名前・数字・画像を入れない．MOD のソースが本体の型やメンバーの名前を使うのは構わない．
- Export: `netstandard2.0`，名前空間 `YuukaDev.FactoryPlanner.Export`，暗黙の using なし，ファイルはプロジェクトの直下に置く（サブフォルダを作らない．MOD が `*.cs` で取り込むため）．MOD: `net48`，アセンブリ名 `FactoryPlannerExport`，名前空間 `YuukaDev.FactoryPlanner.ExportMod`，暗黙の using なし．
- 共有のソース（`DatasetFormat` と `Export`）は，net48 でコンパイルできる書き方にする．使わないもの: `record`，`init`，`required`，`Index` / `Range`（`[^1]`，`[..]`），`Span`，`HashCode`，`KeyValuePair` の分解，`System.Text.Json`．
- `Export` のソースは，ゲームの中（Unity の Mono）で動く．スレッドまわりで使ってよいのは `Thread`，`lock` / `Monitor`，`Interlocked`，`volatile`，`ManualResetEventSlim` だけ（`Task`，`async`，`BlockingCollection`，`ConcurrentQueue`，`ThreadPool`，タイマーは使わない．ゲームの外で確かめられないものを減らすため）．テストのコードは，この限りでない．
- 警告 0（`TreatWarningsAsErrors`）．コメントと docstring は日本語．句読点は「，」「．」（「、」「。」を使わない）．
- コミットは `<型>(スコープ): タイトル`，日本語．`Co-Authored-By` や「Generated with」の行を付けない．push しない．
- ネットワークは NuGet の復元だけ．
- コマンド: `dotnet build FactoryPlanner.slnx`／`dotnet test --solution FactoryPlanner.slnx`／MOD は `dotnet build mod/FactoryPlannerExport/FactoryPlannerExport.csproj -c Release`．

## Review Focus

設計書が求めているのに，ふつうのテストでは通らない入力．それぞれ，持ち主の Task にテストを置く．

1. ゲーム名に，ファイル名に使えない字・予約名（`nul` など）・末尾のドット・`..\` がある → フォルダ名は安全な字だけになり，置き場所の外に出ない（Task 2 の `ExportNamesTests`，Task 4 の `GameName_IsSanitizedForFolder`）．
2. アプリが `dataset.json` を開いている最中に書き換える → 読み手は古い中身を最後まで読める．置き換えられないときは，古いファイルが残り，一時ファイルも残らず，例外はゲームまで届かない（Task 3 の `AtomicFileTests`，Task 4 の `WriteFails_KeepsOldFile`）．
3. 解放の変化が続けて来る・書き込みの最中に来る → 書き出しは，落ち着いてから 1 回．読み取りが 2 つ重ならない（Task 4 の `UnlockChange_…`）．
4. アイコンの絵が取れない・例外が続く → `dataset.json` は書かれる．毎フレーム例外を出し続けず，途中でやめる（Task 4 の `Icons_…`）．
5. レシピの ID が空・重なる，所要時間が 0 以下，同じ製品が同じ側に 2 回，電力の製品が入出力にある → 決まりどおりに直すか，飛ばして報告に書く（Task 2 の `DatasetAssemblerTests`）．

## この計画で決めた細部

設計書に無い，または設計書が「実装で決めてよい」とした点．

- **読む建物**: 機械（`MachineProto` と派生）と，発電まわりの 4 つの型（`NuclearReactorProto`，`ElectricityGeneratorFromMechPowerProto`，`ElectricityGeneratorFromProductProto`，`MechPowerGeneratorFromProductProto`）．画面用のレシピを持つほかの建物は読まず，型の名前と数を報告に書く．
- **`isRate`**: 製品の `DoNotNormalize` が真か，製品が機械的な動力（`IdsCore.Products.MechanicalPower`）のとき．レシピの `DoNotNormalize` は，量の計算に使わない．
- **電力**: 入出力に電力の製品（`IdsCore.Products.Electricity`）があれば外す．入力なら `electricityKw` に，出力なら `generatedKw` に足す．機械の消費は `MachineProto.GetPowerRequired(recipe)`，ほかの建物は `IProtoWithPowerConsumption.ElectricityConsumed`（無ければ 0）．
- **読む時点**: `IMod.Initialize` のあと，最初の `IGameLoopEvents.InputUpdate`（メインスレッド）．解放の変化（`UnlockedProtosDb.OnUnlockedSetChanged`．シミュレーションのスレッドで来る）は印を付けるだけにし，最後の変化から 3 秒静かになったら，メインスレッドで読み直す．
- **スレッド**: 読むのとアイコンを PNG にするのはメインスレッド．ファイルへ書くのは，裏のスレッド 1 本（順番に 1 つずつ）．メインスレッドの状態は `ExportPump.OnFrame` の中だけで変え，裏との受け渡しは「仕事を渡す」「終わりの知らせを列に入れる」の 2 つだけにする．
- **アイコン**: 1 フレームに 2 個まで．長辺 128px（縦横の比は保つ）．絵が無い（`null`）は失敗に数えない．例外が 10 回続いたら，その回のアイコンをやめる．印（`icons.stamp`）は，途中でやめなかったときに書く．印が前回と同じなら，すでにあるファイルは書き直さない（無いファイルだけ書く）．アイコンを書くのは，ゲームを読み込むたびに 1 回（`dataset.json` を初めて書けた回）．
- **アイコンの取り方**: 本体の絵の置き場（`AssetsDb`）に，テクスチャとして問い合わせ，無ければスプライトとして問い合わせる（スプライトなら，使っている範囲だけを取る）．どちらでも取れなければ「絵が無い」．
- **ファイル**: データセットのフォルダの直下に，`dataset.json`，`icons\*.png`，`icons.stamp`，`export-report.txt`．どれも，同じフォルダの一時ファイル（`<名前>.tmp`）に書いてから置き換える．
- **書き込みのやり直し**: 置き換えに失敗したら（ほかのプロセスが一瞬だけファイルを開いていることがある），200 ms あけて，合わせて 5 回まで試す．アイコンは 1 回だけ試す（書けなかったものは，次に読み込んだときに書かれる）．
- **フォルダ名**: ゲーム名から作る．使えない字は `_` にする．空になったら `unknown`．決まりは Task 2．
- **ソリューション**: MOD のプロジェクトは `FactoryPlanner.slnx` に入れるが，既定のビルドからは外す（`<Build Project="false" />`）．本体の DLL が無い PC でも，`dotnet build FactoryPlanner.slnx` と `dotnet test` は通る．MOD は，プロジェクトを指定してビルドする．
- **置き場所の定義**: `FactoryPlanner` と `datasets` というフォルダ名は，`DatasetFields` に定数で持ち，アプリ（`DatasetCatalog.DefaultRoot`）と MOD（`ExportNames.DefaultDatasetsRoot`）の両方が使う．

## ファイルの構成

```
src/YuukaDev.FactoryPlanner.DatasetFormat/DatasetFields.cs     （変更: フォルダ名の定数を足す）
src/YuukaDev.FactoryPlanner.Core/Datasets/DatasetCatalog.cs    （変更: 定数を使う）
src/YuukaDev.FactoryPlanner.Export/                             （新規．netstandard2.0）
  YuukaDev.FactoryPlanner.Export.csproj
  RawSnapshot.cs          読んだままの値の入れ物
  ExportNames.cs          フォルダ名，安全なファイル名，置き場所．IconNameAllocator
  DatasetAssembler.cs     RawSnapshot → DatasetDto と，アイコンの一覧
  AtomicFile.cs           一時ファイルに書いて置き換える
  IconStamp.cs            アイコンを書き直すかを決める印
  SerialWorker.cs         裏で順に動かす係（IBackgroundWorker）
  ExportReport.cs         報告のファイルの文
  ExportPump.cs           書き出しの進行（IExportHost，ExportPumpOptions）
mod/FactoryPlannerExport/                                       （新規．net48）
  FactoryPlannerExport.csproj, manifest.json, Local.props.example
  FactoryPlannerExportMod.cs   入口
  GameReader.cs                本体 → RawSnapshot
  IconRenderer.cs              絵 → PNG
  ModExportHost.cs             IExportHost の実装
tests/YuukaDev.FactoryPlanner.Core.Tests/Export/                （新規）
  ExportNamesTests.cs, DatasetAssemblerTests.cs, AtomicFileTests.cs, IconStampTests.cs,
  SerialWorkerTests.cs, ExportPumpTests.cs, ExportTestDoubles.cs
tools/install.ps1, tools/uninstall.ps1, tools/compare-with-dashboard.ps1   （新規）
FactoryPlanner.slnx                                             （変更）
```

---

### Task 1: プロジェクトの骨組み（軽）

**Files:**
- Create: `src/YuukaDev.FactoryPlanner.Export/YuukaDev.FactoryPlanner.Export.csproj`，`src/YuukaDev.FactoryPlanner.Export/RawSnapshot.cs`
- Create: `mod/FactoryPlannerExport/FactoryPlannerExport.csproj`，`manifest.json`，`Local.props.example`，`FactoryPlannerExportMod.cs`（骨組みだけ）
- Create（追跡されない）: `mod/FactoryPlannerExport/Local.props`（この PC の本体の場所）
- Modify: `src/YuukaDev.FactoryPlanner.DatasetFormat/DatasetFields.cs`，`src/YuukaDev.FactoryPlanner.Core/Datasets/DatasetCatalog.cs:21-22`，`FactoryPlanner.slnx`，`tests/YuukaDev.FactoryPlanner.Core.Tests/YuukaDev.FactoryPlanner.Core.Tests.csproj`，`tests/YuukaDev.FactoryPlanner.Core.Tests/GlobalUsings.cs`

**Interfaces:**
- Produces: `RawSnapshot` と仲間（下）．`DatasetFields.AppFolder = "FactoryPlanner"`，`DatasetFields.DatasetsFolder = "datasets"`．

- [ ] **Step 1: `DatasetFields` に定数を足し，`DatasetCatalog.DefaultRoot` をそれで組み立てる**

```csharp
    /// <summary>このアプリのデータを置くフォルダの名前（<c>%LOCALAPPDATA%</c> の下）．</summary>
    public const string AppFolder = "FactoryPlanner";

    /// <summary>データセットを置くフォルダの名前（<see cref="AppFolder"/> の下．その下に，ゲーム名ごとのフォルダを作る）．</summary>
    public const string DatasetsFolder = "datasets";
```

- [ ] **Step 2: Export のプロジェクトと `RawSnapshot.cs` を作る**

csproj は `DatasetFormat` と同じ形（`netstandard2.0`，`ImplicitUsings` は `disable`）に，`DatasetFormat` への `ProjectReference` を足す．`RawSnapshot.cs` の型（どれも `public sealed class`，プロパティは `{ get; set; }`，一覧は `{ get; } = new …()`．docstring を付ける）:

```csharp
public sealed class RawSnapshot
{
    public string GameName { get; set; } = "";
    public string GameVersion { get; set; } = "";
    public string Language { get; set; } = "";            // いまの表示言語（例 ja-JP）．取れなければ空
    public List<RawMod> Mods { get; } = new List<RawMod>();
    public List<RawProduct> Products { get; } = new List<RawProduct>();
    public List<RawBuilding> Buildings { get; } = new List<RawBuilding>();
    public List<string> Notes { get; } = new List<string>();   // 読み取りで分かったこと（報告に 1 行ずつ書く）
}

public sealed class RawMod      { Id, DisplayName, Version, Kind  （どれも string．Kind は DatasetFields.ModKind… か空） }
public sealed class RawProduct  { Id, Kind（DatasetFields.ProductKind… か空）, ModId, string? IconPath, Name, string? EnglishName, bool IsElectricity }
public sealed class RawBuilding { Id, ModId, string? IconPath, bool IsUnlocked, int Workers, Name, string? EnglishName, List<RawRecipe> Recipes }
public sealed class RawRecipe   { Id（空のことがある）, Name（空のことが多い）, string? EnglishName, bool IsUnlocked, int DurationTicks, DestroyReason, int ElectricityKw, List<RawItem> Inputs, List<RawItem> Outputs }
public sealed class RawItem     { ProductId, long Quantity, bool IsRate }
```

`Name` はいまの表示言語の名前，`EnglishName` は英語の原文．

- [ ] **Step 3: テストのプロジェクトから Export を参照する**

`Core.Tests.csproj` に `ProjectReference`（`..\..\src\YuukaDev.FactoryPlanner.Export\…`）を足し，`GlobalUsings.cs` に `global using YuukaDev.FactoryPlanner.Export;` を足す．

- [ ] **Step 4: MOD のプロジェクトを作る**

`mod/FactoryPlannerExport/FactoryPlannerExport.csproj`:

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <Import Project="Local.props" Condition="Exists('Local.props')" />

  <PropertyGroup>
    <TargetFramework>net48</TargetFramework>
    <ImplicitUsings>disable</ImplicitUsings>
    <AssemblyName>FactoryPlannerExport</AssemblyName>
    <RootNamespace>YuukaDev.FactoryPlanner.ExportMod</RootNamespace>
  </PropertyGroup>

  <ItemGroup>
    <!-- .NET SDK だけで net48 をビルドするため．実行時の依存にはならない -->
    <PackageReference Include="Microsoft.NETFramework.ReferenceAssemblies" Version="1.0.3" PrivateAssets="all" />
    <!-- 本体の DLL．参照するだけで，出力には写さない -->
    <Reference Include="Mafi"><HintPath>$(GameManagedDir)\Mafi.dll</HintPath><Private>false</Private></Reference>
    <Reference Include="Mafi.Core"><HintPath>$(GameManagedDir)\Mafi.Core.dll</HintPath><Private>false</Private></Reference>
    <Reference Include="Mafi.Base"><HintPath>$(GameManagedDir)\Mafi.Base.dll</HintPath><Private>false</Private></Reference>
    <Reference Include="Mafi.Unity"><HintPath>$(GameManagedDir)\Mafi.Unity.dll</HintPath><Private>false</Private></Reference>
    <Reference Include="UnityEngine.CoreModule"><HintPath>$(GameManagedDir)\UnityEngine.CoreModule.dll</HintPath><Private>false</Private></Reference>
    <Reference Include="UnityEngine.ImageConversionModule"><HintPath>$(GameManagedDir)\UnityEngine.ImageConversionModule.dll</HintPath><Private>false</Private></Reference>
  </ItemGroup>

  <ItemGroup>
    <!-- 形式の定義と，本体の型に依存しない部品は，ソースを取り込む（MOD のフォルダに置く DLL を 1 つにするため） -->
    <Compile Include="..\..\src\YuukaDev.FactoryPlanner.DatasetFormat\*.cs" LinkBase="Shared\DatasetFormat" />
    <Compile Include="..\..\src\YuukaDev.FactoryPlanner.Export\*.cs" LinkBase="Shared\Export" />
  </ItemGroup>

  <Target Name="CheckGameManagedDir" BeforeTargets="ResolveAssemblyReferences">
    <Error Condition="!Exists('$(GameManagedDir)\Mafi.Core.dll')"
           Text="本体の DLL が見つかりません．mod/FactoryPlannerExport/Local.props.example を Local.props に写し，GameManagedDir をこの PC の場所に直してください．" />
  </Target>
</Project>
```

`Local.props.example`（`GameManagedDir` に，Steam の既定の場所 `C:\Program Files (x86)\Steam\steamapps\common\Captain of Industry\Captain of Industry_Data\Managed` を書く）．この PC 用の `Local.props` は `E:\SteamLibrary\steamapps\common\Captain of Industry\Captain of Industry_Data\Managed`（`.gitignore` 済み．コミットしない）．

`manifest.json`:

```json
{
  "id": "FactoryPlannerExport",
  "version": "0.1.0",
  "min_game_version": "0.8.9",
  "display_name": "Factory Planner Export",
  "description_short": "いまのゲームの建物・レシピ・製品を，Factory Planner が読むファイルに書き出します．ゲームの状態は変えず，外部へは通信しません．",
  "authors": "yuuka-dev",
  "primary_dlls": [ "FactoryPlannerExport.dll" ],
  "non_locking_dll_load": true,
  "can_add_to_saved_game": true,
  "can_remove_from_saved_game": true
}
```

`FactoryPlannerExportMod.cs` は，この Task では骨組みだけ: `IMod` の全メンバーを持つ `public sealed class FactoryPlannerExportMod`（コンストラクタは `ModManifest` を 1 つ取る．`IsUiOnly` は真．`Initialize` で `Log.Info("FactoryPlannerExport: 読み込まれました．")`）．中身は Task 5 で入れる．`IMod` のメンバーは Task 5 のコードを見る．

- [ ] **Step 5: ソリューションに足す**

`FactoryPlanner.slnx` の `/src/` に Export を足し，`/mod/` のフォルダを作って MOD を足す．MOD には `<Build Project="false" />` を付ける:

```xml
  <Folder Name="/mod/">
    <Project Path="mod/FactoryPlannerExport/FactoryPlannerExport.csproj">
      <Build Project="false" />
    </Project>
  </Folder>
```

- [ ] **Step 6: 確かめる**

Run: `dotnet build FactoryPlanner.slnx` → 警告 0・エラー 0（MOD はビルドされない）．
Run: `dotnet test --solution FactoryPlanner.slnx` → 312 件すべて通る．
Run: `dotnet build mod/FactoryPlannerExport/FactoryPlannerExport.csproj -c Release` → 警告 0・エラー 0，`mod/FactoryPlannerExport/bin/Release/net48/FactoryPlannerExport.dll` ができる．
Run: `git status --short` → `Local.props` と `bin` / `obj` が出ない．

- [ ] **Step 7: コミット**

`chore(mod): 書き出し MOD と，その部品のプロジェクトを足す`

---

### Task 2: ファイル名と，組み立て（重）

**Files:**
- Create: `src/YuukaDev.FactoryPlanner.Export/ExportNames.cs`，`src/YuukaDev.FactoryPlanner.Export/DatasetAssembler.cs`
- Test: `tests/YuukaDev.FactoryPlanner.Core.Tests/Export/ExportNamesTests.cs`，`tests/YuukaDev.FactoryPlanner.Core.Tests/Export/DatasetAssemblerTests.cs`

**Interfaces:**
- Consumes: `RawSnapshot` と仲間（Task 1），`DatasetDto` と仲間・`DatasetFields`・`DatasetJsonWriter.Write(DatasetDto)`（DatasetFormat），テストでは `DatasetReader.Parse(string json, string? folderPath = null)`．
- Produces:

```csharp
public static class ExportNames
{
    public const string UnknownGameFolder = "unknown";
    public const int MaxNameLength = 100;
    public static string DefaultDatasetsRoot();          // %LOCALAPPDATA%\FactoryPlanner\datasets
    public static string SafeFileName(string name);      // 使えない字を置き換えた名前．空になることがある
    public static string FolderNameFor(string gameName); // SafeFileName が空なら UnknownGameFolder
}

public sealed class IconNameAllocator
{
    public string Allocate(string id);                    // 例 "Sample_Ore" → "Sample_Ore.png"．前に出した名前とは重ならない
}

public static class DatasetAssembler
{
    public const int TicksPerMonth = 600;
    public static AssembledDataset Assemble(RawSnapshot snapshot, DateTime exportedAtUtc);
}

public sealed class AssembledDataset
{
    public AssembledDataset(DatasetDto dataset, IReadOnlyList<IconRequest> icons, IReadOnlyList<string> notes);
    public DatasetDto Dataset { get; }
    public IReadOnlyList<IconRequest> Icons { get; }      // 書くべきアイコン
    public IReadOnlyList<string> Notes { get; }           // 飛ばしたもの，付け替えた ID など（報告に書く）
}

public sealed class IconRequest
{
    public IconRequest(string sourcePath, string fileName);
    public string SourcePath { get; }                     // ゲームの中の絵の場所
    public string FileName { get; }                       // icons フォルダの中のファイル名
}
```

**`SafeFileName` の決まり（この順）:**
1. 次の字を `_` に置き換える: U+0020 より前の字，U+007F，`"` `<` `>` `|` `:` `*` `?` `\` `/`．（`Path.GetInvalidFileNameChars` は使わない．実行環境で中身が違うため．）
2. 前後の空白（`char.IsWhiteSpace`）を落とす．末尾は，空白とドットが無くなるまで落とす．
3. UTF-16 で 100 文字を超えたら 100 文字に切る．サロゲートの組の途中では切らない（組ごと落とす）．切ったあと，もう一度 2 の末尾の処理をする．
4. 最初の `.` より前の部分（末尾の空白を除く）が，Windows の予約名（`CON` `PRN` `AUX` `NUL` `COM1`〜`COM9` `LPT1`〜`LPT9`．大文字・小文字を区別しない）なら，先頭に `_` を付ける．

**`IconNameAllocator.Allocate` の決まり:** `SafeFileName(id)` が空なら `_`．それに `.png` を付ける．前に出した名前と重なるとき（大文字・小文字を区別しない）は，`.png` の前に `~2`，`~3`，… を付ける（空いている最小の数）．

**`DefaultDatasetsRoot` の決まり:** `Environment.GetFolderPath(SpecialFolder.LocalApplicationData)`．空なら，環境変数 `LOCALAPPDATA`．それも空なら `InvalidOperationException`．その下に `DatasetFields.AppFolder`，`DatasetFields.DatasetsFolder`．

**`Assemble` の決まり:**
1. 見出し: `FormatVersion` は既定のまま．`ExportedAtUtc` は `exportedAtUtc.ToUniversalTime()` を `yyyy-MM-dd'T'HH:mm:ss'Z'`（`InvariantCulture`）で．`GameName`，`GameVersion` は写す．
2. 言語: `Language` が空でなければ `[Language]`，空なら `["und"]`．それが `en-US` でなければ，うしろに `en-US` を足す．
3. 名前（建物・製品・レシピで同じ）: `Name` が空でなければ，1 つ目の言語コードで入れる．`EnglishName` が空でなく，1 つ目の言語コードが `en-US` でなければ，`en-US` で入れる．1 つ目が `en-US` で `Name` が空のときは，`EnglishName` を `en-US` で入れる．
4. 建物は ID の順（Ordinal）に並べる．同じ ID が 2 回あれば，先のものだけ（Notes に書く）．
5. レシピ（建物の中の順は，そのまま）:
   - 入出力から，電力の製品（`RawProduct.IsElectricity` が真の製品）を外す．入力の分は `ElectricityKw` に，出力の分は `GeneratedKw` に足す（`ElectricityKw` の初めの値は `RawRecipe.ElectricityKw`）．
   - 同じ側に同じ製品が 2 回あれば，量を足して 1 つにする（位置は最初のもの．`IsRate` は最初のもの）．
   - 出力の量が 0 なら，量は null（決まっていない）．足し合わせる相手に null があれば，null．入力の 0 は 0 のまま．
   - `DurationTicks` が 0 以下のとき: 残った入出力が全部 `IsRate`（1 つも無い場合を含む）なら 600 にする．そうでなければ，そのレシピを入れない（Notes に，建物とレシピの ID を書く）．
   - 入出力が 1 つも無く，`GeneratedKw` も 0 のレシピは入れない（Notes に書く）．
   - ID: 空なら建物の ID．その建物の中で，すでに使った ID と重なるなら，`~2`，`~3`，… を付ける（空いている最小の数）．付け替えたら Notes に書く．
6. レシピが 1 つも残らない建物は入れない（Notes に，入れなかった建物の数と ID を 1 行で書く）．
7. 製品: 残ったレシピの入出力に出てくるものだけ．ID の順（Ordinal）．`RawSnapshot.Products` に無い ID は，ID だけの製品として入れる（`Kind` と `Mod` は空．Notes に書く）．同じ ID が 2 回あれば，先のもの．
8. アイコン: 製品（ID の順）→ 建物（ID の順）の順に，`IconPath` が空でないものへ `IconNameAllocator` で名前を割り当てる．`Icon` にその名前を入れ，`Icons` に `IconRequest(IconPath, 名前)` を足す．`IconPath` が null か空なら `Icon` は null．入れなかった建物と製品には割り当てない．
9. MOD: 順はそのまま．ID が空のものと，2 回目以降の同じ ID は落とす．

- [ ] **Step 1: `ExportNamesTests` を書く**

`FolderNameFor` の `[Theory]`（入力 → 期待）:

| 入力 | 期待 |
|---|---|
| `My Factory` | `My Factory` |
| `工場 その1` | `工場 その1` |
| `A/B:C*D?E"F<G>H\|I\J` | `A_B_C_D_E_F_G_H_I_J` |
| `tab` + U+0009 + `name` | `tab_name` |
| `  spaced  ` | `spaced` |
| `dots...` | `dots` |
| `dot. . ` | `dot` |
| （空文字） | `unknown` |
| `   ` | `unknown` |
| `...` | `unknown` |
| `..\..\evil` | `.._.._evil` |
| `nul` | `_nul` |
| `COM1` | `_COM1` |
| `LPT9.txt` | `_LPT9.txt` |
| `console` | `console` |
| `a` を 150 個 | `a` を 100 個 |
| `a` を 99 個 + U+1F600 + `b` | `a` を 99 個 |
| `a` を 99 個 + `.` + `b` | `a` を 99 個 |

`IconNameAllocator`（1 つのインスタンスに，順に渡す）: `Sample_Ore` → `Sample_Ore.png`／もう一度 `Sample_Ore` → `Sample_Ore~2.png`／`sample_ore` → `sample_ore~3.png`／`A/B` → `A_B.png`／`A:B` → `A_B~2.png`／空文字 → `_.png`／`nul` → `_nul.png`．

`DefaultDatasetsRoot_MatchesTheApp`: `Assert.Equal(DatasetCatalog.DefaultRoot, ExportNames.DefaultDatasetsRoot())`．

- [ ] **Step 2: 落ちるのを見る**

Run: `dotnet test --solution FactoryPlanner.slnx` → コンパイルエラー（`ExportNames` が無い）．

- [ ] **Step 3: `ExportNames.cs` を実装し，通るのを見る**

- [ ] **Step 4: `DatasetAssemblerTests` を書く**

時刻は `new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc)`．データは架空（`SampleSmelter`，`Sample_Ore` など）．テストの中に，`RawSnapshot` を短く作る補助（建物・レシピ・入出力を作る関数．入出力に出てくる製品を `Products` に自動で足す）を置く．1 つのテストで 1 つの決まりを見る:

| テスト | 入力 | 期待 |
|---|---|---|
| `Header_IsCopied` | ゲーム名 `見本のゲーム`，版 `1.0` | `FormatVersion == 1`，`ExportedAtUtc == "2026-01-02T03:04:05Z"`，名前と版が同じ |
| `Header_LocalTime_IsConvertedToUtc` | `DateTimeKind.Local` の時刻 | `ExportedAtUtc` が，その `ToUniversalTime()` を同じ書式にしたもの |
| `Languages_CurrentThenEnglish` | `ja-JP` | `["ja-JP", "en-US"]` |
| `Languages_EnglishOnly` | `en-US` | `["en-US"]` |
| `Languages_Unknown` | 空 | `["und", "en-US"]` |
| `Names_CurrentAndEnglish` | `Name="見本の炉"`，`EnglishName="Sample smelter"`，`ja-JP` | `names` が `ja-JP` と `en-US` の 2 つ |
| `Names_NoEnglish` | `EnglishName` が null と空の両方 | `ja-JP` だけ |
| `Names_EnglishGame` | `en-US`．(a) `Name="Smelter"`，(b) `Name=""` で `EnglishName="Smelter"` | どちらも `en-US` の 1 つだけ |
| `Names_RecipeWithoutName_HasNoNames` | レシピの `Name` も `EnglishName` も空 | `Names.Count == 0` |
| `Buildings_AreSortedById` | `b`，`A`，`a` の順に渡す | `A`，`a`，`b`（Ordinal） |
| `Buildings_DuplicateId_KeepsFirst` | 同じ ID が 2 回（労働者 1 と 2） | 1 つだけで労働者 1．Notes にその ID |
| `Recipes_KeepOrder` | `r2`，`r1` の順 | `r2`，`r1` |
| `Electricity_InputGoesToConsumption` | `ElectricityKw=50`，入力に電力 20 と鉱石 4 | `ElectricityKw == 70`，入力は鉱石だけ |
| `Electricity_OutputGoesToGeneration` | 出力に電力 300 と排気 8 | `GeneratedKw == 300`，出力は排気だけ |
| `Electricity_IsNotAProduct` | 上と同じ | `Products` に電力が無い |
| `Items_SameProductOnSameSide_IsMerged` | 入力に鉱石 4，石炭 1，鉱石 6 | 入力は `鉱石 10`，`石炭 1` の順 |
| `Items_SameProductOnBothSides_StaysSeparate` | 入力に水 4，出力に水 2 | 入力 4，出力 2 |
| `Items_ZeroOutput_IsUnknown` | 出力の量 0 | `Quantity == null` |
| `Items_ZeroOutputMergedWithNumber_IsUnknown` | 出力に同じ製品が 0 と 5 | `Quantity == null` |
| `Items_ZeroInput_StaysZero` | 入力の量 0 | `Quantity == 0` |
| `Items_IsRate_IsCopied` | `IsRate` が真の出力 | `IsRate == true` |
| `Duration_NonPositive_AllRate_Becomes600` | `DurationTicks=0`，入力が `IsRate` の 1 つ，出力が電力 | `DurationTicks == 600`，`GeneratedKw` が入る |
| `Duration_NonPositive_NoItems_Becomes600` | `DurationTicks=-1`，出力が電力だけ | `DurationTicks == 600` |
| `Duration_NonPositive_WithNormalItem_IsSkipped` | `DurationTicks=0`，入力が `IsRate` でない | レシピが無い．Notes にレシピの ID |
| `Recipe_WithNothing_IsSkipped` | 入出力なし，電力なし | レシピが無い．Notes にレシピの ID |
| `RecipeId_Empty_UsesBuildingId` | レシピの ID が空 | ID が建物の ID |
| `RecipeId_Duplicate_GetsSuffix` | `r`，`r`，`r` | `r`，`r~2`，`r~3`．Notes に `r~2` |
| `RecipeId_EmptyAfterSameAsBuilding_GetsSuffix` | 建物 `B` に，ID `B` のレシピと，空の ID のレシピ | `B`，`B~2` |
| `Building_WithoutRecipes_IsOmitted` | レシピ 0 件の建物と，全部飛ばされる建物 | どちらも無い．アイコンの一覧にも無い．Notes に両方の ID |
| `Products_OnlyReferenced_SortedById` | `Products` に使わない製品を混ぜる | 使うものだけ，Ordinal の順 |
| `Products_FromSkippedRecipe_AreOmitted` | 飛ばされるレシピだけが使う製品 | `Products` に無い |
| `Products_MissingInSnapshot_GetsIdOnly` | 入出力にあって `Products` に無い ID | ID だけの製品（`Kind == ""`）．Notes にその ID |
| `Products_KindModNames_AreCopied` | `Kind="fluid"`，`ModId="sample-mod"` | 同じ値 |
| `Icons_AreAllocated_ProductsThenBuildings` | 製品 `Sample_Ore`（絵あり），建物 `SampleSmelter`（絵あり），製品 `Sample_Slag`（絵なし） | `Icon` が `Sample_Ore.png`／`SampleSmelter.png`／null．`Icons` は 2 件で，製品が先 |
| `Icons_Collision_GetsSuffix` | 製品 `Sample_X` と建物 `sample_x`（どちらも絵あり） | `Sample_X.png` と `sample_x~2.png` |
| `Mods_KeepOrder_DropEmptyAndDuplicates` | `b`，空，`a`，`b` | `b`，`a` |
| `Workers_AndUnlocked_AreCopied` | 労働者 8，`IsUnlocked=false`（建物とレシピ） | 同じ値 |
| `RoundTrip_ReaderUnderstandsTheResult` | 建物 2 つ（1 つは発電），製品 3 つ | `DatasetReader.Parse(DatasetJsonWriter.Write(result.Dataset))` で，建物 2・製品 3，レシピの `DurationTicks` と入出力の量，`GeneratedKw`，名前（`Resolve("ja-JP", …)`）が合う |
| `Assemble_IsDeterministic` | 建物と製品の渡す順を逆にした 2 つ | `DatasetJsonWriter.Write` の結果が同じ文字列 |

- [ ] **Step 5: 落ちるのを見る → `DatasetAssembler.cs` を実装する → 通るのを見る**

Run: `dotnet test --solution FactoryPlanner.slnx` → すべて通る．警告 0．

- [ ] **Step 6: コミット**

`feat(export): 読んだ値を dataset.json の形に組み立てる`

---

### Task 3: ファイルの書き込み（重）

**Files:**
- Create: `src/YuukaDev.FactoryPlanner.Export/AtomicFile.cs`，`IconStamp.cs`，`SerialWorker.cs`
- Test: `tests/YuukaDev.FactoryPlanner.Core.Tests/Export/AtomicFileTests.cs`，`IconStampTests.cs`，`SerialWorkerTests.cs`

**Interfaces:**
- Produces:

```csharp
public static class AtomicFile
{
    public const string TempSuffix = ".tmp";
    public const int DefaultAttempts = 5;
    public const int DefaultRetryDelayMilliseconds = 200;
    public static void WriteAllBytes(string path, byte[] bytes);                                             // 既定の回数と間隔で試す
    public static void WriteAllBytes(string path, byte[] bytes, int attempts, int retryDelayMilliseconds);
    public static void WriteAllText(string path, string text);                                               // BOM なしの UTF-8
    public static void WriteAllText(string path, string text, int attempts, int retryDelayMilliseconds);
}

public static class IconStamp
{
    public const string FileName = "icons.stamp";
    public static string Compose(string gameVersion, IEnumerable<KeyValuePair<string, string>> modIdsAndVersions, int iconMaxSide);
    public static bool Matches(string datasetFolder, string stamp);   // ファイルが無い・読めないときは false
    public static void Write(string datasetFolder, string stamp);
    public static void Clear(string datasetFolder);                    // 無ければ何もしない
}

public interface IBackgroundWorker
{
    void Post(Action work);     // 渡した順に，1 つずつ動かす
}

public sealed class SerialWorker : IBackgroundWorker, IDisposable
{
    public SerialWorker(Action<Exception> onError);
    public void Post(Action work);
    public bool WaitUntilIdle(int timeoutMilliseconds);   // 渡した仕事が全部終わったら true
    public void Dispose();
}
```

**`AtomicFile` の決まり:**
- フォルダが無ければ作る．同じフォルダの `<path>.tmp` に書き（前の残りがあれば上書き），ディスクまで流してから閉じる．置き先があれば `File.Replace(tmp, path, null)`，無ければ `File.Move(tmp, path)`．
- `path` が null か空なら，何も書かずに `ArgumentException`．`bytes` / `text` が null なら `ArgumentNullException`．
- 「`.tmp` に書く → 置き換える」をひとまとまりとして，`IOException` か `UnauthorizedAccessException` で失敗したら，`.tmp` を消し（消せなくても構わない），`retryDelayMilliseconds` 待って，合わせて `attempts` 回まで試す（`attempts` が 1 以下なら 1 回だけ）．最後も失敗したら，その例外をそのまま出す．置き先は変えない．`.tmp` は残さない．
- ほかの例外（引数の誤りなど）は，やり直さずに，そのまま出す．
- 裏のスレッドから呼ぶ前提（待つのは `Thread.Sleep` でよい）．

**`IconStamp.Compose` の形:** 行を `\n` でつなぐ（最後に改行なし）．1 行目 `factory-planner-icons 1`，2 行目 `side <iconMaxSide>`，3 行目 `game <gameVersion>`，そのあと MOD ごとに `mod <id> <version>`（ID の順（Ordinal）．同じ ID なら版の順）．`Write` は `AtomicFile.WriteAllText` で書く．`Matches` は，ファイルの中身が `stamp` と同じ文字列のときだけ true（読めなければ false．例外を出さない）．

**`SerialWorker` の決まり:**
- 専用のスレッド 1 本（`IsBackground = true`．名前は `FactoryPlannerExport writer`）で，渡された順に動かす．`Queue<Action>` と `lock` / `Monitor` で作る（Global Constraints の，使ってよい部品）．
- 仕事が例外を出したら `onError` に渡して，次へ進む（`onError` が例外を出しても，止まらない）．
- `Dispose` は待たない（ゲームの終了を止めないため）．新しい仕事を受け付けなくするだけで，すでに渡された仕事は，スレッドが済ませてから終わる．`Dispose` のあとの `Post` は，何もしない（例外も出さない）．`Dispose` を 2 回呼んでもよい．
- `WaitUntilIdle` は，渡された仕事が全部終わる（動いている最中のものも含む）まで待つ．時間切れなら false．テストと，確かめのための入口．

- [ ] **Step 1: `AtomicFileTests` を書く**（`TempFolder` を使う）

| テスト | 期待 |
|---|---|
| `Write_NewFile` | 中身が合う．`.tmp` が残らない |
| `Write_CreatesMissingFolder` | 無いフォルダの中のパスに書ける |
| `Write_ReplacesExisting` | 中身が新しいものになる |
| `WriteAllText_IsUtf8WithoutBom` | 先頭 3 バイトが `EF BB BF` でない．`見本` を書いて読み戻すと同じ |
| `Write_OverwritesStaleTemp` | 先に `<path>.tmp` をごみの中身で置いておく → 書ける．`.tmp` が残らない |
| `Write_WhileReaderHoldsWithShareDelete_Succeeds` | 古い中身は 200 KB（読み手のバッファより大きくする）．置き先を `FileShare.Read \| FileShare.Delete` で開き，先頭を少し読んでから書く → 例外なし．開いていた読み手は，古い中身を最後まで読める（全部が古い中身と一致）．閉じたあと，ファイルは新しい中身 |
| `Write_WhileReaderHoldsWithoutShareDelete_FailsAndKeepsOld` | 置き先を `FileShare.Read` だけで開いたまま，`attempts: 3`，`retryDelayMilliseconds: 10` で書く → `IOException`．閉じたあと，ファイルは古い中身．`.tmp` が残らない |
| `Write_SucceedsOnceReaderLetsGo` | 置き先を `FileShare.Read` だけで開く．別のスレッドが 100 ms 後に閉じる．`attempts: 100`，`retryDelayMilliseconds: 20` で書く → 例外なし．新しい中身（タイミングに依存する．3 回動かして見る） |
| `Write_AttemptsBelowOne_TriesOnce` | `attempts: 0` で新しいファイルに書く → 書ける |
| `Write_OtherException_IsNotRetried` | `path` が空文字 → `ArgumentException`（すぐに出る．待たない） |

- [ ] **Step 2: `IconStampTests` を書く**

| テスト | 期待 |
|---|---|
| `Compose_Format` | 版 `1.0`，MOD `[("b","2"),("a","1")]`，128 → `"factory-planner-icons 1\nside 128\ngame 1.0\nmod a 1\nmod b 2"` |
| `Compose_IgnoresModOrder` | MOD の順を変えても同じ |
| `Compose_DiffersByVersionAndSide` | ゲームの版，MOD の版，長辺のどれを変えても違う |
| `Matches_NoFile_IsFalse` | 印が無いフォルダ，無いフォルダ → false |
| `Write_ThenMatches` | 書いた印と同じ → true，違う印 → false |
| `Clear_RemovesStamp` | 消したあと false．2 回目の `Clear` も例外なし |

- [ ] **Step 3: `SerialWorkerTests` を書く**（待つのは `ManualResetEventSlim` と `WaitUntilIdle(5000)`．`Thread.Sleep` で合わせない）

| テスト | 期待 |
|---|---|
| `Post_RunsInOrder_OnAnotherThread` | 100 個渡す → 渡した順に動く．動いたスレッドは呼び出し側と違う |
| `Post_ExceptionGoesToOnError_AndWorkContinues` | 2 つ目が例外 → `onError` がその例外を受ける．3 つ目も動く |
| `OnErrorThrows_WorkContinues` | `onError` 自身が例外 → 次の仕事も動く |
| `Post_AfterDispose_IsIgnored` | 例外なし．動かない |
| `Dispose_DoesNotWait_AndFinishesPostedWork` | 仕事を 1 つ止めておき，あとから 5 つ渡して `Dispose` → `Dispose` はすぐ戻る（止めたままでも戻る）．止めを外すと，6 つとも動く（`WaitUntilIdle(5000)` が true） |
| `Dispose_Twice_IsFine` | 例外なし |
| `WaitUntilIdle_TimesOut_WhileWorkRuns` | 仕事を止めたまま `WaitUntilIdle(50)` → false．外すと `WaitUntilIdle(5000)` → true |

- [ ] **Step 4: 落ちるのを見る → 3 つを実装する → 通るのを見る**

Run: `dotnet test --solution FactoryPlanner.slnx` → すべて通る．警告 0．
`SerialWorkerTests` と `Write_SucceedsOnceReaderLetsGo` だけ，あと 2 回動かして，3 回とも通るのを見る（タイミングに依存するため）．

- [ ] **Step 5: コミット**

`feat(export): 置き換えで書くファイルの書き込みと，アイコンの印，裏で順に動かす係を足す`

---

### Task 4: 書き出しの進行と，報告（重）

**Files:**
- Create: `src/YuukaDev.FactoryPlanner.Export/ExportPump.cs`，`ExportReport.cs`
- Test: `tests/YuukaDev.FactoryPlanner.Core.Tests/Export/ExportPumpTests.cs`，`ExportTestDoubles.cs`

**Interfaces:**
- Consumes: Task 2 の `DatasetAssembler` / `ExportNames` / `IconRequest`，Task 3 の `AtomicFile` / `IconStamp` / `IBackgroundWorker` / `SerialWorker`，`DatasetJsonWriter.Write`，`DatasetFields.FileName` / `IconsFolder`．
- Produces:

```csharp
public interface IExportHost
{
    RawSnapshot ReadSnapshot();               // メインスレッドで呼ばれる．ゲームの値を読む
    byte[]? RenderIcon(string sourcePath);    // メインスレッドで呼ばれる．PNG にする．絵が無ければ null
    void Info(string message);                // メインスレッドで呼ばれる
    void Error(Exception exception, string message);
}

public sealed class ExportPumpOptions
{
    public const int DefaultIconMaxSide = 128;
    public string DatasetsRoot { get; set; } = "";
    public int QuietMilliseconds { get; set; } = 3000;
    public int IconsPerFrame { get; set; } = 2;
    public int MaxConsecutiveIconFailures { get; set; } = 10;
    public int IconMaxSide { get; set; } = DefaultIconMaxSide;      // 印に入れる値．絵を縮めるのは IExportHost の側
    public int WriteAttempts { get; set; } = AtomicFile.DefaultAttempts;                          // dataset.json，印，報告を書くとき
    public int WriteRetryDelayMilliseconds { get; set; } = AtomicFile.DefaultRetryDelayMilliseconds;
    public Func<DateTime> UtcNow { get; set; } = () => DateTime.UtcNow;
}

public sealed class ExportPump
{
    public ExportPump(ExportPumpOptions options, IExportHost host, IBackgroundWorker worker);
    public void NotifyUnlockChanged();           // どのスレッドから呼んでもよい．数を 1 増やすだけ
    public void OnFrame(long nowMilliseconds);   // メインスレッドから，毎フレーム呼ぶ．例外を外へ出さない
    public void Stop();                          // どのスレッドから呼んでもよい．印を立てるだけ．以後は何もしない
    public bool IsIdle { get; }                  // 1 回目の書き出しを始めたあとで，進行中の書き出しも，アイコンも，待っている変化も無い
}

public static class ExportReport
{
    public const string FileName = "export-report.txt";
    // ほかのメンバー（文を組み立てる関数など）は，実装で決めてよい
}
```

**進行の決まり:**

状態は 3 つ: 「何もしていない」「`dataset.json` を書いている（裏の仕事の終わりを待っている）」「アイコンを書いている」．同時に 1 つ．

`OnFrame(now)` は，この順に行う:
1. 止まっていれば，何もしない．
2. 裏からの知らせを，全部取り出して実行する（下の「受け渡し」）．
3. 解放の変化の数（`NotifyUnlockChanged` が増やす）が，前に見た数と違えば，「最後の変化」の時刻を `now` にする．
4. 「アイコンを書いている」なら，アイコンを進める（下）．
5. 「何もしていない」なら: まだ 1 回も書き出しを始めていなければ，始める．そうでなく，まだ書き出していない変化があり，`now` −「最後の変化」が `QuietMilliseconds` 以上なら，始める．

書き出しを始める:
- その時点までに見た変化を「書き出した」ことにする（読み取りや書き込みに失敗しても，次の変化が来るまでは，やり直さない）．
- メインスレッドで `host.ReadSnapshot()`（かかった時間を測る）と `options.UtcNow()`．読めなければ（例外），`host.Error` を呼んで「何もしていない」のまま．
- 「`dataset.json` を書いている」にして，裏に仕事を渡す: 組み立て（`DatasetAssembler.Assemble`）→ `dataset.json` を書く → （アイコンを付ける回なら）アイコンの対象を決める → 報告を書く → 結果を知らせる．
- 知らせを受けたら（`OnFrame` の 2）: 成功なら `host.Info`．アイコンを付ける回で，成功なら「アイコンを書いている」に，それ以外は「何もしていない」にする．失敗なら `host.Error` を呼んで「何もしていない」にする．

置き場所: `Path.Combine(DatasetsRoot, ExportNames.FolderNameFor(snapshot.GameName))`．その下に `dataset.json`，`icons\<名前>`，`icons.stamp`，`export-report.txt`．`DatasetsRoot` が空か，絶対パス（`Path.IsPathRooted`）でなければ，コンストラクタが `ArgumentException` を出す（相対パスだと，ゲームのフォルダの中に書いてしまうため）．`options` / `host` / `worker` が null なら `ArgumentNullException`．

アイコン:
- 付けるのは，この `ExportPump` で `dataset.json` を初めて書けた回だけ（ふつうは 1 回目．1 回目が読めない・書けないときは，次に書けた回）．アイコンを途中でやめても，やり直さない（次にゲームを読み込んだときに，やり直す）．
- 対象を決める（裏で）: 印（`IconStamp.Compose(dataset.GameVersion, dataset.Mods の Id と Version, options.IconMaxSide)`）を，置いてある印と比べる．違えば，印を消して，全部のアイコン（`AssembledDataset.Icons`）を対象にする．同じなら，ファイルが無いものだけを対象にする（あるものは「すでにあった」に数える）．
- 進める: `OnFrame` 1 回につき，`host.RenderIcon` を `IconsPerFrame` 回まで呼ぶ（`null` を返した分も，回数に数える）．返ったバイト列は，裏で `icons\<名前>` に書く（1 回だけ試す．`AtomicFile` の `attempts` は 1）．`null` は「絵が無い」（失敗ではない）．
- `host.RenderIcon` の例外は「失敗」．例外が `MaxConsecutiveIconFailures` 回続いたら，残りをやめて，`host.Error` を 1 回呼ぶ（渡す例外は，最後のもの．例外でなかった 1 個で，続いた数は 0 に戻る）．裏で書くときの失敗も「失敗」に数えるが，続いた数には入れない．
- 対象を全部済ませるか，途中でやめたら，裏に仕事を渡す: 途中でやめていなければ印を書く → 報告を書き直す → 結果を知らせる．知らせを受けたら，`host.Info` を 1 回呼んで（途中でやめたときは呼ばない），「何もしていない」にする．対象が 0 個でも，同じ流れ（すぐ終わる）．

受け渡し:
- メインスレッドの状態は，`OnFrame` の中だけで変える．`NotifyUnlockChanged` は数を 1 増やすだけ（`Interlocked`），`Stop` は印を立てるだけ（`volatile`）．
- 裏からの知らせは，`lock` で守った列（`Queue<Action>`）に入れ，`OnFrame` の 2 で取り出して実行する．
- 「書いた」「すでにあった」「絵が無い」「失敗」の数と，失敗の中身は，裏の仕事の中だけで変える（メインスレッドは，数えるための仕事を裏に渡す）．メインスレッドに知らせるときは，その時点の値の写しを渡す．
- 裏の仕事は，全体を `try` で包み，例外は知らせに変える（`SerialWorker` の `onError` には頼らない）．
- `host.Info` / `host.Error` が例外を出しても，`OnFrame` の外へ出さず，進行も止めない．
- `Stop` のあとは，`OnFrame` も `NotifyUnlockChanged` も何もしない．裏に渡してある仕事は，そのまま済ませる．

**ログの文（`host.Info` / `host.Error` に渡す文字列）:**
- 成功: `FactoryPlannerExport: 書き出しました（建物 {b}，レシピ {r}，製品 {p}．読み取り {x} ms，書き込み {y} ms）: {フォルダ}`
- 読めない: `FactoryPlannerExport: ゲームの値を読めませんでした．この回の書き出しをあきらめます．`
- 書けない: `FactoryPlannerExport: 書き出しに失敗しました．前回のデータは，そのまま残っています．`
- アイコンが済んだ: `FactoryPlannerExport: アイコンを書きました（書いた {w}，すでにあった {e}，絵が無い {m}，失敗 {f}）`
- アイコンをやめた: `FactoryPlannerExport: アイコンの書き出しを途中でやめました（続けて {n} 回失敗）．`

**報告のファイル（`export-report.txt`．BOM なしの UTF-8，改行は `\r\n`）:**

```
Factory Planner Export の報告
時刻（UTC）: 2026-01-02T03:04:05Z
ゲーム: 見本のゲーム（1.0）
言語: ja-JP, en-US
MOD: 2 個
建物: 3 個
レシピ: 5 件
製品: 7 個
読み取り: 12 ms
組み立てと書き込み: 34 ms
アイコン: 書いた 9，すでにあった 0，絵が無い 1，失敗 0

[読み取りで分かったこと]
（なし）

[組み立てで分かったこと]
（なし）

[アイコンで分かったこと]
（なし）
```

- 「アイコン:」の行は，まだ終わっていなければ `まだ書いていません`，途中でやめたら数のあとに `（途中でやめました）`．解放の変化での書き直しでは，直前のアイコンの結果をそのまま書く．
- 3 つの見出しの下は，`RawSnapshot.Notes`，`AssembledDataset.Notes`，アイコンの失敗（製品や建物のファイル名と，例外の型と文．最大 20 件）を 1 行ずつ．無ければ `（なし）`．
- 報告を書けなくても，書き出しは成功として扱う．

- [ ] **Step 1: `ExportTestDoubles.cs` を書く**

- `FakeHost : IExportHost`: 返す `RawSnapshot`（差し替えられる），`ReadCount`，読むと例外を出す切り替え，`RenderIcon` の動き（既定は，場所の文字列から決まる数バイトを返す．場所ごとに `null` や例外を指定できる），`RenderedPaths`，`Infos`，`Errors`．
- `InlineWorker : IBackgroundWorker`: `Post` された仕事を，その場で動かす．
- `ManualWorker : IBackgroundWorker`: `Post` された仕事をためる．`RunAll()` で順に動かす．
- 見本の `RawSnapshot` を作る関数（建物 2 つ，製品 3 つ，アイコンつき．架空のデータ）．

- [ ] **Step 2: `ExportPumpTests` を書く**（置き場所は `TempFolder`．時刻は `OnFrame` に渡す数で進める）

| テスト | 手順 | 期待 |
|---|---|---|
| `FirstFrame_WritesDataset` | `OnFrame(0)` を数回 | `<root>\<ゲーム名>\dataset.json` がある．`DatasetReader.Read(フォルダ)` で読め，建物の数が合う．`DatasetCatalog.List(root)` に 1 件 |
| `FirstFrame_ReadsOnce` | `OnFrame` を 10 回 | `ReadCount == 1` |
| `Success_LogsOnce` | 同上 | 「書き出しました」が 1 件．建物・レシピ・製品の数が入っている |
| `ExportedAt_ComesFromOptions` | `UtcNow` を固定 | `exportedAtUtc` がその時刻 |
| `GameName_IsSanitizedForFolder` | ゲーム名 `A/B:C` | フォルダは `A_B_C`．`root` の外に何もできない |
| `EmptyGameName_UsesUnknown` | ゲーム名が空 | フォルダは `unknown` |
| `Constructor_RejectsEmptyOrRelativeRoot` | `DatasetsRoot` が空文字，`datasets`（相対パス） | どちらも `ArgumentException`．何も書かれない |
| `Icons_AFewPerFrame` | アイコン 5 個，`IconsPerFrame = 2` | `OnFrame` 1 回あたりの `RenderIcon` の回数は，どれも 2 以下．0 でない回を順に並べると 2，2，1．`icons\` に 5 個．中身が `FakeHost` の返したバイト列 |
| `Icons_Done_WritesStampAndLogs` | 同上 | `icons.stamp` がある．「アイコンを書きました（書いた 5，…）」が 1 件．`IsIdle` |
| `Icons_SecondRun_SkipsExisting` | 同じフォルダで，新しい `ExportPump` | `RenderIcon` は 0 回．「すでにあった 5」 |
| `Icons_SecondRun_RendersMissingOnly` | 1 回目のあと，PNG を 1 つ消す | `RenderIcon` は 1 回（その 1 つ） |
| `Icons_CompositionChanged_RendersAll` | 2 回目は MOD の版を変える | `RenderIcon` は 5 回 |
| `Icons_Null_IsNotFailure` | 1 つが `null` | そのファイルは無い．`dataset.json` の `icon` には名前がある．印は書かれる．「絵が無い 1，失敗 0」 |
| `Icons_OneThrows_OthersWritten` | 1 つが例外 | ほかの 4 つはある．印は書かれる．「失敗 1」．次の実行で，その 1 つだけ `RenderIcon` |
| `Icons_ManyThrow_Aborts` | 全部が例外，`MaxConsecutiveIconFailures = 3`，アイコン 10 個 | `RenderIcon` は 3 回で止まる．「途中でやめました」の `Error` が 1 件だけ．「アイコンを書きました」の `Info` は無い．印は無い．`dataset.json` はある．`IsIdle` |
| `Icons_Aborted_NotRetriedInSameSession` | 上の続きで，知らせて，静かになるまで進める | `ReadCount == 2`（`dataset.json` は書き直される）．`RenderIcon` の回数は増えない |
| `Icons_FailureThenSuccess_ResetsTheStreak` | 例外，例外，成功，例外，例外，成功 … の順，`MaxConsecutiveIconFailures = 3` | 途中でやめない（全部に `RenderIcon` が呼ばれる）．印は書かれる |
| `Icons_WriteFails_CountsAsFailure_AndContinues` | 先に `icons\<1 つの名前>` を，フォルダとして作っておく | ほかのアイコンは書かれる．「失敗 1」．印は書かれる．`Error` は呼ばれない |
| `UnlockChange_WaitsForQuiet` | 1 回目が済んだあと，`NotifyUnlockChanged()`，`OnFrame(1000)`，…，`OnFrame(3999)` | `ReadCount` はまだ 1．`OnFrame(4000)` で 2 |
| `UnlockChange_Burst_ExtendsWait` | `OnFrame(1000)` の前と `OnFrame(3000)` の前に知らせる | `OnFrame(5999)` まで 1．`OnFrame(6000)` で 2 |
| `UnlockChange_WritesDatasetOnly` | 上の続き | `RenderIcon` の回数が増えない．`dataset.json` は新しい `RawSnapshot` の中身（建物を 1 つ足しておく） |
| `UnlockChange_DuringWrite_ExportsOnceAfter` | `ManualWorker`．1 回目の書き込みを止めたまま知らせ，`QuietMilliseconds` 以上進める | `RunAll()` の前は `ReadCount == 1`．`RunAll()` のあとの `OnFrame` で 2．そのあと進めても 2 のまま |
| `UnlockChange_DuringIcons_ExportsAfterIcons` | アイコン 5 個，`IconsPerFrame = 1`．アイコンの 1 個目のあとに知らせ，`OnFrame` のたびに時刻を 5000 ずつ進める | アイコンを 5 個とも書き終えるまで `ReadCount == 1`．そのあと `OnFrame` を数回呼ぶと 2 |
| `UnlockChange_BeforeFirstFrame_IsCoveredByFirstExport` | 最初の `OnFrame` の前に知らせる | 1 回目のあと，時刻を進めても `ReadCount == 1` |
| `ReadFails_LogsAndRetriesOnNextChange` | 1 回目の読み取りが例外 | 「読めませんでした」が 1 件．ファイルは無い．毎フレーム読み直さない（`ReadCount == 1`）．例外をやめて知らせる → 静かになったあと書かれ，アイコンも書かれる |
| `WriteFails_KeepsOldFile` | `WriteAttempts = 1`．1 回目のあと，`dataset.json` を `FileShare.Read` だけで開いたまま，知らせて進める | 「書き出しに失敗しました」が 1 件．閉じたあとの中身は古いまま．`.tmp` が残らない．もう一度知らせて進めると，新しくなる |
| `FirstWriteFails_IconsComeWithNextExport` | `WriteAttempts = 1`．先に，置き先に `dataset.json` を置いて `FileShare.Read` だけで開いておく．1 回目の `OnFrame` のあと閉じ，知らせて進める | 1 回目は「書き出しに失敗しました」で，`RenderIcon` は 0 回．2 回目で `dataset.json` が新しくなり，アイコンも書かれる |
| `WriteOptions_AreUsed` | `WriteAttempts = 3`，`WriteRetryDelayMilliseconds = 10`．`dataset.json` を `FileShare.Read` だけで開いたまま書かせる（`InlineWorker`） | 失敗する（3 回試して，あきらめる）．`OnFrame` は例外を出さない |
| `Report_IsWritten` | Notes を 1 行入れた `RawSnapshot` | `export-report.txt` に，その行と，`建物: 2 個` と，アイコンの数の行がある |
| `Stop_DoesNothingAfter` | `Stop()` のあと `NotifyUnlockChanged()` と `OnFrame` | `ReadCount` が増えない．例外なし |
| `HostInfoThrows_DoesNotEscape` | `Info` が例外を出す `FakeHost` | `OnFrame` から例外が出ない |
| `RealWorker_EndToEnd` | `SerialWorker` を使い，`IsIdle` になるまで `OnFrame` を回す（1 ms ずつ待つ．上限 10 秒） | `dataset.json`，PNG 5 個，印，報告がある |

- [ ] **Step 3: 落ちるのを見る → `ExportReport.cs` と `ExportPump.cs` を実装する → 通るのを見る**

Run: `dotnet test --solution FactoryPlanner.slnx` → すべて通る．警告 0．
`RealWorker_EndToEnd` だけ，あと 2 回動かして，3 回とも通るのを見る．

- [ ] **Step 4: 壊して確かめる（2 か所まで）**

最初から通ってしまったテストがあれば，そのうち大事な 2 つ（例: 「同時に 2 つ読まない」「置き換えに失敗したら古いファイルが残る」）について，製品のコードを 1 行壊して，そのテストが落ちるのを見て，戻す．

- [ ] **Step 5: コミット**

`feat(export): 書き出しの進行と，報告のファイルを足す`

---

### Task 5: MOD の本体（重．テストは書けないので，ビルドとレビューで確かめる）

**Files:**
- Modify: `mod/FactoryPlannerExport/FactoryPlannerExportMod.cs`（骨組みを置き換える）
- Create: `mod/FactoryPlannerExport/GameReader.cs`，`IconRenderer.cs`，`ModExportHost.cs`

**Interfaces:**
- Consumes: `ExportPump` / `ExportPumpOptions` / `IExportHost`（Task 4），`SerialWorker`（Task 3），`ExportNames.DefaultDatasetsRoot()`（Task 2），`RawSnapshot` と仲間（Task 1），`DatasetFields` の `ModKind…` / `ProductKind…`．

この 4 つのファイルは，ここに書いたとおりにする．計画を書いたときに，Task 2〜4 の型を形だけの代わりに置いて，本体の DLL を参照した net48 のビルドが，警告 0・エラー 0 で通ることを確かめてある（2026-12-28．ゲームの中では，まだ動かしていない）．本体の型に触る処理は，`[MethodImpl(MethodImplOptions.NoInlining)]` を付けた別のメソッドに置き，`try` の中から呼ぶ（本体の更新でメンバーが無くなったときの例外は，それを使うメソッドを初めて呼ぶときに出るため）．

- [ ] **Step 1: `GameReader.cs` を書く**

```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Mafi;
using Mafi.Base.Prototypes.Machines.PowerGenerators;
using Mafi.Collections.ImmutableCollections;
using Mafi.Collections.ReadonlyCollections;
using Mafi.Core;
using Mafi.Core.Entities;
using Mafi.Core.Factory.Machines;
using Mafi.Core.Factory.NuclearReactors;
using Mafi.Core.Factory.Recipes;
using Mafi.Core.Game;
using Mafi.Core.Mods;
using Mafi.Core.Products;
using Mafi.Core.Prototypes;
using Mafi.Localization;
using YuukaDev.FactoryPlanner.DatasetFormat;
using YuukaDev.FactoryPlanner.Export;

namespace YuukaDev.FactoryPlanner.ExportMod;

/// <summary>
/// ゲームの値を読んで，自前の入れ物（<see cref="RawSnapshot"/>）に写す．本体の建物・レシピ・製品の型に触るのは，ここだけ．
/// メインスレッドから呼ぶ．読むだけで，ゲームの状態は変えない．
/// </summary>
/// <remarks>
/// 本体の型に触る処理は，1 つずつ別のメソッドに分けて，インライン展開を止めてある．
/// 本体の更新でメンバーが無くなったときの例外は，それを使うメソッドを初めて呼ぶときに出るので，
/// 呼ぶ側の try で受けられるようにするため．
/// </remarks>
internal sealed class GameReader
{
    private readonly DependencyResolver _resolver;
    private readonly ImmutableArray<IMod> _allMods;
    private RawSnapshot _snapshot = new RawSnapshot();
    private Dictionary<string, RawProduct> _products = new Dictionary<string, RawProduct>(StringComparer.Ordinal);
    private Dictionary<string, ModManifest> _modsSeen = new Dictionary<string, ModManifest>(StringComparer.Ordinal);
    private List<string> _absoluteRecipes = new List<string>();
    private bool _englishFailed;

    /// <param name="resolver">ゲームの部品を取り出す入口．</param>
    /// <param name="allMods">そのゲームで有効な MOD の一覧．受け取れていなければ，既定値のままでよい．</param>
    public GameReader(DependencyResolver resolver, ImmutableArray<IMod> allMods)
    {
        _resolver = resolver;
        _allMods = allMods;
    }

    /// <summary>
    /// いまのゲームの値を読む．機械を読めなければ，例外を出す（その回の書き出しをあきらめる）．
    /// ほかの項目は，読めなかったことを <see cref="RawSnapshot.Notes"/> に書いて続ける．
    /// </summary>
    public RawSnapshot Read()
    {
        _snapshot = new RawSnapshot();
        _products = new Dictionary<string, RawProduct>(StringComparer.Ordinal);
        _modsSeen = new Dictionary<string, ModManifest>(StringComparer.Ordinal);
        _absoluteRecipes = new List<string>();
        _englishFailed = false;

        ProtosDb protos = ResolveProtos();
        Step("ゲームの名前", ReadGameName);
        Step("ゲームの版", ReadGameVersion);
        Step("表示言語", ReadLanguage);
        ReadMachines(protos);
        Step("発電まわりの建物", () => ReadPowerBuildings(protos));
        Step("入れなかった建物の一覧", () => NoteOtherBuildings(protos));
        Step("MOD の一覧", ReadMods);

        if (_absoluteRecipes.Count > 0)
        {
            _snapshot.Notes.Add("画面で 1 回ぶんの量を見せる印が付いたレシピ（量の計算には使っていない）: " + string.Join(", ", _absoluteRecipes));
        }

        _snapshot.Products.AddRange(_products.Values);
        return _snapshot;
    }

    private void Step(string what, Action read)
    {
        try
        {
            read();
        }
        catch (Exception ex)
        {
            _snapshot.Notes.Add(what + "を読めませんでした: " + ex.GetType().Name + ": " + ex.Message);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private ProtosDb ResolveProtos() => _resolver.Resolve<ProtosDb>();

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void ReadGameName()
    {
        Option<GameNameConfig> config = _resolver.TryResolve<GameNameConfig>();
        if (config.HasValue)
        {
            _snapshot.GameName = config.Value.GameName ?? "";
        }
        else
        {
            _snapshot.Notes.Add("ゲームの名前を取れませんでした（フォルダの名前は unknown になります）．");
        }
    }

    // 版の文字列は定数．そのまま参照すると，ビルドしたときの値が焼き込まれるので，実行時に読む
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void ReadGameVersion() =>
        _snapshot.GameVersion = typeof(GameVersion).GetField("FULL_VERSION")?.GetValue(null) as string ?? "";

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void ReadLanguage() => _snapshot.Language = LocalizationManager.CurrentLangInfo.CultureInfoId ?? "";

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void ReadMachines(ProtosDb protos)
    {
        foreach (MachineProto proto in protos.All<MachineProto>())
        {
            if (!proto.IsAvailable)
            {
                continue;
            }

            RawBuilding building = NewBuilding(proto, proto.Costs.Workers, proto.IconPath);
            IIndexable<MachineRecipeBinding> bindings = proto.RecipeBindings;
            for (int i = 0; i < bindings.Count; i++)
            {
                if (bindings[i].Recipe.IsAvailable)
                {
                    building.Recipes.Add(ReadMachineRecipe(proto, bindings[i]));
                }
            }

            _snapshot.Buildings.Add(building);
        }
    }

    // 入れる入出力は，本体が画面に出す条件と同じにする（隠すものと，リサイクル品の出力を除く）．量には，その機械での倍率を掛ける
    [MethodImpl(MethodImplOptions.NoInlining)]
    private RawRecipe ReadMachineRecipe(MachineProto machine, MachineRecipeBinding binding)
    {
        RecipeProto recipe = binding.Recipe;
        var raw = new RawRecipe
        {
            Id = recipe.Id.Value ?? "",
            Name = recipe.Strings.Name.TranslatedString ?? "",
            EnglishName = English(recipe),
            IsUnlocked = recipe.IsUnlocked,
            DurationTicks = binding.Duration.Ticks,
            DestroyReason = recipe.ProductsDestroyReason.ToString(),
            ElectricityKw = machine.GetPowerRequired(recipe).Value,
        };

        foreach (RecipeInput input in recipe.AllInputs)
        {
            if (!input.HideInUi)
            {
                raw.Inputs.Add(Item(input.Product, (long)input.Quantity.Value * binding.Multiplier));
            }
        }

        ProductProto? recyclables = recipe.RecyclablesOutput.ValueOrNull?.Product;
        foreach (RecipeOutput output in recipe.AllOutputs)
        {
            if (!output.HideInUi && output.Product != recyclables)
            {
                raw.Outputs.Add(Item(output.Product, (long)output.Quantity.Value * binding.Multiplier));
            }
        }

        return raw;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void ReadPowerBuildings(ProtosDb protos)
    {
        foreach (NuclearReactorProto reactor in protos.All<NuclearReactorProto>())
        {
            IIndexable<IRecipeForUi> recipes = reactor.Recipes;
            var list = new List<IRecipeForUi>();
            for (int i = 0; i < recipes.Count; i++)
            {
                list.Add(recipes[i]);
            }

            AddUiBuilding(reactor, list);
        }

        foreach (ElectricityGeneratorFromMechPowerProto generator in protos.All<ElectricityGeneratorFromMechPowerProto>())
        {
            AddUiBuilding(generator, new IRecipeForUi[] { generator.Recipe });
        }

        foreach (ElectricityGeneratorFromProductProto generator in protos.All<ElectricityGeneratorFromProductProto>())
        {
            AddUiBuilding(generator, new IRecipeForUi[] { generator.Recipe });
        }

        foreach (MechPowerGeneratorFromProductProto turbine in protos.All<MechPowerGeneratorFromProductProto>())
        {
            AddUiBuilding(turbine, new IRecipeForUi[] { turbine.Recipe });
        }
    }

    // 機械以外の建物は，画面用のレシピから取る．解放済みかどうかは，建物と同じにする
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AddUiBuilding(Proto proto, IEnumerable<IRecipeForUi> recipes)
    {
        if (!proto.IsAvailable)
        {
            return;
        }

        int workers = proto is IEntityProto entity ? entity.Costs.Workers : 0;
        string? iconPath = proto is IProtoWithIcon withIcon ? withIcon.IconPath : null;
        int consumedKw = proto is IProtoWithPowerConsumption consumer ? consumer.ElectricityConsumed.Value : 0;
        RawBuilding building = NewBuilding(proto, workers, iconPath);

        foreach (IRecipeForUi recipe in recipes)
        {
            RecipeProto? source = recipe.SourceRecipe.ValueOrNull;
            var raw = new RawRecipe
            {
                Id = recipe.Id.Value ?? "",
                Name = source == null ? "" : source.Strings.Name.TranslatedString ?? "",
                EnglishName = source == null ? null : English(source),
                IsUnlocked = building.IsUnlocked,
                DurationTicks = recipe.Duration.Ticks,
                DestroyReason = source == null ? "" : source.ProductsDestroyReason.ToString(),
                ElectricityKw = consumedKw,
            };

            foreach (RecipeInput input in recipe.AllUserVisibleInputs)
            {
                raw.Inputs.Add(Item(input.Product, input.Quantity.Value));
            }

            foreach (RecipeOutput output in recipe.AllUserVisibleOutputs)
            {
                raw.Outputs.Add(Item(output.Product, output.Quantity.Value));
            }

            if (recipe.DoNotNormalize)
            {
                _absoluteRecipes.Add(building.Id + "/" + raw.Id);
            }

            building.Recipes.Add(raw);
        }

        _snapshot.Buildings.Add(building);
    }

    // 画面用のレシピを持つのに，読んでいない建物の型と数を，報告に残す
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void NoteOtherBuildings(ProtosDb protos)
    {
        var counts = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (Proto proto in protos.All<Proto>())
        {
            bool hasUiRecipes = proto is IProtoWithUiRecipes || proto is IProtoWithUiRecipe;
            bool isRead = proto is MachineProto || proto is NuclearReactorProto || proto is ElectricityGeneratorFromMechPowerProto
                || proto is ElectricityGeneratorFromProductProto || proto is MechPowerGeneratorFromProductProto;
            if (!hasUiRecipes || isRead || !proto.IsAvailable)
            {
                continue;
            }

            string name = proto.GetType().Name;
            counts.TryGetValue(name, out int count);
            counts[name] = count + 1;
        }

        if (counts.Count > 0)
        {
            _snapshot.Notes.Add("画面用のレシピを持つが，入れていない建物の型: " + string.Join(", ", counts.Select(pair => pair.Key + "×" + pair.Value)));
        }
    }

    // 有効な MOD の全部（本体と DLC を含む）．一覧を受け取れていなければ，読んだ建物と製品から集める
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void ReadMods()
    {
        if (_allMods.IsValid && _allMods.Length > 0)
        {
            foreach (IMod mod in _allMods)
            {
                AddMod(mod.Manifest);
            }

            return;
        }

        _snapshot.Notes.Add("MOD の一覧は，読んだ建物と製品から集めました（何も足していない MOD は出ません）．");
        foreach (ModManifest manifest in _modsSeen.Values.OrderBy(manifest => manifest.Id, StringComparer.Ordinal))
        {
            AddMod(manifest);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AddMod(ModManifest manifest) =>
        _snapshot.Mods.Add(new RawMod
        {
            Id = manifest.Id ?? "",
            DisplayName = manifest.DisplayName ?? "",
            Version = manifest.Version.ToString(),
            Kind = manifest.IsCoreMod ? DatasetFields.ModKindCore
                : manifest.IsDlcMod ? DatasetFields.ModKindDlc
                : manifest.IsThirdParty ? DatasetFields.ModKindThirdParty
                : "",
        });

    [MethodImpl(MethodImplOptions.NoInlining)]
    private RawBuilding NewBuilding(Proto proto, int workers, string? iconPath) =>
        new RawBuilding
        {
            Id = proto.Id.Value ?? "",
            ModId = ModIdOf(proto),
            IconPath = iconPath,
            IsUnlocked = proto.IsUnlockedAndAvailable,
            Workers = workers,
            Name = proto.Strings.Name.TranslatedString ?? "",
            EnglishName = English(proto),
        };

    // 「月あたりに直さない」は，製品の印を見る．機械的な動力は，印が無くても直さない（単位が kW の値のため）
    [MethodImpl(MethodImplOptions.NoInlining)]
    private RawItem Item(ProductProto product, long quantity)
    {
        string id = product.Id.Value ?? "";
        if (!_products.ContainsKey(id))
        {
            _products.Add(id, new RawProduct
            {
                Id = id,
                Kind = KindOf(product),
                ModId = ModIdOf(product),
                IconPath = product.IconPath,
                Name = product.Strings.Name.TranslatedString ?? "",
                EnglishName = English(product),
                IsElectricity = product.Id == IdsCore.Products.Electricity,
            });
        }

        return new RawItem
        {
            ProductId = id,
            Quantity = quantity,
            IsRate = product.DoNotNormalize || product.Id == IdsCore.Products.MechanicalPower,
        };
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static string KindOf(ProductProto product) => product switch
    {
        CountableProductProto => DatasetFields.ProductKindCountable,
        LooseProductProto => DatasetFields.ProductKindLoose,
        MoltenProductProto => DatasetFields.ProductKindMolten,
        FluidProductProto => DatasetFields.ProductKindFluid,
        VirtualProductProto => DatasetFields.ProductKindVirtual,
        _ => "",
    };

    [MethodImpl(MethodImplOptions.NoInlining)]
    private string ModIdOf(Proto proto)
    {
        IMod mod = proto.Mod;
        if (mod == null)
        {
            return "";
        }

        ModManifest manifest = mod.Manifest;
        string id = manifest.Id ?? "";
        _modsSeen[id] = manifest;
        return id;
    }

    // 英語の原文．1 回でも失敗したら，以後は取らない（製品や建物の数だけ例外を出さないため）
    private string? English(Proto proto)
    {
        if (_englishFailed)
        {
            return null;
        }

        try
        {
            return EnglishCore(proto);
        }
        catch (Exception ex)
        {
            _englishFailed = true;
            _snapshot.Notes.Add("英語の名前を取れませんでした（以後は取りません）: " + ex.GetType().Name + ": " + ex.Message);
            return null;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static string? EnglishCore(Proto proto) => LocalizationManager.GetUsEnStringFor(proto.Strings.Name);
}
```

- [ ] **Step 2: `IconRenderer.cs` を書く**

```csharp
using System;
using System.Runtime.CompilerServices;
using Mafi;
using Mafi.Unity;
using UnityEngine;
using YuukaDev.FactoryPlanner.Export;

namespace YuukaDev.FactoryPlanner.ExportMod;

/// <summary>
/// ゲームの中の絵を，PNG のバイト列にする．メインスレッドから呼ぶ．
/// 使うのは，本体の絵の置き場（<see cref="AssetsDb"/>）の公開の入口と，Unity の公開の機能だけ．
/// </summary>
internal sealed class IconRenderer
{
    private readonly AssetsDb _assets;

    private IconRenderer(AssetsDb assets) => _assets = assets;

    /// <summary>用意できなければ null（アイコンなしで続ける）．</summary>
    public static IconRenderer? TryCreate(DependencyResolver resolver)
    {
        try
        {
            return Create(resolver);
        }
        catch (Exception ex)
        {
            Log.Exception(ex, "FactoryPlannerExport: アイコンを書き出す用意ができませんでした．アイコンなしで続けます．");
            return null;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static IconRenderer Create(DependencyResolver resolver) => new IconRenderer(resolver.Resolve<AssetsDb>());

    /// <summary>
    /// 長辺を <see cref="ExportPumpOptions.DefaultIconMaxSide"/> までに縮めた PNG．絵が無ければ null．
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public byte[]? Render(string sourcePath)
    {
        if (_assets.TryGetSharedAsset<Texture2D>(sourcePath, out Texture2D texture, suppressErrors: true, doNotCache: false) && texture != null)
        {
            return Encode(texture, new Rect(0f, 0f, texture.width, texture.height));
        }

        // 絵がスプライトとして置いてある場合．スプライトが使っている範囲だけを取り出す
        if (_assets.TryGetSharedAsset<Sprite>(sourcePath, out Sprite sprite, suppressErrors: true, doNotCache: false)
            && sprite != null && sprite.texture != null)
        {
            return Encode(sprite.texture, sprite.textureRect);
        }

        return null;
    }

    // 元の絵は読み出せない設定のことがあるので，描き先へ写してから読み戻す．元の絵は共有のものなので，変えない
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static byte[]? Encode(Texture2D source, Rect region)
    {
        if (source.width <= 0 || source.height <= 0 || region.width < 1f || region.height < 1f)
        {
            return null;
        }

        int maxSide = ExportPumpOptions.DefaultIconMaxSide;
        float longSide = Math.Max(region.width, region.height);
        float scale = longSide > maxSide ? maxSide / longSide : 1f;
        int width = Math.Max(1, (int)Math.Round(region.width * scale));
        int height = Math.Max(1, (int)Math.Round(region.height * scale));

        RenderTexture target = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default);
        RenderTexture previous = RenderTexture.active;
        Texture2D? copy = null;
        try
        {
            var uvScale = new Vector2(region.width / source.width, region.height / source.height);
            var uvOffset = new Vector2(region.x / source.width, region.y / source.height);
            Graphics.Blit(source, target, uvScale, uvOffset);
            RenderTexture.active = target;
            copy = new Texture2D(width, height, TextureFormat.RGBA32, false);
            copy.ReadPixels(new Rect(0f, 0f, width, height), 0, 0);
            copy.Apply();
            return ImageConversion.EncodeToPNG(copy);
        }
        finally
        {
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(target);
            if (copy != null)
            {
                UnityEngine.Object.Destroy(copy);
            }
        }
    }
}
```

- [ ] **Step 3: `ModExportHost.cs` を書く**

```csharp
using System;
using Mafi;
using YuukaDev.FactoryPlanner.Export;

namespace YuukaDev.FactoryPlanner.ExportMod;

/// <summary>書き出しの進行（<see cref="ExportPump"/>）に，ゲームの側の仕事を渡す．どれも，メインスレッドから呼ばれる．</summary>
internal sealed class ModExportHost : IExportHost
{
    private readonly GameReader _reader;
    private readonly IconRenderer? _icons;

    /// <param name="reader">ゲームの値を読む係．</param>
    /// <param name="icons">絵を PNG にする係．用意できなかったときは null（アイコンは，どれも「絵が無い」になる）．</param>
    public ModExportHost(GameReader reader, IconRenderer? icons)
    {
        _reader = reader;
        _icons = icons;
    }

    public RawSnapshot ReadSnapshot() => _reader.Read();

    public byte[]? RenderIcon(string sourcePath) => _icons?.Render(sourcePath);

    public void Info(string message) => Log.Info(message);

    public void Error(Exception exception, string message) => Log.Exception(exception, message);
}
```

- [ ] **Step 4: `FactoryPlannerExportMod.cs` を書く**

```csharp
using System;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using Mafi;
using Mafi.Collections;
using Mafi.Collections.ImmutableCollections;
using Mafi.Core;
using Mafi.Core.Game;
using Mafi.Core.GameLoop;
using Mafi.Core.Mods;
using Mafi.Core.Prototypes;
using YuukaDev.FactoryPlanner.Export;

namespace YuukaDev.FactoryPlanner.ExportMod;

/// <summary>
/// MOD の入口．ゲームの値を読んで，Factory Planner が読むファイルに書き出す．
/// ゲームの状態は変えず，セーブにも何も残さない．失敗しても，ゲームは止めない．
/// </summary>
public sealed class FactoryPlannerExportMod : IMod
{
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private ImmutableArray<IMod> _allMods;
    private IGameLoopEvents? _loop;
    private UnlockedProtosDb? _unlocked;
    private SerialWorker? _worker;
    private volatile ExportPump? _pump;

    public ModManifest Manifest { get; }

    public ModJsonConfig JsonConfig { get; }

    public Option<IConfig> ModConfig { get; set; }

    // アイコンを書くのに Unity を使う．ゲームの状態には関わらない
    public bool IsUiOnly => true;

    public FactoryPlannerExportMod(ModManifest manifest)
    {
        Manifest = manifest;
        JsonConfig = new ModJsonConfig(this);
    }

    void IMod.RegisterPrototypes(ProtoRegistrator registrator)
    {
        try
        {
            RememberMods(registrator);
        }
        catch (Exception)
        {
            // 受け取れなければ，読んだ建物と製品から集める（GameReader.ReadMods）
        }
    }

    void IMod.RegisterDependencies(DependencyResolverBuilder depBuilder, ProtosDb protosDb, bool gameWasLoaded)
    {
    }

    void IMod.EarlyInit(DependencyResolver resolver)
    {
    }

    void IMod.MigrateJsonConfig(VersionSlim savedVersion, Dict<string, object> savedValues)
    {
    }

    void IMod.Initialize(DependencyResolver resolver, bool gameWasLoaded)
    {
        try
        {
            Start(resolver);
        }
        catch (Exception ex)
        {
            StopIgnoringErrors();
            Log.Exception(ex, "FactoryPlannerExport: 起動に失敗しました．データは書き出されません．");
        }
    }

    public void Dispose() => StopIgnoringErrors();

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void RememberMods(ProtoRegistrator registrator) => _allMods = registrator.AllMods;

    // ほかの MOD の初期化が終わってから読むために，ここでは読まない．最初のフレームで読む
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void Start(DependencyResolver resolver)
    {
        var host = new ModExportHost(new GameReader(resolver, _allMods), IconRenderer.TryCreate(resolver));
        _worker = new SerialWorker(ex => Log.Exception(ex, "FactoryPlannerExport: 書き込みの途中で失敗しました．"));
        _pump = new ExportPump(new ExportPumpOptions { DatasetsRoot = ExportNames.DefaultDatasetsRoot() }, host, _worker);

        _loop = resolver.Resolve<IGameLoopEvents>();
        _unlocked = resolver.Resolve<UnlockedProtosDb>();
        // セーブに残らない形で受ける
        _loop.InputUpdate.AddNonSaveable(this, OnInputUpdate);
        _unlocked.OnUnlockedSetChanged.AddNonSaveable(this, OnUnlockChanged);
    }

    // 毎フレーム，メインスレッドで呼ばれる
    private void OnInputUpdate(GameTime time)
    {
        try
        {
            _pump?.OnFrame(_clock.ElapsedMilliseconds);
        }
        catch (Exception ex)
        {
            // ここで受け取りを外すと，本体が受け取り手を順に呼んでいる最中に一覧を変えることになるので，外さない．以後は何もしないだけにする
            ExportPump? pump = _pump;
            _pump = null;
            try
            {
                pump?.Stop();
            }
            catch (Exception)
            {
            }

            Log.Exception(ex, "FactoryPlannerExport: 書き出しを止めました．");
        }
    }

    // シミュレーションのスレッドで呼ばれる．印を付けるだけ
    private void OnUnlockChanged()
    {
        try
        {
            _pump?.NotifyUnlockChanged();
        }
        catch (Exception)
        {
            // 印を付けるだけの処理なので，ここには来ないはず．来ても，ゲームには渡さない
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void Unhook()
    {
        _loop?.InputUpdate.RemoveNonSaveable(this, OnInputUpdate);
        _unlocked?.OnUnlockedSetChanged.RemoveNonSaveable(this, OnUnlockChanged);
        _loop = null;
        _unlocked = null;
    }

    // 後始末の失敗は捨てる（終了の途中や，起動に失敗したあとで呼ぶため）
    private void StopIgnoringErrors()
    {
        ExportPump? pump = _pump;
        _pump = null;
        try
        {
            pump?.Stop();
        }
        catch (Exception)
        {
        }

        try
        {
            Unhook();
        }
        catch (Exception)
        {
        }

        try
        {
            _worker?.Dispose();
        }
        catch (Exception)
        {
        }

        _worker = null;
    }
}
```

- [ ] **Step 5: ビルドして確かめる**

Run: `dotnet build mod/FactoryPlannerExport/FactoryPlannerExport.csproj -c Release` → 警告 0・エラー 0．
Run: `dotnet build FactoryPlanner.slnx` と `dotnet test --solution FactoryPlanner.slnx` → 警告 0，すべて通る．
出力の DLL に，ゲームの版の文字列が焼き込まれていないことを見る（PowerShell）:

```powershell
$dll = [IO.File]::ReadAllBytes('mod\FactoryPlannerExport\bin\Release\net48\FactoryPlannerExport.dll')
[Text.Encoding]::Unicode.GetString($dll).Contains('0.8.9')   # False のはず
```

出力のフォルダに，本体の DLL が写っていないことを見る（`bin\Release\net48\` に `Mafi*.dll` と `UnityEngine*.dll` が無い）．

- [ ] **Step 6: コミット**

`feat(mod): ゲームの値を読んで書き出す MOD の本体を足す`

---

### Task 6: 入れる・外す・突き合わせるスクリプト（軽）

**Files:**
- Create: `tools/install.ps1`，`tools/uninstall.ps1`，`tools/compare-with-dashboard.ps1`

どれも UTF-8（BOM つき）・CRLF．先頭で `$ErrorActionPreference = 'Stop'` と `Set-StrictMode -Version Latest`．手本は，作者の別の MOD の `C:\dev\repo\private\factory-dashboard\tools\install.ps1` と `uninstall.ps1`（写して直してよい）．

**`install.ps1`**（引数: `[switch]$SkipBuild`，`[string]$ModsDir = (Join-Path $env:APPDATA 'Captain of Industry\Mods')`）
- `$ModsDir` が無ければ，何も作らずにエラーで終わる．
- `-SkipBuild` でなければ `dotnet build mod\FactoryPlannerExport\FactoryPlannerExport.csproj -c Release`．失敗したらエラーで終わる．
- `mod\FactoryPlannerExport\bin\Release\net48\FactoryPlannerExport.dll` が無ければエラーで終わる．
- `$ModsDir\FactoryPlannerExport\` を作り，その DLL と `mod\FactoryPlannerExport\manifest.json` を写す（ほかのファイルは写さない）．
- 置いたファイルの一覧と，次にすること（ゲームを起動し直す．セーブを読み込むとき，MOD の一覧で「Factory Planner Export」を有効にする）と，書き出し先（`%LOCALAPPDATA%\FactoryPlanner\datasets`）を表示する．

**`uninstall.ps1`**（引数: `[string]$ModsDir`．既定は同じ）
- `$ModsDir\FactoryPlannerExport` が無ければ「置いてありません」と表示して終わる．
- 消す前に，パスの末尾が `\FactoryPlannerExport` であることを確かめる．違えば中止する．
- そのフォルダだけを消す．「データセット（書き出し先のパス）は消していません」と表示する．

**`compare-with-dashboard.ps1`**（引数: `[Parameter(Mandatory)][string]$DatasetPath`，`[string]$DashboardJsonPath`，`[string]$DashboardUrl = 'http://127.0.0.1:3073/api/mods/FactoryDashboard/recipes'`）
- 設計書の「実機での確かめ方」の 2（機械の入出力と時間が，factory-dashboard の `/recipes` と一致する）のための道具．
- `$DashboardJsonPath` があれば，そのファイルを読む．無ければ `$DashboardUrl` から取る．URL のホストが `127.0.0.1` / `localhost` / `[::1]` でなければ，取らずにエラーで終わる（外部へ通信しない）．
- 相手の形: `{ "machines": [ { "id", "isUnlocked", "recipes": [ { "id", "isUnlocked", "durationTicks", "destroyReason", "inputs": [ { "product", "quantity" } ], "outputs": [ … ] } ] } ] }`（`quantity` は null のことがある）．
- 比べ方: 相手の機械ごとに，`dataset.json` の同じ ID の建物を探す．レシピは ID で対にする．`durationTicks`，`destroyReason`，`isUnlocked`，入力と出力（同じ側の同じ製品は，量を足してから比べる．null は null とだけ一致）を比べる．
- 表示: 不一致を 1 行ずつ（機械の ID，レシピの ID，どの項目が，どう違うか）．相手にあって `dataset.json` に無い機械は，相手の `isUnlocked` が真なら不一致，偽なら「確認が要る」（使えなくなった機械は，`dataset.json` に入らないため）．相手に無い建物（発電まわり）は数だけ表示する．最後に `機械 N 種類，レシピ M 件を比べました．不一致 K 件，確認が要るもの W 件．`
- 終了コード: 不一致が 0 件なら 0，あれば 1．

- [ ] **Step 1: 3 つのスクリプトを書く**

- [ ] **Step 2: 動かして確かめる**（本物の置き先では動かさない）

`%TEMP%\FactoryPlannerTests\<新しい名前>\` の下に `Mods` フォルダを作り，`-ModsDir` で指す:
- `install.ps1 -ModsDir <一時>\Mods` → DLL と `manifest.json` の 2 つだけが置かれる．
- `install.ps1 -ModsDir <無いフォルダ>` → エラーで終わり，何も作られない．
- `uninstall.ps1 -ModsDir <一時>\Mods` → フォルダが消える．もう一度 → 「置いてありません」．
- `compare-with-dashboard.ps1`: 架空の `dataset.json`（`tests/data/sample/dataset.json` でよい）と，それに合わせて手で作った架空の相手の JSON（一時フォルダに置く）で，一致（終了コード 0）と，量を 1 つ変えた不一致（終了コード 1．その行が出る）を見る．`-DashboardUrl http://example.com/x` → 取らずにエラー．
- 3 つとも，先頭 3 バイトが `EF BB BF` で，改行が CRLF であることを見る．
- 終わったら，一時フォルダを消す．

- [ ] **Step 3: コミット**

`feat(tools): MOD の入れ方・外し方と，突き合わせのスクリプトを足す`

---

## 実機で確かめること（作者に渡す一覧）

実装者は行わない．作者が MOD を入れてゲームを起動し直し，セーブを読み込んだあとに確かめる．番号は設計書の「実機での確かめ方」に合わせる．「報告」は `%LOCALAPPDATA%\FactoryPlanner\datasets\<ゲーム名>\export-report.txt`．

1. `dataset.json` ができる．ゲームのログに，`FactoryPlannerExport` の例外が無い（「書き出しました」の行がある）．
2. `tools\compare-with-dashboard.ps1 -DatasetPath <dataset.json>` が，不一致 0 件で終わる（ゲームを起動したまま動かす）．
3. 発電まわりの建物が入っていて，数字がゲーム内のレシピ表示と合う（タービン，発電機，原子炉から 2〜3 個）．発電機の `generatedKw` が 0 でない．
4. 無効にしている MOD の建物・製品が入っていない．`dataset.json` の `mods` に，有効な MOD だけが並んでいる（無効にしている MOD が出ていない）．
5. 名前が，日本語と英語の両方で入っている（MOD の製品も）．報告に「英語の名前を取れませんでした」が無い．
6. `icons\` に PNG があり，暗すぎない・上下が逆でない．報告の「アイコン:」の行で，失敗が 0，「絵が無い」が少ない（多ければ，絵の取り方が合っていない）．絵の描き方（`IconRenderer`）を直したときは，`IconStamp` の 1 行目の数字を上げる（上げないと，古い PNG が残る）．
7. 研究を 1 つ終えると，数秒後に `dataset.json` が書き直される（`exportedAtUtc` が変わる）．
8. MOD の構成が違う別のセーブを読み込むと，別のフォルダができる（ゲーム名が違う場合）．
9. ロードにかかる時間が，目立って伸びない（報告の「読み取り」の ms を見る）．
10. 報告の「入れていない建物の型」を見て，入れたいものがあるかを決める（農場，研究所など）．

最後のレビューのあとに，MOD のコード（`GameReader.cs`）を直した（読み取りの失敗をゲームのログにも書く／発電まわりを型ごとに読む／名前の無いレシピの英語名を取りに行かない）．上の Task 5 のコードブロックは直す前のもの．今のソースが正しい． アイコンの打ち切りの決まりも変えた: 上の「例外が 10 回続いたら，その回のアイコンをやめる」「例外でなかった 1 個で，続いた数は 0 に戻る」は古く，今は「その回にまだ 1 つも描けていないうちだけ，例外が 50 回続いたらやめる（1 つでも描けた回は，残りを全部試す）」．テストの名前 `Icons_FailureThenSuccess_ResetsTheStreak`・`Icons_NullAlsoResetsTheStreak` は，`Icons_FewFailuresBeforeFirstSuccess_DoNotAbort`・`Icons_FewFailuresBeforeFirstNull_DoNotAbort` に変えた．アイコンの回を丸ごと飛ばしたとき（古い印を消せない，など）は，報告に加えて，ゲームのログにも 1 行出す．

## 実行のときに決めたこと

計画と設計書が答えていない所を，実行の途中で決めたもの（決めたこと — 理由 — 違っていた場合）．作業用の台帳から写した．違っていれば，ここを見て直す．

1. 書き出す建物は機械と発電まわり（4 つの型）だけ — 画面用のレシピを持つ型が想定より 13 多く，量が実行時の条件で変わるものが多いと読んだ — 違っていたら，農場などが候補に出ないまま（手入力の箱で代用）．報告のファイルに型と数が出るので，あとから足せる．
2. isRate は製品の DoNotNormalize か，機械的な動力 — レシピ側の印は表示の切り替えとドキュメントにある — 違っていたら，発電まわりの量がゲーム内の表示とずれる（実機の確かめ 3 で分かる）．
3. 電力の製品は，入力なら electricityKw，出力なら generatedKw に回す — 設計書は「電力は製品として扱わない」 — 違っていたら，発電機の消費が二重に数えられる（実機の確かめ 3）．
4. レシピの ID が空なら建物の ID，重なれば ~2．所要時間が 0 以下は，割らない量だけなら 600，そうでなければ飛ばす．何も無いレシピは飛ばす — 読み手（Core）は時間が 0 以下のレシピを読み飛ばすため — 飛ばしたものは報告に出る．
5. 読むのは Initialize のあと最初の InputUpdate．解放の変化は 3 秒静かになってから．書き出し・アイコンは同時に 1 つ — ほかの MOD の初期化のあとに読むため — 違っていたら，初期化の途中の値が入る（実機の確かめ 2・4）．
6. 有効な MOD は ProtoRegistrator.AllMods．取れなければ，読んだ建物と製品から — 違っていたら，mods の一覧に無効な MOD が混じる（実機の確かめ 4）．
7. export-report.txt と icons.stamp をデータセットのフォルダに置く．印にはアイコンの長辺も入れる — 実機の確かめを 1 回で済ませるため — 余分なファイルが 2 つ増えるだけ（アプリは読まない）．
8. 本体の型に依存しない部分は Export（netstandard2.0）に置き，MOD はソースを取り込む．MOD はソリューションの既定のビルドから外す — テストできる・DLL が 1 つ・本体の無い PC でもビルドとテストが通る — 違っていたら，プロジェクトの構成を直す手間．
9. Export のスレッドまわりは Thread・lock・Monitor・Interlocked・volatile だけ — ゲームの中の実行環境で確かめられないものを減らす — 少し手書きが増えるだけ．
10. 置き換えの失敗は 200 ms あけて 5 回まで．アイコンは 1 回 — ほかのプロセス（ウイルス対策など）が一瞬だけ掴むことがある．試したら，一時ファイルを掴まれても置き換えは失敗した — 裏のスレッドが最大 0.8 秒待つだけ．
11. アイコンはテクスチャとして取り，無ければスプライトとして取る — 本体の API が返すアイコンは PNG で，大きさがまちまち（219×244 など）だった．置き方がどちらか分からない — 両方だめなら「絵が無い」が並ぶ（実機の確かめ 6．取り方を直す）．
12. Task 1 と Task 5 は本体（コントローラ）が行う．Task 5 のコードは計画に全文があり，コンパイルを確認済み．テストは書けないので，ビルド・レビュー・実機の一覧で確かめる — 写すだけの作業にサブエージェントを使わない（利用者の決まり） — レビューは最後の全体レビューで受ける．
13. Task 2・3・6 は，別々の worktree（HEAD から切る）で同時に実装させ，cherry-pick で取り込む．Task 4 はそのあと．レビュー 1 は Task 4 のあと（Task 1〜4 と 6），レビュー 2 は最後 — 触るファイルが重ならない — 取り込みで食い違えば，その場で直す．
14. manifest の authors は yuuka-dev — 同じ作者の別の MOD（FactoryDashboard）と同じ表記にそろえる — 表示だけ．
15. 本体は tools\install.ps1 を本物の置き先で動かさず，ゲームも起動し直さない — 設計書の「作者に頼む操作」 — 実機の確かめは，作者の操作を待つ．
16. 表示言語が読めないときの言語コードは und — 名前を捨てないため — まず起きない．
17. フォルダ名・ファイル名の置き換えは，決めた字の一覧で行う（Path.GetInvalidFileNameChars を使わない） — 実行環境で中身が違う — 一覧に漏れがあれば，その字の入ったゲーム名で書き出しに失敗する（ログに出る）．
18. アイコンの印は，途中でやめたときだけ書かない（計画のまま．失敗が 1 件でもあれば書かない，にはしない） — 印が合っていても，ファイルが無いアイコンは次の回の対象になるので，失敗したものはやり直される．失敗 0 件を条件にすると，いつも失敗する 1 個のせいで，毎回ぜんぶ描き直すことになる — 違っていたら，ゲームや MOD の更新のあとで描き直しに失敗したアイコンが，次の更新まで前の絵のまま残る（見た目だけ）． （27 で一部を改めた．）
19. File.Replace に予備の名前を渡さない（実装のまま） — 最悪でも，次の書き出しで作り直される．予備の名前を足すと，残ったファイルと，消えかけのファイルにぶつかる場合が増える — 違っていたら，掴まれ方によっては dataset.json が次の書き出しまで無くなり，その間アプリの一覧に出ない．
20. やり直しの待ち時間が 0 以下なら待たない — Thread.Sleep(-1) は無限に待つ．裏のスレッドが止まったままになると，以後の書き出しが黙って止まる — 直さない場合の損のほうが大きいので，本体が直した（750275a）．
21. 突き合わせのスクリプトは，どちらかの機械が 0 種類ならエラーにし，機械の isUnlocked も比べる — 空の入力で合格に見えるのを防ぐ．建物の解放状態の書き出しを確かめる手段がほかに無い — 違っていたら，解放状態の決め方の差で不一致が並ぶ（そのときは決め方を調べる）．
22. Task 4 は，専用の worktree（fp-c-task4．取り込み後の HEAD から切る）で実装させる — Task 6 の直しの取り込みと，同じチェックアウトでぶつからないようにする — 取り込みの手間が 1 回増えるだけ．
23. 古い印（icons.stamp）を消せない回は，アイコンを書かず，ログには出さず，報告のファイルにだけ残す（実装者の作りを採用） — 印を誰かが開いているのは一瞬で，次にセーブを読み込めばやり直される．ログの文を増やすと，決めてある 5 種類の文と確かめが増える — 違っていた場合: アイコンが更新されない回があっても，ゲームのログには出ず，export-report.txt を見るまで分からない． （31 で改めた．）
24. IconsPerFrame が 1 未満なら 1 として扱う（実装者の判断を採用） — 0 のままだと，アイコンが終わらず，以後の書き出しも止まる — 違っていた場合: 0 を「アイコンを書かない」の意味で渡した呼び手がいると，1 個ずつ書かれる（MOD は 2 を渡すので当たらない）．
25. WriteOptions_AreUsed の時間の確かめ（15〜700 ms）は残す — 設定を無視する実装を落とせる唯一のテスト．本体が 3 回続けて動かし，3 回通った — 違っていた場合: 重い PC でまれに落ちる（そのときは上限を広げる）． （そのあと改めた: 回数 2・間隔 1500 ms にして，1300〜3000 ms を見る．設定を両方とも無視する実装も落とせるようにした．負荷が高い PC では，まれに落ちることがある．）
26. 表の UnlockChange_DuringWrite_ExportsOnceAfter の手順は，実装者の直し（RunAll と OnFrame の繰り返し）を採用 — 表の手順は「アイコンを書き終えるまで読まない」と両立しない．期待値（1 → 2 → 2）は同じ — 違っていた場合: なし（表の書き方の誤り）．
27. I1 は直す（計画の決まりを改める） — 構成が変わった回（印が合わず，全部を描き直す回）に，描けなかった絵（例外・絵が無い・書き込みの失敗）は，置き先の古い PNG を消す．消せなかったときだけ，その回は印を書かない．印が合っている回は今のまま — 「印がある = 今の構成の絵がそろっている」を保つため．Ruling 18 の「違っていた場合」（描き直しに失敗した絵が前の絵のまま残る）は，これで起きなくなる — 違っていた場合: 絵が一時的に描けなかった製品は，次に読み込むまで絵なし（アプリは代わりの四角を出す）．
28. テストの名前を Write_ArgumentError_ThrowsWithoutWaiting に変え，「やり直す例外を絞っていること」は確かめていないとコメントに書いた — 書き込みの途中で IOException・UnauthorizedAccessException 以外を起こす入力が無く，そのためだけに差し替え口を作るのは釣り合わない — 違っていた場合: だれかが catch を広げても，テストは落ちない（起きるのは，プログラムの誤りを最大 5 回やり直してから出すこと）．
29. F-I1 は直す．読み取りの一部が失敗したら，ゲームのログにも 1 行書く．欠けたまま書き出す形は変えない．発電まわりは型ごとに 4 つに分けて読む — 設計書 229 行は「失敗はゲームのログに 1 行」．全部を止めると，発電まわりが壊れただけで機械も更新されなくなる — 違っていた場合: 本体の更新で読み取りの 1 つが壊れると，その建物が欠けたデータで上書きされる（アプリで建物が減って見える．ログと報告に跡が残る）．「前回のデータを残す」を優先したくなったら，Step の失敗で書き出しをやめる形に変える．
30. F-m2 は直す．アイコンの打ち切りは，その回にまだ 1 つも描けていない（例外なしで戻っていない）うちだけ．既定の回数は 10 → 50 — 途中の 10 個が同じ理由で失敗すると，後ろの絵が何回読み込んでも出ないため — 違っていた場合: 描画が途中から壊れると，読み込みのたびに残り全部を試す（1 フレーム 2 個．報告の行は 20 行まで）．
31. （Ruling 23 を改める） F-m3 は直す．アイコンの回を丸ごと飛ばしたら，報告に加えて，ゲームのログにも 1 行出す — 設計書 229 行 — 違っていた場合: その状態の間，読み込みのたびにログが 1 行増える．

### 後回しにした小さい指摘

レビューで「あとでよい」となったもの．直していない．

- 書いている途中でゲームが終わると，一時ファイル（`.tmp`）が残ることがある（次の書き出しで上書きされる）．
- 置き場所の確かめ（`Path.IsPathRooted`）は，`C:x` や `\x` の形も通す．
- `ExportPump.cs` と，そのテストが長い（分けていない）．
- 突き合わせのスクリプトは，書き出しで飛ばしたレシピ（所要時間が 0 以下など）を，同じ決まりで飛ばさない．実機の確かめ 2 で不一致として出たら，そのとき判定する．
- 本体の版の文字列（`FULL_VERSION`）が取れないとき，版は空になり，報告には何も残らない．

最後の再レビュー（直しは全部 済み．新しい問題なし）のあとに，ゲームの名前を取れなかったときにも，ゲームのログに 1 行書くようにした（`GameReader.ReadGameName`）．
