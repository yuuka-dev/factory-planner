# ゲームが対応する全言語への対応 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** アプリの画面と MOD のゲーム内の文言を，ゲームが対応する 22 言語にする．英語が元で，最初の起動は Windows の言語に合わせる．

**Architecture:** 言語を選ぶ決まりを 1 つの関数（`LanguageMatch.Pick`．文字列の決まりだけ）にして，最初の起動・データセットの名前・MOD で使う．アプリの文言は言語ごとの JSON を EXE に埋め込み，無い文言は英語で補う．MOD の文言は C# の表に持つ．

**Tech Stack:** C# / .NET 11 / WPF（アプリ），net48（MOD に取り込むソース），xunit.v3，System.Text.Json．

**Spec:** `docs/superpowers/specs/2027-01-02-all-languages-design.md`

## Global Constraints

- 今の日本語と英語の文言は，1 文字も変えない（訳し直さない）．
- ゲームの訳のファイル（`Translations\*.json`）と，そこから作った用語の表を，リポジトリに入れない（コミットしない）．
- 言語のファイルが壊れていても，訳の差し込みの書き方が壊れていても，アプリを止めない（英語で出す）．
- `src\YuukaDev.FactoryPlanner.DatasetFormat` と `src\YuukaDev.FactoryPlanner.Export` の直下の `*.cs` は MOD（net48）にも取り込まれる．net48 で通る書き方にする．`CultureInfo` の親子に頼らない．
- 計画ファイル（`.fplan`）とデータセットの形式は変えない．設定ファイルの言語の値 `ja`・`en` は，そのまま読める．
- 画面の文言は `Localization\Strings\*.json` だけ，MOD のゲーム内の文言は `ModTexts` だけに置く．MOD のゲームのログは日本語のまま．
- テストは一時フォルダだけを使う（本物の `%LOCALAPPDATA%\FactoryPlanner` に触らない）．`Sample_…` のデータだけ．モーダルな窓を出さない．
- EXE を起動しない．`tools\install.ps1` を動かさない．ゲームを起動しない．ゲームの DLL を逆コンパイルしない．
- 警告 0．コメントと docstring は日本語，句読点は「，」「．」．
- コミットは日本語 `<型>(スコープ): タイトル`，本文の最後に `Refs #33`．`Co-Authored-By` と「Generated with」の類を書かない．push しない．`git add` は変えたファイルだけ．
- 言語のコード（22 個．この順）: `en`, `en-GB`, `ca`, `cs`, `de`, `es`, `et`, `fr`, `hu`, `it`, `ja`, `ko`, `nb`, `nl`, `pl`, `pt-BR`, `ru`, `sv`, `tr`, `uk`, `zh-Hans`, `zh-Hant`．

## Review Focus

1. 設定ファイルの言語が知らない値・古い書き方（`xx`，`JA`，`zh_Hans`，空）→ 落ちずに，Windows の言語の決まりで選ぶ．（Task 3）
2. 言語のファイルが JSON として壊れている・値が文字列でない・同じ鍵が 2 回ある → その言語は空として扱い，英語が出て，アプリは起動する．（Task 3）
3. 訳の差し込みが壊れている（`{0` など）→ `Loc.Format` が例外を出さず，英語の文言で出す．（Task 3）
4. 画面の言語と違う言語で書き出したデータセット（`de-DE` + `en-US` を日本語の画面で開く／`ja-JP` だけのデータをドイツ語の画面で開く）→ 前者は英語の名前，後者は日本語の名前．落ちない．（Task 2）
5. 言語を実行中に切り替えたとき，フォントと文言がその場で変わり，元の言語に戻すと元に戻る．（Task 4）

---

### Task 1: 言語を選ぶ関数 `LanguageMatch`（重）

**Files:**
- Create: `src/YuukaDev.FactoryPlanner.DatasetFormat/LanguageMatch.cs`
- Test: `tests/YuukaDev.FactoryPlanner.Core.Tests/Datasets/LanguageMatchTests.cs`

**Interfaces:**
- Produces: `public static class LanguageMatch { public static string? Pick(string? wanted, IEnumerable<string> candidates); }` — 戻り値は，候補の文字列そのもの（書き方を変えない）．合うものが無ければ `null`．

**決まり（上から順に，最初に当たったもの）:**
- 前処理: `_` は `-` と同じ．大文字・小文字を区別しない．部分に分ける: 言語（先頭），文字の種類（4 文字の英字），地域（2 文字の英字か 3 桁の数字）．言語の部分が英字 2〜3 文字でないもの（候補も，欲しい言語も）は無視する．
- 言語の別名: `no`・`nn` は `nb` として扱う（欲しい言語の側だけ）．
- 中国語（`zh`）の文字の種類: 書いてあればそれ．無ければ，地域が `TW`・`HK`・`MO` なら `Hant`，ほかは `Hans`．欲しい言語と候補の両方に当てる．**文字の種類が違う `zh` どうしは，下のどの段でも合わない．**
1. そのまま一致（前処理のあと）．
2. `zh` で，文字の種類が同じ候補（複数あれば，候補の順で最初）．
3. 欲しい言語の部分を右から落として一致（`言語-種類-地域` → `言語-種類` → `言語`）．
4. 言語の部分が同じ候補: 地域も種類も無い候補（`en`）があればそれ．無ければ，候補の順で最初．
5. `null`．

- [ ] **Step 1: 失敗するテストを書く**（`[Theory]`．`Pick(wanted, candidates)` → 期待）

| wanted | candidates | 期待 |
|---|---|---|
| `de` | `en, de, ja` | `de` |
| `de-AT` | `en, de` | `de` |
| `de_DE` | `de` | `de` |
| `DE-de` | `de` | `de` |
| `zh-CN` | `zh-Hans, zh-Hant, en` | `zh-Hans` |
| `zh-SG` | `zh-Hans, zh-Hant` | `zh-Hans` |
| `zh` | `zh-Hant, zh-Hans` | `zh-Hans` |
| `zh-TW` / `zh-HK` / `zh-MO` | `zh-Hans, zh-Hant` | `zh-Hant` |
| `zh-Hant-HK` | `zh-Hans, zh-Hant` | `zh-Hant` |
| `zh-Hans` | `zh-CN, en-US` | `zh-CN` |
| `zh-Hant` | `zh-CN, en-US` | `null` |
| `zh_Hans` | `zh-Hans` | `zh-Hans` |
| `pt-PT` | `pt-BR, en` | `pt-BR` |
| `nn-NO` / `no` / `nb-NO` | `nb, en` | `nb` |
| `nb` | `nb-NO, en-US` | `nb-NO` |
| `en-GB` | `en, en-GB` | `en-GB` |
| `en-AU` / `en-US` | `en, en-GB` | `en` |
| `en` / `en-GB` | `en-US, ja-JP` | `en-US` |
| `en-AU` | `en-GB, en-US` | `en-GB` |
| `ja` | `en-US, ja-JP` | `ja-JP` |
| `fi-FI` | 22 個のコード | `null` |
| `null` / 空 / `???` / `-` | `en` | `null` |
| `de` | 空 | `null` |
| `de` | `???, de` | `de` |

- [ ] **Step 2: 失敗を確かめる** — `dotnet test --project tests/YuukaDev.FactoryPlanner.Core.Tests --filter-class "*LanguageMatchTests"`
- [ ] **Step 3: 実装する．** `CultureInfo`・LINQ の重い使い方・net48 に無い API を使わない．
- [ ] **Step 4: 通るのを確かめる．** MOD もビルドする: `dotnet build mod/FactoryPlannerExport/FactoryPlannerExport.csproj`（警告 0）．
- [ ] **Step 5: コミット** — `feat(dataset): 言語を選ぶ決まりを 1 つの関数にする`

### Task 2: データセットの名前を，画面の言語に合わせて引く（重）

**Files:**
- Modify: `src/YuukaDev.FactoryPlanner.Core/Datasets/LocalizedNames.cs`（`Resolve`）
- Test: `tests/YuukaDev.FactoryPlanner.Core.Tests/Datasets/`（`LocalizedNames` の今のテストに足す）

**Interfaces:**
- Consumes: `LanguageMatch.Pick`
- Produces: `LocalizedNames.Resolve(string language, string fallbackId)` の署名は変えない．順: (1) そのままの鍵 → (2) `LanguageMatch.Pick(language, 名前が空でない言語)` → (3) `en-US` → (4) 今までどおり（言語コードの順で最初の，空でない名前）→ (5) `fallbackId`．

`Resolve` は一覧と並べ替えで何度も呼ばれる．(1) で当たるとき（今の `ja-JP`・`en-US`）は，今と同じ速さのまま（割り当てなし）にする．

- [ ] **Step 1: 失敗するテストを書く**
  - 名前 `{de-DE: "Eisen", en-US: "Iron"}`: `Resolve("de")` → `Eisen`．`Resolve("ja")` → `Iron`．`Resolve("ja-JP")` → `Iron`．`Resolve("en-GB")` → `Iron`．
  - 名前 `{ja-JP: "鉄"}`: `Resolve("de")` → `鉄`．
  - 名前 `{de-DE: "", en-US: "Iron"}`: `Resolve("de")` → `Iron`（空は無いと同じ）．
  - 名前 `{zh-CN: "铁", en-US: "Iron"}`: `Resolve("zh-Hans")` → `铁`．`Resolve("zh-Hant")` → `Iron`．
  - 名前なし: `Resolve("de", "Product_Iron")` → `Product_Iron`．
  - 今のテストは，そのまま通る．
- [ ] **Step 2: 失敗を確かめる**
- [ ] **Step 3: 実装する**
- [ ] **Step 4: Core のテストを全部通す** — `dotnet test --project tests/YuukaDev.FactoryPlanner.Core.Tests`
- [ ] **Step 5: コミット** — `feat(core): データセットの名前を，画面の言語に合う言語で引く`

### Task 3: 言語の型，文言のファイル，引き方（重）

**Files:**
- Modify: `src/YuukaDev.FactoryPlanner.App/Localization/UiLanguage.cs`，`Loc.cs`，`Texts.cs`
- Create: `src/YuukaDev.FactoryPlanner.App/Localization/Strings/en.json`，`ja.json`
- Modify: `src/YuukaDev.FactoryPlanner.App/YuukaDev.FactoryPlanner.App.csproj`（埋め込み）
- Modify: `src/YuukaDev.FactoryPlanner.App/Shell/MainViewModel.cs`（言語の一覧，起動のときのログ），`Services/AppSettings.cs`（説明だけ）
- Test: `tests/YuukaDev.FactoryPlanner.App.Tests/Localization/LocTests.cs` ほか，`UiLanguage` を使っているテスト

**Interfaces:**
- Consumes: `LanguageMatch.Pick`
- Produces:
  - `public sealed class UiLanguage`: `string Code`，`string NativeName`，`string FontFamily`．`static UiLanguage English`，`static UiLanguage Japanese`，`static IReadOnlyList<UiLanguage> All`（Global Constraints の順の 22 個．1 つの言語に実体は 1 つで，参照で比べる）．`static UiLanguage? FromCode(string? code)`（`Code` と大文字・小文字を区別せずに一致．ほかは `null`）．`static UiLanguage FromCulture(string? cultureName)`（`LanguageMatch.Pick(cultureName, All の Code)`．無ければ `English`）．
  - `NativeName` と `FontFamily` は，設計書の表のとおり（`ja` = `Noto Sans JP, Meiryo UI`，`zh-Hans` = `Microsoft YaHei UI, Segoe UI`，`zh-Hant` = `Microsoft JhengHei UI, Segoe UI`，`ko` = `Malgun Gothic, Segoe UI`，ほか = `Segoe UI`）．
  - `Loc`: `Loc()`（日本語．今と同じ）と `Loc(UiLanguage language)`．`DataLanguage` は `ja` → `ja-JP`，`en` → `en-US`，ほかは `Code`．`ToCode(l)` = `l.Code`．`FromCode`・`FromCulture(CultureInfo)` は `UiLanguage` のものを呼ぶ．`Format(key, args)` は，訳の差し込みで `FormatException` が出たら，英語の文言で差し込み直す（それも駄目なら，鍵を返す）．
  - `Texts`: `Get(UiLanguage language, string key)`（その言語 → 英語 → 鍵．空文字は無いと同じ）．`Keys`（英語の鍵．ファイルの順）．`Table(UiLanguage language) : IReadOnlyDictionary<string, string>`（その言語のファイルにある分だけ）．`LoadErrors : IReadOnlyList<string>`（読めなかったファイルごとに 1 行）．`internal static IReadOnlyDictionary<string, string> Parse(string json)`（オブジェクトでない・値が文字列でない・同じ鍵が 2 回 → `FormatException`）．
  - 埋め込みの名前: `strings/<Code>.json`．ファイルが無い言語は，空の表（エラーではない）．

**文言の移し方（1 文字も変えないため，手で写さない）:**
今の `Texts.cs` の表から，プログラムで `en.json` と `ja.json` を書き出す（鍵の順は表の順．`System.Text.Json` で，非 ASCII はそのまま，字下げ 2，改行 LF，末尾に改行）．書き出したあと，「表の中身と，2 つのファイルを `Parse` した中身が，鍵も値も同じ」ことを 1 回確かめてから，表を消す．書き出しと確かめに使った一時のコードは，コミットに残さない．

- [ ] **Step 1: 失敗するテストを書く**（`LocTests` を書き換える．今のテストの意味は残す）
  - `UiLanguage.All` は 22 個で，`Code` が Global Constraints の順．どの `Code` も `CultureInfo.GetCultureInfo(Code)` が通る．`NativeName`・`FontFamily` は空でない．
  - `FromCode`: 22 個が往復する．`"JA"` → `Japanese`．`"xx"`・`""`・`null`・`"zh_Hans"` → `null`．
  - `FromCulture`（`[Theory]`）: `ja-JP` → `ja`，`de-AT` → `de`，`zh-CN` → `zh-Hans`，`zh-TW` → `zh-Hant`，`pt-PT` → `pt-BR`，`nn-NO` → `nb`，`en-GB` → `en-GB`，`en-AU` → `en`，`fi-FI` → `en`，`""` → `en`．
  - `en`・`ja` の表は，`Texts.Keys` の全部を持つ．値は空でなく，前後に空白が無い．
  - ファイルがある言語のどれも: 鍵が `Texts.Keys` に入っている．差し込みの番号の集まり（`{0}`，`{1:…}` など）が英語と同じ．`ja` は「，」「．」の決まり（今のテスト）のまま．
  - 英語の `menu.file` は `File`，日本語は `ファイル`．`Texts.Get(UiLanguage.FromCode("de")!, "menu.file")` は，`de.json` が無い間は `File`．知らない鍵は，鍵そのもの．
  - `Texts.Parse`: `{"a":"b"}` → 1 件．`[]`・`{"a":1}`・`{"a":"b","a":"c"}`・`{` → `FormatException`．
  - `Loc.Format`: 訳が `"{0"` のような壊れた文言のとき，例外を出さず，英語の文言で出す（`Texts` に試験用の入口が要るなら，`internal` で足す）．
  - `Loc.DataLanguage`: `ja` → `ja-JP`，`en` → `en-US`，`de` → `de`，`zh-Hans` → `zh-Hans`．
  - `MainViewModel`: 言語の一覧が 22 個で，ラベルが `NativeName`．設定の言語が `xx` のとき，落ちずに `FromCulture` の結果で始まる．言語を `de` にすると，設定に `de` が入り，次の起動で `de` になる．
- [ ] **Step 2: 失敗を確かめる**
- [ ] **Step 3: 実装する．** `enum` を使っていた所（`switch`，既定の引数，`[InlineData(UiLanguage.…)]`）は，意味を変えずに書き換える．`Texts.LoadErrors` は，起動のときにアプリのログへ出す．
- [ ] **Step 4: ソリューションをビルドし（警告 0），App と Core のテストを全部通す**
- [ ] **Step 5: コミット** — `refactor(app): 文言を言語ごとのファイルに移し，言語を 22 個選べるようにする`

### Task 4: 言語ごとのフォント（軽）

**Files:**
- Modify: `src/YuukaDev.FactoryPlanner.App/Themes/Controls.xaml`（`AppFont` を `StaticResource` で引いている所を `DynamicResource` に）と，言語が変わったときに `AppFont` を差し替える所（テーマの切り替え `Themes/AppTheme.cs` の近くか，`App.xaml.cs`．作り手が決める）
- Test: `tests/YuukaDev.FactoryPlanner.App.Tests/`（窓を使う今のテストの作りに合わせる）

**Interfaces:**
- Consumes: `UiLanguage.FontFamily`，`Loc.LanguageChanged`

- [ ] **Step 1: 実装する．** 起動のときと，言語が変わったときに，`AppFont` を `new FontFamily(language.FontFamily)` にする．
- [ ] **Step 2: テストを書く．** 窓の中の文字のフォントが，`ko` にすると `Malgun Gothic` で始まり，`ja` に戻すと `Noto Sans JP` で始まる．`de` は `Segoe UI`．
- [ ] **Step 3: App のテストを全部通す**
- [ ] **Step 4: コミット** — `feat(app): 言語に合わせてフォントを切り替える`

### Task 5: MOD のゲーム内の文言を表にする（重．ゲームの中で動くコード）

**Files:**
- Create: `src/YuukaDev.FactoryPlanner.Export/ModTexts.cs`
- Modify: `mod/FactoryPlannerExport/SelectionTool.cs`（`Text(english, japanese)` と `IsJapanese` をやめる）．ゲームの画面に出す文言が MOD のほかの場所にもあれば，同じ表に移す．
- Test: `tests/YuukaDev.FactoryPlanner.Core.Tests/Export/ModTextsTests.cs`

**Interfaces:**
- Consumes: `LanguageMatch.Pick`
- Produces: `public static class ModTexts`: 鍵の定数 `Button`，`Exported`（`{0}` = 機械の数，`{1}` = 線の数），`PartlyUnread`，`Truncated`，`Separator`（文と文の間），`NoMachines`，`Failed`．`Languages`（表にある言語のコード），`Keys`，`Get(string? cultureId, string key)`（`LanguageMatch.Pick(cultureId, Languages)` の言語 → 英語 → 鍵），`Format(string? cultureId, string key, params object[] args)`（差し込みで例外が出たら英語で）．

この Task では英語と日本語だけを入れる．出る文は，今と 1 文字も変わらないこと:
- 英語: `Export to Factory Planner`／`Exported to Factory Planner (machines: {0}, links: {1})`／`Some buildings could not be read`／`Reading stopped at the limit`／間は `. `／`No machine with a recipe in the selected area`／`Export to Factory Planner failed. See the game log.`
- 日本語: `Factory Planner へ書き出す`／`機械 {0} 台・線 {1} 本を書き出しました`／`一部の建物を読めませんでした`／`上限で打ち切りました`／間は `．`／`箱にできる機械がありません`／`Factory Planner への書き出しに失敗しました．ゲームのログを見てください．`

- [ ] **Step 1: 失敗するテストを書く．** 上の文が出る（組み立てたあとの文も）．`ja-JP` → 日本語，`en-US`・`null`・`fi-FI` → 英語．知らない鍵は鍵．どの言語も，鍵が英語にあり，差し込みの番号の集まりが英語と同じ．
- [ ] **Step 2: 失敗を確かめる**
- [ ] **Step 3: 実装し，`SelectionTool` を書き換える．** 文言の取り出しは今と同じく `try` の中で行い，例外はゲームに出さない（英語で出す）．ゲームの言語は今と同じ `LocalizationManager.CurrentLangInfo.CultureInfoId`（`NoInlining` の分け方は今のまま）．
- [ ] **Step 4: MOD とソリューションをビルドし（警告 0），Core のテストを通す**
- [ ] **Step 5: コミット** — `refactor(mod): ゲーム内の文言を，言語ごとの表にする`

### Task 6: 20 言語の訳を入れる（軽．量が多い）

この Task は，進め役（本体）が下ごしらえをして，訳す役に分けて頼み，最後に 1 体が取り込む．

**下ごしらえ（進め役）:**
- 用語の表を，**リポジトリの外**（セッションの作業用フォルダ）に作る: ゲームの `Translations\en.json` から，アプリの英語の文言に出てくるゲームの用語（集落，人口，ユニティ，維持費，計算力，電力，労働者，レシピ，製品，建物，住宅，食料，医療，埋め立て，農場，作物，肥沃度，研究，建設 など）の鍵を見つけ，各言語のファイルの同じ鍵の語を並べる．
- 訳す役に渡すもの: `en.json`，`ja.json`（意味の手がかり），`ModTexts` の英語の 7 つ，その言語の用語の表，訳の決まり（設計書の「訳の作り方」）．

**訳す役（5 体．同時に動かす．リポジトリのファイルは変えない）:**
- 組: `de, nl, sv, nb`／`fr, es, it, ca, pt-BR`／`pl, cs, hu, et`／`ru, uk, tr`／`ko, zh-Hans, zh-Hant, en-GB`
- 出すもの（計画の作業フォルダ `.superpowers\sdd\…\translations\`）: `<Code>.json`（アプリ．鍵の順は `en.json` と同じ）と `mod-<Code>.json`（MOD の 7 つ）．`en-GB` は，英語と違う文言だけ（無ければ `{}`）．

**取り込み（1 体）:**

**Files:**
- Create: `src/YuukaDev.FactoryPlanner.App/Localization/Strings/<Code>.json`（20 個）
- Modify: `src/YuukaDev.FactoryPlanner.Export/ModTexts.cs`（20 言語を足す）
- Test: `LocTests`・`ModTextsTests` に足す

- [ ] **Step 1: テストを足す．** `en`・`ja` のほかの言語（`en-GB` を除く）は，`Texts.Keys` の全部を持ち，空でなく，前後に空白が無い．`ModTexts.Languages` は 22 個で，`en-GB` を除いて鍵が全部ある．`Factory Planner` と `.fplan` を含む英語の文言は，訳でもそのまま含む．
- [ ] **Step 2: ファイルを取り込み，テストを通す．** 落ちた所は，意味を変えずに直す（差し込みの抜け，空白，鍵の順）．意味が怪しい訳を見つけたら，直して報告に書く．
- [ ] **Step 3: ソリューションと MOD をビルドし（警告 0），App と Core のテストを全部通す**
- [ ] **Step 4: コミット** — `feat(app): 20 言語の訳を足す` と `feat(mod): ゲーム内の文言に 20 言語の訳を足す`

### Task 7: 長い文言で切れない画面にする（軽）

**Files:**
- Modify: 切れた所の XAML（`MainWindow.xaml`，`Views/*.xaml`，`Themes/Controls.xaml`）と，短くする訳（`Strings/*.json`）

- [ ] **Step 1: 主な画面を撮る．** 今のテストの撮り方（窓を画像にする）で，`de`・`ru`・`fr`・`hu`・`ko`・`zh-Hans` と，比べるための `en`・`ja` を撮り，計画の作業フォルダに置いて，自分で見る．画面: 上の帯，左の欄（タブ 3 つ），計画（箱），ライン，集落，差し引き，手入力の窓．
- [ ] **Step 2: 切れている所・重なっている所を直す．** 幅を文言に合わせて広げるか，省略（…）とツールチップにする．日本語と英語の見た目を変えない．直したあと撮り直して見る．
- [ ] **Step 3: App のテストを全部通す**
- [ ] **Step 4: コミット** — `fix(app): 長い文言で切れる所を直す`．報告に，直した所と，直せなかった所を書く．

### Task 8: 文書（軽）

**Files:**
- Modify: `README.md`（英語・日本語の両方），`CHANGELOG.md`，設計書（作ってみて変わった所）

- [ ] **Step 1: README に書く．** 対応する言語の一覧，言語の選ばれ方（Windows の言語，無ければ英語．上の帯で変えられる），製品の名前は書き出したときのゲームの言語と英語で出ること，英語と日本語のほかは機械翻訳であること，直しの送り方（`src/YuukaDev.FactoryPlanner.App/Localization/Strings/<コード>.json` を直して PR，または issue）．
- [ ] **Step 2: CHANGELOG の「Unreleased」に書く．**
- [ ] **Step 3: コミット** — `docs: 対応する言語と，訳の直しの送り方を書く`

---

## 最後に，作者が手で確かめること

1. 上の帯の言語の欄に 22 個が出て，選ぶと，その場で文言とフォントが変わる．
2. ドイツ語・ロシア語・韓国語・簡体字で，主な画面の文言が切れていない．字の形がおかしくない．
3. `%LOCALAPPDATA%\FactoryPlanner` の設定から言語を消して起動すると，日本語の Windows では日本語で始まる．
4. ゲームを別の言語（例: English，Deutsch）にしてセーブを読み込み，データを書き出す → アプリをその言語にすると，製品の名前もその言語で出る．
5. ゲームを別の言語にして，MOD のボタンの名前と知らせが，その言語で出る（`tools\install.ps1` で MOD を入れ直してから）．
