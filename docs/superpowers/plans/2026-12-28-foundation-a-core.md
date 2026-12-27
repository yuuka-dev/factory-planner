# Factory Planner 1 段目 A: 土台と計算（Core） Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** ゲームも画面も無しで，データセットを読み，計画を組み，流量・過不足・収支を計算し，計画を保存・読み込み・元に戻せるライブラリ（Core）を，テスト付きで作る．

**Architecture:** Core は WPF に依存しない .NET 11 のライブラリ．計画は変更できない値（record と `ImmutableList`）で持ち，編集は「新しい計画を返す関数」，元に戻す・やり直しは計画のスナップショットの履歴にする．計算は `PlanCalculator.Calculate(plan, dataset)` という純粋な関数で，量は分数（`Rational`）で持って誤差を出さない．データセットの形式は `netstandard2.0` の小さなプロジェクト 1 か所に定義する（書き出し MOD は，あとで同じソースを取り込む）．

**Tech Stack:** C#（LangVersion latest），.NET SDK 11.0.101，`System.Text.Json`，`System.Collections.Immutable`，`System.Numerics.BigInteger`，xunit v3 4.0.4 + Microsoft.Testing.Platform，coverlet.MTP．

**Spec:** `docs/superpowers/specs/2026-12-27-factory-planner-foundation-design.md`（とくに「データセット」「計算」「計画ファイル」「データの切り替え」「言語」「テスト」）．実装者は，自分の Task に関わる節を読むこと．

## この計画の位置づけ

設計書の 1 段目は，3 本の計画に分ける．この計画は A．B と C は，A が終わってから書く．

| 計画 | 中身 |
|---|---|
| **A（これ）** | ソリューションの土台，データセットの形式・書き手・読み手，見本のデータ，計画のモデル，計算，計画ファイル，元に戻す・やり直し，候補と台数 |
| B | 画面（`YuukaDev.FactoryPlanner.App`．WPF + Nodify），設定とログ，配り方，README |
| C | 書き出し MOD（`FactoryPlannerExport`．net48），入れる・外す道具，実機での確かめ |

## Global Constraints

- **触らないもの**: ゲームのフォルダ（Steam のインストール先，`%APPDATA%\Captain of Industry`），`%LOCALAPPDATA%\FactoryPlanner`，ほかのリポジトリ．テストが書くのは `%TEMP%\FactoryPlannerTests\` の下だけ．ネットワークは NuGet の復元だけ．
- ゲームが起動していることを前提にしない．外部へ通信しない．
- ゲームのファイル（DLL，アイコン，翻訳）と，実機から書き出したデータセットを，リポジトリに入れない．見本とテストのデータは架空にする（ゲームの名前・数字・画像を使わない）．
- 開いた計画の中身を，黙って消さない・書き換えない（データに無い箱も，計画の中には残す）．
- 量はすべて月あたり．1 か月 = 600 ティック．1 台あたりの量 = 量 × 600 ÷ 所要ティック（`isRate` の付いた量は，割らずにそのまま）．
- 計算は丸めない（余り 0 が，ごく小さい正や負の数にならない）．表示は，整数はそのまま，端数は小数第 1 位まで（四捨五入）．
- 台数は 1 以上の整数．
- 捨てるレシピ = `destroyReason` が `"DumpedOnTerrain"`．
- ファイルは BOM なしの UTF-8．保存は，一時ファイルに書いてから置き換える．
- データセットの `formatVersion` は 1．計画ファイルの `formatVersion` は 1，拡張子は `.fplan`．
- `net11.0`（Core とテスト），`netstandard2.0`（データセットの形式）．名前空間は `YuukaDev.FactoryPlanner.*`．ライセンスは `GPL-3.0-only`．警告はエラー扱い．
- コメントと docstring は日本語（句読点は「，」「．」）．テストのメソッド名は英語で，上に日本語のコメントを 1 行（PlayLedger と同じ）．テストのクラスは，フォルダに関係なく，名前空間 `YuukaDev.FactoryPlanner.Core.Tests` に置く．
- コミットは Task ごと．形式は `<型>(スコープ): 日本語の題`．`Co-Authored-By` などの行は付けない．
- フォルダの名前に `Log`，`Logs`，`Debug`，`Release`，`Packages`，`publish` を使わない（`.gitignore` に当たって追跡されない）．
- **テストの期待値は設計書から来ている．** 通らないときは実装を直す．期待値のほうが間違っていると考えたら，直さずに，理由を付けて報告する．

## Review Focus

設計書が言外に求めているが，放っておくとどのテストも踏まない入力．それぞれ，持ち主の Task にテストを置いた．

1. 計画ファイルが，いまのデータに無い口（製品）や，量が決まっていない出口を指す線を持っている → 落ちずに，その線だけを計算から外す（Task 8 `Calculate_LinkToPortNotInRecipe_IsIgnored`，Task 6 `CheckLink_*`）．
2. データセットの `durationTicks` が 0 以下，量が負 → 0 で割らない．そのレシピを読み飛ばして，警告に残す（Task 3 `Parse_RecipeWithNonPositiveDuration_IsSkippedWithWarning`，`Parse_NegativeQuantity_SkipsRecipeWithWarning`）．
3. アイコンの名前に `..\` やフォルダの区切りが入っている → データセットのフォルダの外を指さない．アイコン無しとして扱う（Task 3 `ResolveIconPath_RejectsNamesThatAreNotPlainFileNames`）．
4. 箱が輪になっている計画（A → B → A）→ 計算が終わり，結果が決まる（Task 8 `Calculate_CycleBetweenTwoMachines_Terminates`）．
5. 手入力の箱に，同じ製品の行が 2 つある → 足して 1 つの口として扱う（Task 6 `Describe_ManualNodeWithDuplicateRows_MergesThem`）．

## File Structure

```
factory-planner/
├ FactoryPlanner.slnx                    ソリューション
├ Directory.Build.props, global.json    PlayLedger と同じ設定
├ LICENSE                                GPL-3.0 の全文
├ src/
│  ├ YuukaDev.FactoryPlanner.DatasetFormat/        netstandard2.0．dataset.json の項目名・入れ物・書き手（MOD と共有するソース）
│  │  ├ DatasetFields.cs                 項目の名前と，決まった値（ここが唯一の定義）
│  │  ├ DatasetDto.cs                    書き出す中身の入れ物
│  │  └ DatasetJsonWriter.cs             入れ物 → JSON の文字列
│  └ YuukaDev.FactoryPlanner.Core/                  net11.0
│     ├ Numerics/Rational.cs             誤差のない分数
│     ├ Numerics/QuantityFormat.cs       量の表示
│     ├ Datasets/Dataset.cs              データセットのモデル（建物・レシピ・製品・MOD）
│     ├ Datasets/LocalizedNames.cs       言語ごとの名前と，無いときの代わり
│     ├ Datasets/DatasetReader.cs        dataset.json → モデル
│     ├ Datasets/DatasetException.cs     読めなかった理由
│     ├ Datasets/DatasetCatalog.cs       データセットの一覧
│     ├ Plans/Plan.cs                    計画のモデル（箱・線）
│     ├ Plans/PlanEdits.cs               編集（新しい計画を返す）
│     ├ Plans/PlanFile.cs                .fplan の読み書き
│     ├ Plans/PlanFileException.cs       開けなかった理由
│     ├ Plans/PlanHistory.cs             元に戻す・やり直し
│     ├ Calculation/PortLookup.cs        箱の口と量，つなげるかの判定
│     ├ Calculation/FlowSolver.cs        1 つの網の流し方
│     ├ Calculation/CalcResult.cs        計算結果の型
│     ├ Calculation/PlanCalculator.cs    計画全体の計算
│     ├ Candidates/RecipeCandidates.cs   製品を作る／使うレシピの候補
│     └ Candidates/MachineCount.cs       必要量を満たす台数，手入力の箱の量
└ tests/
   ├ YuukaDev.FactoryPlanner.Core.Tests/           xunit v3
   │  ├ GlobalUsings.cs, TempFolder.cs, TestData.cs
   │  └ Numerics/ Datasets/ Plans/ Calculation/ Candidates/   （製品側と同じ分け方）
   └ data/sample/                        見本のデータ（架空）: dataset.json と icons/*.png
```

## 全 Task に共通の進め方

- コマンドは，リポジトリの直下（`C:\dev\repo\public\factory-planner`）で，PowerShell から実行する．
- ビルド: `dotnet build FactoryPlanner.slnx` → 終了コード 0，警告 0，エラー 0．
- テスト: `dotnet test --solution FactoryPlanner.slnx` → 終了コード 0，失敗 0．
- 「重」の Task は，テストを先に書き，落ちるのを見てから（コンパイルエラーも「落ちた」に数える）実装する．
- 新しい名前空間を作ったら，`tests/YuukaDev.FactoryPlanner.Core.Tests/GlobalUsings.cs` に `global using` を足す．
- 表で書いたテスト（Task 3）は，1 行を 1 つのテスト（`[Fact]` か `[Theory]`）にする．名前・入力・期待は，表のとおり．
- 計画のテストのコードが，そのままではコンパイルできないときは，期待値と確かめる内容を変えずに，書き方だけを直してよい．直した所は報告に書く．（コレクション式の `Assert.Equal`，`ImmutableArray` どうしの `Assert.Equal`，値を返すラムダの `Assert.Throws`，`JsonWriterOptions.NewLine` は，この PC の道具で通ることを確かめてある．）

## この計画で決めた細部（設計書に書いていないもの．設計者の判断）

- 量の表示: 整数でない量は，丸めて整数になっても小数第 1 位まで出す（2.99 → `3.0`）．
- 「手入力の箱で入れる」の量: 小数で正確に書けない量（100/3 など）は，小数第 1 位に切り上げる（不足を残さないため．箱に 0.1 未満の余りが出る）．
- 収支の「不足」に添える「作る量」は，その製品の出口の量の合計（手入力の箱も入れる）．「使う量」は，ふつうの入口の必要量の合計（捨てる入口は入れない）．
- 収支の行の順は，量の大きい順（同じなら製品の ID の順）．
- 中身がおかしい計画ファイル（台数が 0，箱の ID の重なり，など）は，直して開くのではなく，開かない（黙って書き換えないため）．先の箱が無い線は，消さずに持つ．
- データセットの読み手は，おかしな 1 件（ID が無い，時間が 0 以下，など）だけを読み飛ばして，残りを読む．読み飛ばしたものは `Warnings` に残す．
- 同じ側に同じ製品が 2 回出る口は，読む側でも 1 つにまとめる．
- 元に戻す・やり直しは，計画のスナップショットの履歴にする．
- 箱の ID は `n<数>`．
- データセットの形式は，`netstandard2.0` の小さなプロジェクトに置く（MOD には，あとで同じソースを取り込む）．

### 実装と，最後のレビューで決めたこと（あとから書き足した）

各 Task の本文には入れていない．コードとテストは，ここに書いたとおりになっている．

- 網の頂点は「箱の ID と，出口か入口か」の組にする．同じ箱が，同じ製品の出口と入口の両方を持っていても，線でつながっていなければ，別の網になる（「あと k 台」の「出口を持つ箱がちょうど 1 つ」も，この網の単位で数える）．
- まったく同じ線が 2 回ある計画でも，例外にしない．1 本として扱う．
- 収支の「作る量」「使う量」には，量が決まっていない口を入れない．
- 不足を埋める台数が `int` に入らないほど大きいときは，「あと k 台」を出さない．
- 箱の ID が重なっている計画（ファイルからは開けないが，コードからは作れる）は，最初の 1 つだけを計算する．量が負の口につながる線は，計算に入れない．
- 履歴（`PlanHistory`）: 「同じインスタンスか」は，参照で比べる．`Changed` は，`Current`・`CanUndo`・`CanRedo`・`IsDirty` のどれかが実際に変わったときだけ出す．
- 「手入力の箱で入れる」の量が `decimal` に入らないほど大きいときは，`decimal.MaxValue` にする（例外にしない）．
- 対象の製品の，1 台あたりの量が 0 以下のレシピは，候補に入れない（量が決まっていないレシピと同じ扱い）．
- レシピの片側の口は，`PortLookup.RecipePorts(レシピ, 向き, 台数)` で出す．箱の口（`Describe`）と，候補の量（`RecipeCandidates`）が，同じ関数を使う．
- 量の表示（`QuantityFormat.Format`）は，`decimal` を通さない（桁の大きい量でも落ちない）．「-」は，丸めた結果が 0 でない負の数にだけ付ける．
- データセットの読み手は，`dataset.json` を，置き換えと削除を許す開き方（`FileShare.Read | FileShare.Delete`）で読む．ゲームの名前が空か，空白だけのときは，フォルダの名前を使う．
- 一覧の 1 件（`DatasetEntry`）は，読めなかった理由（`Error`．説明と，元の例外）を持つ．
- テストの例に使う ID は，架空のものにする．Task 5 の `SpecExample` は，設計書の例と同じ形で，ID だけを見本のデータのものに替えた．

---

### Task 1（重）: 土台と，誤差のない数（Rational）

**Files:**
- Create: `FactoryPlanner.slnx`，`Directory.Build.props`，`global.json`，`LICENSE`
- Create: `src/YuukaDev.FactoryPlanner.Core/YuukaDev.FactoryPlanner.Core.csproj`
- Create: `src/YuukaDev.FactoryPlanner.Core/Numerics/Rational.cs`，`Numerics/QuantityFormat.cs`
- Create: `tests/YuukaDev.FactoryPlanner.Core.Tests/YuukaDev.FactoryPlanner.Core.Tests.csproj`，`GlobalUsings.cs`，`TempFolder.cs`
- Test: `tests/YuukaDev.FactoryPlanner.Core.Tests/Numerics/RationalTests.cs`，`Numerics/QuantityFormatTests.cs`

**Interfaces:**
- Consumes: なし．
- Produces（名前空間 `YuukaDev.FactoryPlanner.Core.Numerics`）:

```csharp
public readonly struct Rational : IEquatable<Rational>, IComparable<Rational>
{
    public Rational(BigInteger numerator, BigInteger denominator);  // 約分し，分母を正にする．分母 0 は DivideByZeroException
    public BigInteger Numerator { get; }
    public BigInteger Denominator { get; }                          // default(Rational) でも 1 を返す
    public static Rational Zero { get; }
    public static Rational One { get; }
    public bool IsZero { get; }
    public bool IsInteger { get; }
    public int Sign { get; }                                        // -1 / 0 / 1
    public static implicit operator Rational(int value);
    public static implicit operator Rational(long value);
    public static Rational FromDecimal(decimal value);              // 正確に
    public bool TryToExactDecimal(out decimal value);               // 小数で正確に書けるときだけ true（書けないときの value は 0）
    public decimal ToDecimalRounded(int decimals);                  // 四捨五入（ちょうど半分は，0 から遠い方へ）
    public Rational CeilingToDecimals(int decimals);                // 小数第 decimals 位に切り上げ
    public BigInteger Ceiling();                                    // この数以上の，最小の整数
    public static Rational Min(Rational a, Rational b);
    public static Rational Max(Rational a, Rational b);
    // 演算子: + - * /（0 で割ると DivideByZeroException），単項 -，== != < > <= >=
    public override string ToString();                              // "3/7"．整数なら "3"（デバッグ用）
}

public static class QuantityFormat
{
    // 整数はそのまま，端数は小数第 1 位まで（四捨五入）．桁区切りなし．小数点は「.」（PC の文化に依存しない）．負の数の記号は「-」
    public static string Format(Rational value);
}
```

- テスト用（名前空間 `YuukaDev.FactoryPlanner.Core.Tests`）: `public sealed class TempFolder : IDisposable { public TempFolder(); public string Path { get; } public string File(string name); public void Dispose(); }`．`%TEMP%\FactoryPlannerTests\<guid>` を作り，`Dispose` で中身ごと消す（消せなくても例外にしない）．

- [ ] **Step 1: 土台のファイルを作る**

`Directory.Build.props`:

```xml
<Project>
  <PropertyGroup>
    <LangVersion>latest</LangVersion>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
    <Authors>YuukaDev</Authors>
    <PackageLicenseExpression>GPL-3.0-only</PackageLicenseExpression>
  </PropertyGroup>
</Project>
```

`global.json`:

```json
{
  "test": {
    "runner": "Microsoft.Testing.Platform"
  }
}
```

`FactoryPlanner.slnx`:

```xml
<Solution>
  <Folder Name="/src/">
    <Project Path="src/YuukaDev.FactoryPlanner.Core/YuukaDev.FactoryPlanner.Core.csproj" />
  </Folder>
  <Folder Name="/tests/">
    <Project Path="tests/YuukaDev.FactoryPlanner.Core.Tests/YuukaDev.FactoryPlanner.Core.Tests.csproj" />
  </Folder>
</Solution>
```

`src/YuukaDev.FactoryPlanner.Core/YuukaDev.FactoryPlanner.Core.csproj`:

```xml
<Project Sdk="Microsoft.NET.Sdk">

  <PropertyGroup>
    <TargetFramework>net11.0</TargetFramework>
  </PropertyGroup>

  <ItemGroup>
    <InternalsVisibleTo Include="YuukaDev.FactoryPlanner.Core.Tests" />
  </ItemGroup>

</Project>
```

`tests/YuukaDev.FactoryPlanner.Core.Tests/YuukaDev.FactoryPlanner.Core.Tests.csproj`:

```xml
<Project Sdk="Microsoft.NET.Sdk">

  <PropertyGroup>
    <TargetFramework>net11.0</TargetFramework>
    <OutputType>Exe</OutputType>
    <IsPackable>false</IsPackable>
  </PropertyGroup>

  <ItemGroup>
    <Using Include="Xunit" />
  </ItemGroup>

  <ItemGroup>
    <ProjectReference Include="..\..\src\YuukaDev.FactoryPlanner.Core\YuukaDev.FactoryPlanner.Core.csproj" />
  </ItemGroup>

  <ItemGroup>
    <PackageReference Include="coverlet.MTP" Version="10.1.1" />
    <PackageReference Include="Microsoft.NET.Test.Sdk" Version="18.13.0" />
    <PackageReference Include="xunit.runner.visualstudio" Version="4.0.2">
      <IncludeAssets>runtime; build; native; contentfiles; analyzers; buildtransitive</IncludeAssets>
      <PrivateAssets>all</PrivateAssets>
    </PackageReference>
    <PackageReference Include="xunit.v3" Version="4.0.4" />
  </ItemGroup>

</Project>
```

`LICENSE`: GPL-3.0 の全文．同じ PC の `C:\dev\repo\public\PlayLedger\LICENSE`（675 行）を，そのまま写す（`Copy-Item`）．

`GlobalUsings.cs`: `System.Globalization`，`System.Numerics`，`YuukaDev.FactoryPlanner.Core.Numerics` の `global using`．

- [ ] **Step 2: テストを書く**

`Numerics/RationalTests.cs`:

```csharp
namespace YuukaDev.FactoryPlanner.Core.Tests;

public class RationalTests
{
    private static Rational R(long n, long d = 1) => new(n, d);
    private static decimal Dec(string text) => decimal.Parse(text, CultureInfo.InvariantCulture);

    // 約分し，分母を正にする
    [Theory]
    [InlineData(6, 4, 3, 2)]
    [InlineData(1, -2, -1, 2)]
    [InlineData(0, 5, 0, 1)]
    [InlineData(-6, -3, 2, 1)]
    public void Constructor_Normalizes(long n, long d, long expectedN, long expectedD)
    {
        var r = R(n, d);
        Assert.Equal(new BigInteger(expectedN), r.Numerator);
        Assert.Equal(new BigInteger(expectedD), r.Denominator);
    }

    // 分母 0 は作れない
    [Fact]
    public void Constructor_ZeroDenominator_Throws() => Assert.Throws<DivideByZeroException>(() => R(1, 0));

    // default は 0 として振る舞う
    [Fact]
    public void Default_BehavesAsZero()
    {
        Rational d = default;
        Assert.True(d.IsZero);
        Assert.Equal(BigInteger.One, d.Denominator);
        Assert.Equal(Rational.Zero, d);
        Assert.Equal(Rational.Zero.GetHashCode(), d.GetHashCode());
        Assert.Equal(R(1), d + 1);
        Assert.Equal("0", d.ToString());
    }

    // 四則．割り切れない量でも誤差が出ない
    [Fact]
    public void Arithmetic_IsExact()
    {
        Assert.Equal(R(1, 2), R(1, 3) + R(1, 6));
        Assert.Equal(R(1), R(1, 3) * 3);
        Assert.True((R(100, 3) * 3 - 100).IsZero);
        Assert.True((R(1) - R(1, 3) - R(1, 3) - R(1, 3)).IsZero);
        Assert.Equal(R(3, 2), R(1, 2) / R(1, 3));
        Assert.Equal(R(-1, 2), -R(1, 2));
    }

    // 0 では割れない
    [Fact]
    public void Divide_ByZero_Throws() => Assert.Throws<DivideByZeroException>(() => R(1) / Rational.Zero);

    // 大小と等しさ
    [Fact]
    public void Comparison_Works()
    {
        Assert.True(R(1, 3) < R(1, 2));
        Assert.True(R(-1, 2) < R(1, 3));
        Assert.True(R(2, 4) == R(1, 2));
        Assert.True(R(1, 2) >= R(1, 2));
        Assert.Equal(R(1, 3), Rational.Min(R(1, 3), R(1, 2)));
        Assert.Equal(R(1, 2), Rational.Max(R(1, 3), R(1, 2)));
        Assert.Equal(-1, R(-5).Sign);
        Assert.True(R(4, 2).IsInteger);
        Assert.False(R(1, 2).IsInteger);
        Assert.Equal("3/7", R(3, 7).ToString());
    }

    // 小数から，正確に作る
    [Theory]
    [InlineData("12.5", 25, 2)]
    [InlineData("0.1", 1, 10)]
    [InlineData("-3", -3, 1)]
    [InlineData("0", 0, 1)]
    [InlineData("2.50", 5, 2)]
    public void FromDecimal_IsExact(string text, long n, long d) => Assert.Equal(R(n, d), Rational.FromDecimal(Dec(text)));

    // 小数で正確に書けるのは，分母の素因数が 2 と 5 だけのとき
    [Theory]
    [InlineData(25, 2, true, "12.5")]
    [InlineData(1, 8, true, "0.125")]
    [InlineData(7, 1, true, "7")]
    [InlineData(1, 3, false, "0")]
    [InlineData(100, 7, false, "0")]
    public void TryToExactDecimal_OnlyForTerminatingDecimals(long n, long d, bool expectedOk, string expected)
    {
        Assert.Equal(expectedOk, R(n, d).TryToExactDecimal(out var value));
        Assert.Equal(Dec(expected), value);
    }

    // この数以上の，最小の整数
    [Theory]
    [InlineData(7, 2, 4)]
    [InlineData(4, 1, 4)]
    [InlineData(-7, 2, -3)]
    [InlineData(0, 1, 0)]
    [InlineData(1, 1000, 1)]
    public void Ceiling_RoundsUp(long n, long d, long expected) => Assert.Equal(new BigInteger(expected), R(n, d).Ceiling());

    // 小数第 1 位に切り上げ
    [Theory]
    [InlineData(100, 3, 167, 5)]     // 33.33… → 33.4
    [InlineData(49, 4, 123, 10)]     // 12.25 → 12.3
    [InlineData(5, 1, 5, 1)]
    [InlineData(1, 1000, 1, 10)]
    public void CeilingToDecimals_OnePlace(long n, long d, long expectedN, long expectedD) =>
        Assert.Equal(R(expectedN, expectedD), R(n, d).CeilingToDecimals(1));

    // 四捨五入（ちょうど半分は，0 から遠い方へ）
    [Theory]
    [InlineData(64, 3, "21.3")]
    [InlineData(80, 3, "26.7")]
    [InlineData(1, 20, "0.1")]
    [InlineData(1, 4, "0.3")]
    [InlineData(-1, 4, "-0.3")]
    [InlineData(60, 1, "60")]
    public void ToDecimalRounded_OnePlace(long n, long d, string expected) => Assert.Equal(Dec(expected), R(n, d).ToDecimalRounded(1));
}
```

`Numerics/QuantityFormatTests.cs`:

```csharp
namespace YuukaDev.FactoryPlanner.Core.Tests;

public class QuantityFormatTests
{
    // 整数はそのまま，端数は小数第 1 位まで
    [Theory]
    [InlineData(60, 1, "60")]
    [InlineData(64, 3, "21.3")]
    [InlineData(1, 4, "0.3")]
    [InlineData(299, 100, "3.0")]     // 整数でない量は，丸めて整数になっても小数第 1 位まで出す
    [InlineData(0, 1, "0")]
    [InlineData(1000000, 1, "1000000")]
    [InlineData(-25, 2, "-12.5")]
    public void Format_IntegersAsIs_OthersToOneDecimal(long n, long d, string expected) =>
        Assert.Equal(expected, QuantityFormat.Format(new Rational(n, d)));

    // PC の文化に依存しない（小数点は「.」）
    [Fact]
    public void Format_IgnoresCurrentCulture()
    {
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            Assert.Equal("21.3", QuantityFormat.Format(new Rational(64, 3)));
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }
}
```

- [ ] **Step 3: 落ちるのを見る**

Run: `dotnet test --solution FactoryPlanner.slnx`
Expected: コンパイルエラー（`Rational` が無い）．

- [ ] **Step 4: `Rational`，`QuantityFormat`，`TempFolder` を実装する**

`Rational` は `BigInteger` の分子・分母を持つ．分母を表すフィールドの既定値（0）を「1」として読むこと（`default(Rational)` のため）．`GetHashCode` と `Equals` は，約分したあとの値で比べる．

- [ ] **Step 5: 通るのを見る**

Run: `dotnet build FactoryPlanner.slnx` と `dotnet test --solution FactoryPlanner.slnx`
Expected: 警告 0，失敗 0．

- [ ] **Step 6: コミット（2 つ）**

```powershell
git add FactoryPlanner.slnx Directory.Build.props global.json LICENSE src/YuukaDev.FactoryPlanner.Core/YuukaDev.FactoryPlanner.Core.csproj tests/YuukaDev.FactoryPlanner.Core.Tests/YuukaDev.FactoryPlanner.Core.Tests.csproj tests/YuukaDev.FactoryPlanner.Core.Tests/TempFolder.cs
git commit -m "chore: ソリューションとプロジェクトの土台を追加"
git add src/YuukaDev.FactoryPlanner.Core/Numerics tests/YuukaDev.FactoryPlanner.Core.Tests
git commit -m "feat(core): 誤差のない数（Rational）と量の表示を追加"
```

（1 つ目のコミットには，テストも `GlobalUsings.cs` も入れない．その時点でビルドが通ればよい．）

---

### Task 2（重）: データセットの形式と書き手

**Files:**
- Create: `src/YuukaDev.FactoryPlanner.DatasetFormat/YuukaDev.FactoryPlanner.DatasetFormat.csproj`，`DatasetFields.cs`，`DatasetDto.cs`，`DatasetJsonWriter.cs`
- Modify: `FactoryPlanner.slnx`（`/src/` に足す），`src/YuukaDev.FactoryPlanner.Core/YuukaDev.FactoryPlanner.Core.csproj`（`ProjectReference` を足す）
- Test: `tests/YuukaDev.FactoryPlanner.Core.Tests/Datasets/DatasetJsonWriterTests.cs`

**Interfaces:**
- Consumes: なし．
- Produces（名前空間 `YuukaDev.FactoryPlanner.DatasetFormat`）:

```csharp
public static class DatasetFields
{
    public const int CurrentFormatVersion = 1;
    public const string FileName = "dataset.json";
    public const string IconsFolder = "icons";
    // 項目の名前
    public const string FormatVersion = "formatVersion", ExportedAtUtc = "exportedAtUtc", Game = "game", Name = "name", Version = "version",
        Languages = "languages", Mods = "mods", Id = "id", DisplayName = "displayName", Kind = "kind",
        Products = "products", Names = "names", Mod = "mod", Icon = "icon",
        Buildings = "buildings", IsUnlocked = "isUnlocked", Workers = "workers", Recipes = "recipes",
        DurationTicks = "durationTicks", DestroyReason = "destroyReason", ElectricityKw = "electricityKw", GeneratedKw = "generatedKw",
        Inputs = "inputs", Outputs = "outputs", Product = "product", Quantity = "quantity", IsRate = "isRate";
    // 決まった値
    public const string ModKindCore = "core", ModKindDlc = "dlc", ModKindThirdParty = "thirdParty";
    public const string ProductKindCountable = "countable", ProductKindLoose = "loose", ProductKindFluid = "fluid",
        ProductKindMolten = "molten", ProductKindVirtual = "virtual";
    public const string DestroyReasonDumpedOnTerrain = "DumpedOnTerrain";
}

public sealed class DatasetDto
{
    public int FormatVersion { get; set; }                  // 既定値は DatasetFields.CurrentFormatVersion
    public string ExportedAtUtc { get; set; }               // ISO 8601 の UTC．例 "2026-12-27T13:27:00Z"
    public string GameName { get; set; }
    public string GameVersion { get; set; }
    public List<string> Languages { get; }
    public List<ModDto> Mods { get; }
    public List<ProductDto> Products { get; }
    public List<BuildingDto> Buildings { get; }
}
public sealed class ModDto { public string Id, DisplayName, Version, Kind { get; set; } }
public sealed class ProductDto { public string Id, Kind, Mod { get; set; }  public string? Icon { get; set; }  public SortedDictionary<string, string> Names { get; } }
public sealed class BuildingDto { public string Id, Mod { get; set; }  public string? Icon { get; set; }  public bool IsUnlocked { get; set; }  public int Workers { get; set; }
    public SortedDictionary<string, string> Names { get; }  public List<RecipeDto> Recipes { get; } }
public sealed class RecipeDto { public string Id, DestroyReason { get; set; }  public bool IsUnlocked { get; set; }  public int DurationTicks { get; set; }
    public decimal ElectricityKw, GeneratedKw { get; set; }  public SortedDictionary<string, string> Names { get; }  public List<RecipeItemDto> Inputs, Outputs { get; } }
public sealed class RecipeItemDto { public string Product { get; set; }  public decimal? Quantity { get; set; }  public bool IsRate { get; set; } }

public static class DatasetJsonWriter
{
    public static string Write(DatasetDto dataset);         // JSON の文字列（字下げ 2 文字，改行は \n）
}
```

（上は省略した書き方．実際は 1 プロパティずつ書く．文字列の既定値は `""`．`Names` はどれも `StringComparer.Ordinal` の `SortedDictionary`．）

書き手の決まり:
- 項目の順は，設計書「データセット」の JSON の例のとおり．項目の名前は，必ず `DatasetFields` の定数を使う．
- `icon` が null なら `null` と書く．`quantity` が null なら `null` と書く．`isRate` は真のときだけ書く．レシピの `names` は，空でないときだけ書く（製品と建物の `names` は，空でも書く）．
- 数字は，PC の文化に依存しない書き方で，指数を使わず，末尾の余分な 0 を付けない（`2.50` → `2.5`，`10.0` → `10`）．
- 文字列は JSON の決まりどおりに逃がす（`"`，`\`，U+0020 より前の制御文字）．日本語などは，逃がさずそのまま書く．
- このプロジェクトのソースは，あとで書き出し MOD（`net48`）にそのまま取り込む．だから，暗黙の using に頼らない．record・`init`・`required`・範囲（`..`）・`System.Text.Json` を使わない．外部のパッケージを足さない．

- [ ] **Step 1: プロジェクトを作って，ソリューションと Core につなぐ**

`src/YuukaDev.FactoryPlanner.DatasetFormat/YuukaDev.FactoryPlanner.DatasetFormat.csproj`:

```xml
<Project Sdk="Microsoft.NET.Sdk">

  <PropertyGroup>
    <TargetFramework>netstandard2.0</TargetFramework>
    <!-- このプロジェクトのソースは，書き出し MOD（net48）にもそのまま取り込む．暗黙の using に頼らない． -->
    <ImplicitUsings>disable</ImplicitUsings>
  </PropertyGroup>

</Project>
```

`FactoryPlanner.slnx` の `/src/` に `<Project Path="src/YuukaDev.FactoryPlanner.DatasetFormat/YuukaDev.FactoryPlanner.DatasetFormat.csproj" />` を足す．Core の csproj に，このプロジェクトへの `ProjectReference` を足す．`GlobalUsings.cs` に `System.Text.Json` と `YuukaDev.FactoryPlanner.DatasetFormat` を足す．

- [ ] **Step 2: テストを書く**

`Datasets/DatasetJsonWriterTests.cs`:

```csharp
namespace YuukaDev.FactoryPlanner.Core.Tests;

public class DatasetJsonWriterTests
{
    private static DatasetDto Minimal()
    {
        var dto = new DatasetDto { ExportedAtUtc = "2026-01-01T00:00:00Z", GameName = "見本", GameVersion = "0.0.0" };
        dto.Languages.Add("ja-JP");
        return dto;
    }

    private static JsonElement Root(DatasetDto dto) => JsonDocument.Parse(DatasetJsonWriter.Write(dto)).RootElement.Clone();

    private static DatasetDto WithOneRecipe(out RecipeDto recipe)
    {
        var dto = Minimal();
        var building = new BuildingDto { Id = "B", Mod = "m", Icon = null, IsUnlocked = true, Workers = 3 };
        recipe = new RecipeDto { Id = "R", IsUnlocked = true, DurationTicks = 200, DestroyReason = "General", ElectricityKw = 40m, GeneratedKw = 0m };
        building.Recipes.Add(recipe);
        dto.Buildings.Add(building);
        return dto;
    }

    // 版・書き出した時刻・ゲームの名前と版が入る．既定の版は 1
    [Fact]
    public void Write_Minimal_HasHeader()
    {
        var root = Root(Minimal());
        Assert.Equal(1, root.GetProperty("formatVersion").GetInt32());
        Assert.Equal("2026-01-01T00:00:00Z", root.GetProperty("exportedAtUtc").GetString());
        Assert.Equal("見本", root.GetProperty("game").GetProperty("name").GetString());
        Assert.Equal("0.0.0", root.GetProperty("game").GetProperty("version").GetString());
        Assert.Equal("ja-JP", root.GetProperty("languages")[0].GetString());
        Assert.Equal(0, root.GetProperty("mods").GetArrayLength());
        Assert.Equal(0, root.GetProperty("products").GetArrayLength());
        Assert.Equal(0, root.GetProperty("buildings").GetArrayLength());
    }

    // 文字列は JSON の決まりどおりに逃がす（読み戻すと，元の文字列になる）
    [Theory]
    [InlineData("He said \"hi\"")]
    [InlineData("a\\b")]
    [InlineData("line1\nline2\r\n\ttab")]
    [InlineData("\u0001\u001f")]
    [InlineData("日本語と絵文字🙂")]
    public void Write_EscapesStrings(string name)
    {
        var dto = Minimal();
        dto.GameName = name;
        Assert.Equal(name, Root(dto).GetProperty("game").GetProperty("name").GetString());
    }

    // 日本語は \u にせず，そのまま書く
    [Fact]
    public void Write_KeepsNonAsciiAsIs() => Assert.Contains("見本", DatasetJsonWriter.Write(Minimal()));

    // 量: 整数は整数，端数には余分な 0 を付けない．不明は null．isRate は真のときだけ書く．名前が空のレシピには names を書かない
    [Fact]
    public void Write_RecipeItems()
    {
        var dto = WithOneRecipe(out var recipe);
        recipe.Inputs.Add(new RecipeItemDto { Product = "P1", Quantity = 10m });
        recipe.Inputs.Add(new RecipeItemDto { Product = "P2", Quantity = 2.50m });
        recipe.Outputs.Add(new RecipeItemDto { Product = "P3", Quantity = null });
        recipe.Outputs.Add(new RecipeItemDto { Product = "P4", Quantity = 500m, IsRate = true });

        var r = Root(dto).GetProperty("buildings")[0].GetProperty("recipes")[0];
        Assert.Equal("10", r.GetProperty("inputs")[0].GetProperty("quantity").GetRawText());
        Assert.Equal("2.5", r.GetProperty("inputs")[1].GetProperty("quantity").GetRawText());
        Assert.False(r.GetProperty("inputs")[0].TryGetProperty("isRate", out _));
        Assert.Equal(JsonValueKind.Null, r.GetProperty("outputs")[0].GetProperty("quantity").ValueKind);
        Assert.True(r.GetProperty("outputs")[1].GetProperty("isRate").GetBoolean());
        Assert.Equal("40", r.GetProperty("electricityKw").GetRawText());
        Assert.Equal("0", r.GetProperty("generatedKw").GetRawText());
        Assert.Equal(200, r.GetProperty("durationTicks").GetInt32());
        Assert.Equal("General", r.GetProperty("destroyReason").GetString());
        Assert.False(r.TryGetProperty("names", out _));
    }

    // 名前のあるレシピには names を書く
    [Fact]
    public void Write_RecipeWithNames_WritesNames()
    {
        var dto = WithOneRecipe(out var recipe);
        recipe.Names["ja-JP"] = "レシピ";
        Assert.Equal("レシピ", Root(dto).GetProperty("buildings")[0].GetProperty("recipes")[0].GetProperty("names").GetProperty("ja-JP").GetString());
    }

    // アイコン無しは null．建物の項目も入る
    [Fact]
    public void Write_NullIcon_IsJsonNull()
    {
        var building = Root(WithOneRecipe(out _)).GetProperty("buildings")[0];
        Assert.Equal(JsonValueKind.Null, building.GetProperty("icon").ValueKind);
        Assert.True(building.GetProperty("isUnlocked").GetBoolean());
        Assert.Equal(3, building.GetProperty("workers").GetInt32());
        Assert.Equal("m", building.GetProperty("mod").GetString());
    }

    // 数字の書き方は，PC の文化に依存しない
    [Fact]
    public void Write_IgnoresCurrentCulture()
    {
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            var dto = WithOneRecipe(out var recipe);
            recipe.Inputs.Add(new RecipeItemDto { Product = "P", Quantity = 2.5m });
            Assert.Equal("2.5", Root(dto).GetProperty("buildings")[0].GetProperty("recipes")[0].GetProperty("inputs")[0].GetProperty("quantity").GetRawText());
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }

    // 同じ入力なら同じ文字列．名前は，足した順ではなく，言語コードの順に並ぶ
    [Fact]
    public void Write_IsDeterministic()
    {
        DatasetDto Make()
        {
            var dto = Minimal();
            var product = new ProductDto { Id = "P", Kind = "loose", Mod = "m", Icon = "P.png" };
            product.Names["ja-JP"] = "製品";
            product.Names["en-US"] = "Product";
            dto.Products.Add(product);
            dto.Mods.Add(new ModDto { Id = "m", DisplayName = "M", Version = "1.0", Kind = "thirdParty" });
            return dto;
        }

        var json = DatasetJsonWriter.Write(Make());
        Assert.Equal(json, DatasetJsonWriter.Write(Make()));
        Assert.True(json.IndexOf("\"Product\"", StringComparison.Ordinal) < json.IndexOf("\"製品\"", StringComparison.Ordinal));   // en-US の名前が先
        Assert.DoesNotContain("\r", json);
    }
}
```

- [ ] **Step 3: 落ちるのを見る** — Run: `dotnet test --solution FactoryPlanner.slnx` / Expected: コンパイルエラー（`DatasetDto` が無い）．
- [ ] **Step 4: `DatasetFields`，`DatasetDto`，`DatasetJsonWriter` を実装する**（上の「書き手の決まり」のとおり）．
- [ ] **Step 5: 通るのを見る** — Run: ビルドとテスト / Expected: 警告 0，失敗 0．
- [ ] **Step 6: コミット**

```powershell
git add FactoryPlanner.slnx src/YuukaDev.FactoryPlanner.DatasetFormat src/YuukaDev.FactoryPlanner.Core/YuukaDev.FactoryPlanner.Core.csproj tests/YuukaDev.FactoryPlanner.Core.Tests
git commit -m "feat(dataset): データセットの形式の定義と書き手を追加"
```

---

### Task 3（重）: データセットを読む，一覧を出す，見本のデータ

**Files:**
- Create: `src/YuukaDev.FactoryPlanner.Core/Datasets/Dataset.cs`，`LocalizedNames.cs`，`DatasetReader.cs`，`DatasetException.cs`，`DatasetCatalog.cs`
- Create: `tests/data/sample/dataset.json`，`tests/data/sample/icons/*.png`（19 個）
- Modify: `tests/YuukaDev.FactoryPlanner.Core.Tests/YuukaDev.FactoryPlanner.Core.Tests.csproj`（見本のデータを，出力の `sample\` へ写す）
- Test: `tests/YuukaDev.FactoryPlanner.Core.Tests/Datasets/DatasetReaderTests.cs`，`LocalizedNamesTests.cs`，`DatasetCatalogTests.cs`，`SampleDatasetTests.cs`

**Interfaces:**
- Consumes: `DatasetFields`，`DatasetDto`，`DatasetJsonWriter.Write`（Task 2），`Rational`（Task 1），`TempFolder`（Task 1）．
- Produces（名前空間 `YuukaDev.FactoryPlanner.Core.Datasets`）:

```csharp
public enum ModKind { Unknown, Core, Dlc, ThirdParty }
public enum ProductKind { Unknown, Countable, Loose, Fluid, Molten, Virtual }

public sealed class LocalizedNames
{
    public static LocalizedNames Empty { get; }
    public LocalizedNames(IEnumerable<KeyValuePair<string, string>> byLanguage);
    public IReadOnlyDictionary<string, string> ByLanguage { get; }
    // 選んだ言語の名前．無ければ，ほかの言語のうち言語コードの順（Ordinal）で最初のもの．それも無ければ fallbackId．空文字の名前は「無い」として扱う
    public string Resolve(string language, string fallbackId);
}

public sealed record ModInfo(string Id, string? DisplayName, string? Version, ModKind Kind);
public sealed record Product(string Id, LocalizedNames Names, ProductKind Kind, string? ModId, string? Icon);
public sealed record RecipeItem(string ProductId, Rational? Quantity, bool IsRate);       // Quantity が null = 量が決まっていない
public sealed record Recipe(string Id, LocalizedNames Names, bool? IsUnlocked, int DurationTicks, string? DestroyReason,
    Rational? ElectricityKw, Rational? GeneratedKw, ImmutableArray<RecipeItem> Inputs, ImmutableArray<RecipeItem> Outputs)
{
    public bool IsDisposal { get; }                                                       // DestroyReason が "DumpedOnTerrain"
}
public sealed record Building(string Id, LocalizedNames Names, string? ModId, string? Icon, bool? IsUnlocked, int? Workers, ImmutableArray<Recipe> Recipes)
{
    public Recipe? FindRecipe(string id);
}

public sealed class Dataset
{
    public Dataset(string? folderPath, int formatVersion, DateTimeOffset? exportedAtUtc, string gameName, string? gameVersion,
        ImmutableArray<string> languages, ImmutableArray<ModInfo> mods, ImmutableArray<Product> products,
        ImmutableArray<Building> buildings, ImmutableArray<string> warnings);
    public string? FolderPath { get; }                        // 文字列から読んだときは null
    public int FormatVersion { get; }
    public DateTimeOffset? ExportedAtUtc { get; }
    public string GameName { get; }
    public string? GameVersion { get; }
    public ImmutableArray<string> Languages { get; }
    public ImmutableArray<ModInfo> Mods { get; }
    public ImmutableArray<Product> Products { get; }
    public ImmutableArray<Building> Buildings { get; }
    public ImmutableArray<string> Warnings { get; }           // 読み飛ばしたものの説明（日本語の文．ログ用）
    public int ThirdPartyModCount { get; }
    public Product? FindProduct(string id);
    public Building? FindBuilding(string id);
    public string? ResolveIconPath(string? icon);             // <FolderPath>\icons\<icon>．ファイルがあるときだけ返す
}

public enum DatasetError { NotFound, Broken, TooOld, TooNew }
public sealed class DatasetException : Exception { public DatasetError Error { get; } }

public static class DatasetReader
{
    public const int SupportedFormatVersion = DatasetFields.CurrentFormatVersion;
    public static Dataset Parse(string json, string? folderPath = null);   // 読めないときは DatasetException
    public static Dataset Read(string folderPath);                         // <folderPath>\dataset.json を読む
}

public enum DatasetEntryStatus { Ok, TooOld, TooNew, Broken }
public sealed record DatasetEntry(string FolderPath, string FolderName, string GameName, int ThirdPartyModCount, DateTimeOffset? ExportedAtUtc, DatasetEntryStatus Status);
public static class DatasetCatalog
{
    public static string DefaultRoot { get; }                              // %LOCALAPPDATA%\FactoryPlanner\datasets
    public static ImmutableArray<DatasetEntry> List(string root);
}
```

読み手の決まり（設計書「形式の版」: 知らない項目は無視し，無い項目は「不明」として扱う）:

| 入力 | 扱い |
|---|---|
| JSON として読めない，根がオブジェクトでない，`formatVersion` が無い・整数でない | `DatasetError.Broken` |
| 文字列の中に，片方だけのサロゲート（`\uD800` など）がある（実装中に足した決まり．そのままだと，別の例外が漏れる） | `DatasetError.Broken` |
| `formatVersion` が 1 より小さい／大きい | `TooOld`／`TooNew` |
| フォルダか `dataset.json` が無い（`Read`） | `NotFound` |
| 知らない項目（どの階層でも） | 無視する |
| 型が違う値（数のはずが文字列，など），`int`・`decimal` で表せない数 | 「無い」と同じ扱い（下の各行に従う） |
| `game.name` が無い | フォルダの名前．フォルダも無ければ `""` |
| `exportedAtUtc` が無い・読めない | null |
| `mods` / `products` / `buildings` / `recipes` / `inputs` / `outputs` / `languages` が無い | 空 |
| MOD・製品・建物・レシピに `id` が無い，入出力に `product` が無い（空文字も「無い」） | その 1 件を読み飛ばし，警告を 1 つ |
| 同じ `id` が 2 回（製品どうし，建物どうし，1 つの建物の中のレシピどうし） | 最初の 1 件を残し，あとを読み飛ばし，警告を 1 つ |
| `kind` が知らない文字列・無い | `Unknown` |
| 建物の `isUnlocked` / `workers` / `mod` / `icon`，レシピの `isUnlocked` / `destroyReason` / `electricityKw` / `generatedKw` が無い | null |
| レシピの `durationTicks` が無い・0 以下 | そのレシピを読み飛ばし，警告を 1 つ（警告にレシピの ID を入れる） |
| 入出力の `quantity` が無い・null | null（量が決まっていない） |
| 入出力の `quantity` が負 | そのレシピを読み飛ばし，警告を 1 つ |
| `isRate` が無い | false |
| `names` の中の，文字列でない値 | 無視する |

`ResolveIconPath`: `icon` が null・空，`FolderPath` が null，名前に `/`・`\`・`:` が入っている，名前が `.` か `..`，ファイルが無い，のどれかなら null．

`DatasetCatalog.List`: `root` が無ければ空．`root` の直下のフォルダのうち `dataset.json` があるものを，フォルダ名の順（大文字・小文字を区別しない Ordinal）で返す．読めたものは `Ok` で，名前・サードパーティの MOD の数・書き出した時刻を入れる．読めなかったものは，`GameName` にフォルダ名，数は 0，時刻は null を入れ，`Status` に理由を入れる（`NotFound` にはならない）．

- [ ] **Step 1: 見本のデータを置く**

`tests/data/sample/dataset.json`（架空．このとおりに置く）:

```json
{
  "formatVersion": 1,
  "exportedAtUtc": "2026-01-01T00:00:00Z",
  "game": { "name": "見本の工場", "version": "0.0.0" },
  "languages": ["ja-JP", "en-US"],
  "mods": [
    { "id": "sample-base", "displayName": "Sample Base", "version": "1.0.0", "kind": "core" },
    { "id": "sample-extra", "displayName": "Sample Extra", "version": "0.3.0", "kind": "thirdParty" }
  ],
  "products": [
    { "id": "Sample_Ore", "names": { "ja-JP": "見本の鉱石", "en-US": "Sample ore" }, "kind": "loose", "mod": "sample-base", "icon": "Sample_Ore.png" },
    { "id": "Sample_Fuel", "names": { "ja-JP": "見本の燃料", "en-US": "Sample fuel" }, "kind": "loose", "mod": "sample-base", "icon": "Sample_Fuel.png" },
    { "id": "Sample_Melt", "names": { "ja-JP": "見本の溶湯", "en-US": "Sample melt" }, "kind": "molten", "mod": "sample-base", "icon": "Sample_Melt.png" },
    { "id": "Sample_Dross", "names": { "ja-JP": "見本のかす", "en-US": "Sample dross" }, "kind": "loose", "mod": "sample-base", "icon": "Sample_Dross.png" },
    { "id": "Sample_Fume", "names": { "ja-JP": "見本の煙", "en-US": "Sample fume" }, "kind": "fluid", "mod": "sample-base", "icon": "Sample_Fume.png" },
    { "id": "Sample_Plate", "names": { "ja-JP": "見本の板", "en-US": "Sample plate" }, "kind": "countable", "mod": "sample-base", "icon": "Sample_Plate.png" },
    { "id": "Sample_Part", "names": { "ja-JP": "見本の部品", "en-US": "Sample part" }, "kind": "countable", "mod": "sample-base", "icon": "Sample_Part.png" },
    { "id": "Sample_Haze", "names": { "ja-JP": "見本のもや", "en-US": "Sample haze" }, "kind": "virtual", "mod": "sample-base", "icon": "Sample_Haze.png" },
    { "id": "Sample_Water", "names": { "ja-JP": "見本の水", "en-US": "Sample water" }, "kind": "fluid", "mod": "sample-base", "icon": "Sample_Water.png" },
    { "id": "Sample_Steam", "names": { "ja-JP": "見本の蒸気", "en-US": "Sample steam" }, "kind": "fluid", "mod": "sample-base", "icon": "Sample_Steam.png" },
    { "id": "Sample_Torque", "names": { "ja-JP": "見本の回転力", "en-US": "Sample torque" }, "kind": "virtual", "mod": "sample-base", "icon": "Sample_Torque.png" },
    { "id": "Sample_Gel", "names": { "ja-JP": "見本のゲル", "en-US": "Sample gel" }, "kind": "fluid", "mod": "sample-extra", "icon": "Sample_Gel.png" },
    { "id": "Sample_Lump", "names": { "ja-JP": "見本のかたまり" }, "kind": "countable", "mod": "sample-extra", "icon": null }
  ],
  "buildings": [
    { "id": "SampleSmelter", "names": { "ja-JP": "見本の炉", "en-US": "Sample smelter" }, "mod": "sample-base", "icon": "SampleSmelter.png", "isUnlocked": true, "workers": 6,
      "recipes": [
        { "id": "SampleSmeltOre", "isUnlocked": true, "durationTicks": 300, "destroyReason": "General", "electricityKw": 0, "generatedKw": 0,
          "inputs": [ { "product": "Sample_Ore", "quantity": 12 }, { "product": "Sample_Fuel", "quantity": 3 } ],
          "outputs": [ { "product": "Sample_Melt", "quantity": 9 }, { "product": "Sample_Dross", "quantity": 3 }, { "product": "Sample_Fume", "quantity": 6 } ] },
        { "id": "SampleSmeltOreRich", "isUnlocked": false, "durationTicks": 200, "destroyReason": "General", "electricityKw": 0, "generatedKw": 0,
          "inputs": [ { "product": "Sample_Ore", "quantity": 9 }, { "product": "Sample_Fuel", "quantity": 4 } ],
          "outputs": [ { "product": "Sample_Melt", "quantity": 10 }, { "product": "Sample_Fume", "quantity": 5 } ] }
      ] },
    { "id": "SampleCaster", "names": { "ja-JP": "見本の鋳型", "en-US": "Sample caster" }, "mod": "sample-base", "icon": "SampleCaster.png", "isUnlocked": true, "workers": 2,
      "recipes": [
        { "id": "SampleCastPlate", "isUnlocked": true, "durationTicks": 400, "destroyReason": "General", "electricityKw": 40, "generatedKw": 0,
          "inputs": [ { "product": "Sample_Melt", "quantity": 8 } ],
          "outputs": [ { "product": "Sample_Plate", "quantity": 8 } ] }
      ] },
    { "id": "SampleBench", "names": { "ja-JP": "見本の作業台", "en-US": "Sample bench" }, "mod": "sample-base", "icon": "SampleBench.png", "isUnlocked": true, "workers": 4,
      "recipes": [
        { "id": "SamplePartFromPlate", "isUnlocked": true, "durationTicks": 700, "destroyReason": "General", "electricityKw": 60, "generatedKw": 0,
          "inputs": [ { "product": "Sample_Plate", "quantity": 5 } ],
          "outputs": [ { "product": "Sample_Part", "quantity": 3 } ] }
      ] },
    { "id": "SampleVent", "names": { "ja-JP": "見本の排気口", "en-US": "Sample vent" }, "mod": "sample-base", "icon": "SampleVent.png", "isUnlocked": true, "workers": 0,
      "recipes": [
        { "id": "SampleVentFume", "isUnlocked": true, "durationTicks": 200, "destroyReason": "DumpedOnTerrain", "electricityKw": 0, "generatedKw": 0,
          "inputs": [ { "product": "Sample_Fume", "quantity": 15 } ],
          "outputs": [ { "product": "Sample_Haze", "quantity": 5 } ] }
      ] },
    { "id": "SampleBoiler", "names": { "ja-JP": "見本のボイラー", "en-US": "Sample boiler" }, "mod": "sample-base", "icon": "SampleBoiler.png", "isUnlocked": true, "workers": 3,
      "recipes": [
        { "id": "SampleBoil", "isUnlocked": true, "durationTicks": 100, "destroyReason": "General", "electricityKw": 0, "generatedKw": 0,
          "inputs": [ { "product": "Sample_Water", "quantity": 4 }, { "product": "Sample_Fuel", "quantity": 1 } ],
          "outputs": [ { "product": "Sample_Steam", "quantity": 4 } ] }
      ] },
    { "id": "SampleTurbine", "names": { "ja-JP": "見本のタービン", "en-US": "Sample turbine" }, "mod": "sample-base", "icon": "SampleTurbine.png", "isUnlocked": true, "workers": 1,
      "recipes": [
        { "id": "SampleSpin", "isUnlocked": true, "durationTicks": 100, "destroyReason": "General", "electricityKw": 0, "generatedKw": 0,
          "inputs": [ { "product": "Sample_Steam", "quantity": 4 } ],
          "outputs": [ { "product": "Sample_Torque", "quantity": 500, "isRate": true } ] }
      ] },
    { "id": "SampleDynamo", "names": { "ja-JP": "見本の発電機", "en-US": "Sample dynamo" }, "mod": "sample-base", "icon": "SampleDynamo.png", "isUnlocked": true, "workers": 1,
      "recipes": [
        { "id": "SampleGenerate", "isUnlocked": true, "durationTicks": 100, "destroyReason": "General", "electricityKw": 0, "generatedKw": 450,
          "inputs": [ { "product": "Sample_Torque", "quantity": 500, "isRate": true } ],
          "outputs": [] }
      ] },
    { "id": "SampleMixer", "names": { "ja-JP": "見本のかくはん機", "en-US": "Sample mixer" }, "mod": "sample-extra", "icon": null, "isUnlocked": true, "workers": 2,
      "recipes": [
        { "id": "SampleMixGel", "isUnlocked": true, "durationTicks": 240, "destroyReason": "General", "electricityKw": 25, "generatedKw": 0,
          "inputs": [ { "product": "Sample_Water", "quantity": 10 }, { "product": "Sample_Ore", "quantity": 2 } ],
          "outputs": [ { "product": "Sample_Gel", "quantity": 6 }, { "product": "Sample_Lump", "quantity": null } ] }
      ] },
    { "id": "SampleLab", "names": { "ja-JP": "見本の研究棟", "en-US": "Sample lab" }, "mod": "sample-extra", "icon": "SampleLab.png", "isUnlocked": false, "workers": 5,
      "recipes": [
        { "id": "SampleRefinePart", "isUnlocked": false, "durationTicks": 600, "destroyReason": "General", "electricityKw": 120, "generatedKw": 0,
          "inputs": [ { "product": "Sample_Part", "quantity": 2 }, { "product": "Sample_Gel", "quantity": 1 } ],
          "outputs": [ { "product": "Sample_Plate", "quantity": 1 } ] }
      ] }
  ]
}
```

`tests/data/sample/icons/`: 32×32 の単色の PNG を 19 個（色は名前ごとに変える）．名前は，上の `icon` に出てくるファイル名のうち **`SampleLab.png` を除く** 19 個（製品 12 個と建物 7 個）．`SampleLab.png` は，わざと置かない（ファイルが無いときの確かめに使う）．作り方は自由（例: PowerShell の `System.Drawing`）．作るのに使ったスクリプトはリポジトリに入れない．

テストの csproj に足す:

```xml
  <ItemGroup>
    <!-- 見本のデータを，テストの出力の sample\ へ写す． -->
    <None Include="..\data\sample\**\*" Link="sample\%(RecursiveDir)%(Filename)%(Extension)" CopyToOutputDirectory="PreserveNewest" />
  </ItemGroup>
```

`GlobalUsings.cs` に `System.Collections.Immutable` と `YuukaDev.FactoryPlanner.Core.Datasets` を足す．

- [ ] **Step 2: テストを書く**

`Datasets/DatasetReaderTests.cs`（それぞれ `[Fact]` か `[Theory]`．JSON は生文字列リテラルで書く）:

| テスト | 入力 | 期待 |
|---|---|---|
| `Parse_Minimal_ReadsHeader` | `{ "formatVersion": 1, "game": { "name": "G", "version": "1.2" } }` | `GameName` = `"G"`，`GameVersion` = `"1.2"`，`FormatVersion` = 1，`ExportedAtUtc` = null，`Mods`・`Products`・`Buildings`・`Languages`・`Warnings` が空，`FolderPath` = null |
| `Parse_Broken_Throws`（Theory） | `""`，`"{"`，`"[]"`，`{ "game": {} }`，`{ "formatVersion": "1" }`，`{ "formatVersion": 1.5 }` | `DatasetException` で `Error` = `Broken` |
| `Parse_OtherVersions_Throw`（Theory） | `formatVersion` が 0 / -1 / 2 | `TooOld` / `TooOld` / `TooNew` |
| `Parse_FullBuilding_ReadsEveryField` | 下の「全部入りの建物」 | 下の値 |
| `Parse_IgnoresUnknownProperties` | 「全部入りの建物」の根・建物・レシピ・入出力のそれぞれに，知らない項目（`"future": { "a": [1, 2] }`）を足したもの | 足す前と同じ値．`Warnings` は空 |
| `Parse_MissingOptionalFields_AreUnknown` | 建物 `{ "id": "B", "recipes": [ { "id": "R", "durationTicks": 100 } ] }` | 建物の `IsUnlocked`・`Workers`・`ModId`・`Icon` が null，`Names.ByLanguage` が空．レシピの `IsUnlocked`・`DestroyReason`・`ElectricityKw`・`GeneratedKw` が null，`IsDisposal` が false，`Inputs`・`Outputs` が空．`Warnings` は空 |
| `Parse_NullOrMissingQuantity_IsUnknown` | 出力 `{ "product": "P", "quantity": null }` と `{ "product": "Q" }` | どちらも `Quantity` = null |
| `Parse_WrongTypes_AreTreatedAsMissing` | 建物 `{ "id": "B", "isUnlocked": "yes", "workers": 1.5, "recipes": [ { "id": "R", "durationTicks": 100, "electricityKw": "40", "outputs": [ { "product": "P", "quantity": "10" }, { "product": "Q", "quantity": 1e400 } ] } ] }` と，製品 `{ "id": 5 }` | 例外にならない．建物の `IsUnlocked`・`Workers` が null，レシピの `ElectricityKw` が null，出力 2 つの `Quantity` が null．製品は 0 件で，`Warnings` は 1 つ |
| `Parse_RecipeWithNonPositiveDuration_IsSkippedWithWarning` | 1 つの建物に，`durationTicks` が 0 の `R0`，-5 の `Rneg`，無い `Rnone`，100 の `Rok` | 残るレシピは `Rok` だけ．`Warnings` は 3 つで，それぞれ `R0` / `Rneg` / `Rnone` を含む |
| `Parse_NegativeQuantity_SkipsRecipeWithWarning` | 入力に `"quantity": -1` を持つ `Rbad` と，正常な `Rok` | 残るのは `Rok` だけ．`Warnings` は 1 つで `Rbad` を含む |
| `Parse_EntriesWithoutId_AreSkippedWithWarning` | `id` の無い MOD・製品・建物・レシピを 1 つずつと，`product` の無い入力を 1 つ（ほかは正常なもの） | 正常なものだけが残る（`product` の無い入力を持っていたレシピは残り，その入力だけが無い）．`Warnings` は 5 つ |
| `Parse_DuplicateIds_KeepFirst` | 製品 `P` が 2 回（名前が `"first"` と `"second"`），建物 `B` が 2 回，1 つの建物の中にレシピ `R` が 2 回 | それぞれ最初の 1 件だけ（製品 `P` の名前は `"first"`）．`Warnings` は 3 つ |
| `Parse_Kinds`（Theory） | MOD の `kind`: `core` / `dlc` / `thirdParty` / `weird` / 無し．製品の `kind`: `countable` / `loose` / `fluid` / `molten` / `virtual` / `weird` | `Core` / `Dlc` / `ThirdParty` / `Unknown` / `Unknown`．`Countable` / `Loose` / `Fluid` / `Molten` / `Virtual` / `Unknown` |
| `Parse_ThirdPartyModCount_CountsOnlyThirdParty` | MOD が core 1・dlc 1・thirdParty 2 | `ThirdPartyModCount` = 2 |
| `Parse_ExportedAt`（Theory） | `"2026-12-27T13:27:00Z"` / `"yesterday"` | `new DateTimeOffset(2026, 12, 27, 13, 27, 0, TimeSpan.Zero)` / null |
| `Parse_GameNameMissing_UsesFolderName` | `{ "formatVersion": 1 }` を，`folderPath: @"C:\x\datasets\MySave"` で／`folderPath` なしで | `"MySave"`／`""` |
| `Read_MissingFolderOrFile_ThrowsNotFound` | 無いフォルダ／`dataset.json` の無いフォルダ（`TempFolder`） | `Error` = `NotFound` |
| `Read_AcceptsUtf8WithAndWithoutBom` | 同じ最小の JSON を，BOM あり・なしで書いた 2 つのフォルダ | どちらも読める．`FolderPath` は渡したフォルダの絶対パス |
| `ResolveIconPath_ReturnsExistingFilesOnly` | `TempFolder` に `icons\a.png` を置いたデータセット | `"a.png"` → そのファイルの絶対パス．`"b.png"` / null / `""` → null．`Parse` で読んだ（`FolderPath` が null の）データセットでは `"a.png"` も null |
| `ResolveIconPath_RejectsNamesThatAreNotPlainFileNames`（Theory） | データセットのフォルダの直下に `secret.png`，`icons\sub\a.png` を実際に置いて，`"..\\secret.png"`，`"../secret.png"`，`"sub/a.png"`，`"sub\\a.png"`，`"C:\\Windows\\win.ini"`，`".."`，`"."` | どれも null |
| `WriterOutput_IsReadBack` | `DatasetDto` を組んで（MOD 2，製品 2，建物 1，レシピ 2．うち 1 つは名前付き・量が不明の出力・`isRate` の入力・`DumpedOnTerrain`．もう 1 つは小数の量 `2.5`）`DatasetJsonWriter.Write` → `DatasetReader.Parse` | 入れた値が，全部の項目で同じ（`Rational.FromDecimal` で比べる）．`Warnings` は空 |

「全部入りの建物」:

```json
{ "formatVersion": 1, "exportedAtUtc": "2026-12-27T13:27:00Z", "game": { "name": "G", "version": "0.8.9" }, "languages": ["ja-JP", "en-US"],
  "mods": [ { "id": "m1", "displayName": "Mod One", "version": "1.2.0", "kind": "thirdParty" } ],
  "products": [ { "id": "P1", "names": { "ja-JP": "製品一", "en-US": "Product one" }, "kind": "countable", "mod": "m1", "icon": "P1.png" } ],
  "buildings": [ { "id": "B1", "names": { "ja-JP": "建物一", "en-US": "Building one" }, "mod": "m1", "icon": "B1.png", "isUnlocked": true, "workers": 8,
    "recipes": [ { "id": "R1", "names": { "ja-JP": "レシピ一" }, "isUnlocked": false, "durationTicks": 200, "destroyReason": "DumpedOnTerrain", "electricityKw": 40, "generatedKw": 2.5,
      "inputs": [ { "product": "P1", "quantity": 10 }, { "product": "P2", "quantity": 500, "isRate": true } ],
      "outputs": [ { "product": "P3", "quantity": 0.5 } ] } ] } ] }
```

期待: MOD `m1`（`"Mod One"`，`"1.2.0"`，`ThirdParty`）．製品 `P1`（`Countable`，`ModId` = `"m1"`，`Icon` = `"P1.png"`，`Names.Resolve("ja-JP", "P1")` = `"製品一"`）．建物 `B1`（`IsUnlocked` = true，`Workers` = 8，`Icon` = `"B1.png"`）．レシピ `R1`（`IsUnlocked` = false，`DurationTicks` = 200，`IsDisposal` = true，`ElectricityKw` = 40，`GeneratedKw` = 5/2，`Names.Resolve("en-US", "R1")` = `"レシピ一"`）．入力 0 は `P1`・量 10・`IsRate` = false．入力 1 は `P2`・量 500・`IsRate` = true．出力 0 は `P3`・量 1/2．`FindProduct("P1")`・`FindBuilding("B1")`・`FindRecipe("R1")` が引ける．無い ID は null．

`Datasets/LocalizedNamesTests.cs`:

| テスト | 入力 | 期待 |
|---|---|---|
| `Resolve_PrefersRequestedLanguage` | ja-JP = `"鉄"`，en-US = `"Iron"` | `Resolve("ja-JP", "X")` = `"鉄"`，`Resolve("en-US", "X")` = `"Iron"` |
| `Resolve_FallsBackToOtherLanguage` | en-US = `"Iron"` だけ | `Resolve("ja-JP", "X")` = `"Iron"` |
| `Resolve_FallsBackToId` | 空（`LocalizedNames.Empty`） | `Resolve("ja-JP", "X")` = `"X"` |
| `Resolve_TreatsEmptyNameAsMissing` | ja-JP = `""`，en-US = `"Iron"` | `Resolve("ja-JP", "X")` = `"Iron"` |
| `Resolve_OtherLanguage_IsFirstInOrdinalOrder` | fr-FR = `"Fer"`，de-DE = `"Eisen"` | `Resolve("ja-JP", "X")` = `"Eisen"` |

`Datasets/DatasetCatalogTests.cs`:

| テスト | 入力 | 期待 |
|---|---|---|
| `List_MissingRoot_IsEmpty` | 無いフォルダ | 空 |
| `List_ReturnsEntriesInFolderNameOrder` | `TempFolder` の下に，フォルダ `B`（正常．`game.name` = `"Save B"`，thirdParty 2，`exportedAtUtc` あり），`a`（正常．`game.name` = `"Save a"`），`broken`（`{`），`empty`（`dataset.json` なし），`new`（`formatVersion` 2），`old`（`formatVersion` 0） | 5 件で，`FolderName` の順は `a`，`B`，`broken`，`new`，`old`．`Status` は `Ok`，`Ok`，`Broken`，`TooNew`，`TooOld`．`B` は `GameName` = `"Save B"`・`ThirdPartyModCount` = 2・時刻あり．`broken` は `GameName` = `"broken"`・数 0・時刻 null |
| `DefaultRoot_IsUnderLocalAppData` | — | `Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FactoryPlanner", "datasets")` と同じ |

`Datasets/SampleDatasetTests.cs`（見本は `Path.Combine(AppContext.BaseDirectory, "sample")` から読む）:

| テスト | 期待 |
|---|---|
| `Sample_ReadsWithoutWarnings` | `GameName` = `"見本の工場"`，`ThirdPartyModCount` = 1，`Buildings.Length` = 9，`Products.Length` = 13，`Languages` = `ja-JP`・`en-US`，`Warnings` が空 |
| `Sample_CoversTheSpecialCases` | 捨てるレシピがある（`SampleVentFume`．`IsDisposal`）．発電するレシピがある（`SampleGenerate`．`GeneratedKw` = 450）．量が決まっていない出口がある（`SampleMixGel` の `Sample_Lump`）．解放されていないレシピがある（`SampleSmeltOreRich`）．`isRate` の入出力がある（`SampleSpin` の出力）．英語の名前の無い製品がある（`Sample_Lump`．`Resolve("en-US", "Sample_Lump")` = `"見本のかたまり"`）．アイコンが null の建物がある（`SampleMixer`） |
| `Sample_IconsResolve` | `ResolveIconPath("Sample_Ore.png")` が，あるファイルを指す．`ResolveIconPath("SampleLab.png")` は null（ファイルを置いていない）．`icon` が null でない製品 12 個の全部で，`ResolveIconPath` が null でない |
| `Sample_AllRecipeProductsAreListed` | 全レシピの入出力の `ProductId` の全部で，`FindProduct` が null でない |

- [ ] **Step 3: 落ちるのを見る** — Expected: コンパイルエラー（`DatasetReader` が無い）．
- [ ] **Step 4: 実装する**（上の決まりのとおり．JSON は `JsonDocument` で読み，項目の名前は `DatasetFields` の定数を使う）．
- [ ] **Step 5: 通るのを見る** — Expected: 警告 0，失敗 0．
- [ ] **Step 6: コミット**

```powershell
git add src/YuukaDev.FactoryPlanner.Core/Datasets tests/data/sample tests/YuukaDev.FactoryPlanner.Core.Tests
git commit -m "feat(core): データセットの読み込みと一覧，見本のデータを追加"
```

---

### Task 4（重）: 計画のモデルと編集

**Files:**
- Create: `src/YuukaDev.FactoryPlanner.Core/Plans/Plan.cs`，`Plans/PlanEdits.cs`
- Test: `tests/YuukaDev.FactoryPlanner.Core.Tests/Plans/PlanEditsTests.cs`

**Interfaces:**
- Consumes: なし（データセットには依存しない）．
- Produces（名前空間 `YuukaDev.FactoryPlanner.Core.Plans`）:

```csharp
public sealed record PortRef(string NodeId, string ProductId);
public sealed record PlanLink(PortRef From, PortRef To);                      // From = 出口，To = 入口
public sealed record ManualItem(string ProductId, decimal PerMonth);
public abstract record PlanNode(string Id, double X, double Y);
public sealed record MachineNode(string Id, string BuildingId, string RecipeId, int Count, double X, double Y) : PlanNode(Id, X, Y);
public sealed record ManualNode(string Id, string Title, ImmutableList<ManualItem> Inputs, ImmutableList<ManualItem> Outputs, double X, double Y) : PlanNode(Id, X, Y);
public sealed record UnknownNode(string Id, string Kind, string RawJson, double X, double Y) : PlanNode(Id, X, Y);   // 知らない kind の箱．RawJson は元の JSON のオブジェクト
public sealed record Plan(ImmutableList<PlanNode> Nodes, ImmutableList<PlanLink> Links)
{
    public static Plan Empty { get; }
    public PlanNode? FindNode(string id);
}

public static class PlanEdits
{
    public static string NewNodeId(Plan plan);
    public static (Plan Plan, string NodeId) AddMachineNode(Plan plan, string buildingId, string recipeId, int count, double x, double y);
    public static (Plan Plan, string NodeId) AddManualNode(Plan plan, string title, IEnumerable<ManualItem> inputs, IEnumerable<ManualItem> outputs, double x, double y);
    public static Plan RemoveNodes(Plan plan, IEnumerable<string> nodeIds);
    public static Plan MoveNodes(Plan plan, IReadOnlyDictionary<string, (double X, double Y)> positions);
    public static Plan SetCount(Plan plan, string nodeId, int count);
    public static Plan UpdateManualNode(Plan plan, string nodeId, string title, IEnumerable<ManualItem> inputs, IEnumerable<ManualItem> outputs);
    public static bool CanAddLink(Plan plan, PortRef from, PortRef to);
    public static Plan AddLink(Plan plan, PortRef from, PortRef to);
    public static Plan RemoveLinks(Plan plan, IEnumerable<PlanLink> links);
    public static (Plan Plan, string NodeId) AddProducerFor(Plan plan, PortRef inlet, string buildingId, string recipeId, int count, double x, double y);
    public static (Plan Plan, string NodeId) AddConsumerFor(Plan plan, PortRef outlet, string buildingId, string recipeId, int count, double x, double y);
    public static (Plan Plan, string NodeId) AddManualSourceFor(Plan plan, PortRef inlet, string title, decimal perMonth, double x, double y);
}
```

決まり:
- どの関数も，渡された計画を変えず，新しい計画を返す．何も変わらないときは，渡された計画そのもの（同じインスタンス）を返す．
- `NewNodeId`: いまある箱の ID と，線の両端が指す箱の ID（先の箱が無い線のぶんも）のうち，「`n` + 数字だけ」の形のものの，数字の最大 + 1 を使って `n<数>` を返す．1 つも無ければ `n1`．（線のぶんも数えるのは，ファイルから読んだ「先の箱が無い線」が，新しい箱に勝手につながらないようにするため．実装中に見つけて足した決まり．）
- `count` が 1 未満なら `ArgumentOutOfRangeException`．`PerMonth` が負なら `ArgumentOutOfRangeException`．
- `RemoveNodes`: 箱と，その箱につながる線（出る線も入る線も）を消す．無い ID は無視する．
- `MoveNodes`: 位置だけを変える．無い ID は無視する．
- `SetCount`: 箱が無い，機械の箱でないときは `ArgumentException`．
- `UpdateManualNode`: 題と行を入れ替える．行が無くなった口（その箱の，向きと製品の組）につながる線も消す．箱が無い，手入力の箱でないときは `ArgumentException`．
- `CanAddLink`: 次の全部が真のときだけ真．両方の箱がある．2 つの箱が別．`from.ProductId` と `to.ProductId` が同じ（Ordinal）．同じ線がまだ無い．（口がレシピにあるかは，データセットが要るので Task 6 の `PortLookup.CheckLink` が見る．）
- `AddLink`: `CanAddLink` が偽なら `ArgumentException`．
- `RemoveLinks`: 無い線は無視する．
- `AddProducerFor`: 機械の箱を足し，「足した箱の出口（`inlet.ProductId`）→ `inlet`」の線を足す．`inlet.NodeId` の箱が無ければ `ArgumentException`．
- `AddConsumerFor`: 機械の箱を足し，「`outlet` → 足した箱の入口（`outlet.ProductId`）」の線を足す．
- `AddManualSourceFor`: 出口の行を 1 つ（`inlet.ProductId`，`perMonth`）持つ手入力の箱を足し，その出口 → `inlet` の線を足す．

- [ ] **Step 1: テストを書く**

`Plans/PlanEditsTests.cs`:

```csharp
namespace YuukaDev.FactoryPlanner.Core.Tests;

public class PlanEditsTests
{
    private static PortRef Port(string node, string product) => new(node, product);

    // 箱 n1（機械）→ n2（機械）→ n3（機械）を，製品 P と Q でつないだ計画
    private static Plan Chain()
    {
        var plan = Plan.Empty;
        (plan, _) = PlanEdits.AddMachineNode(plan, "B1", "R1", 1, 0, 0);
        (plan, _) = PlanEdits.AddMachineNode(plan, "B2", "R2", 2, 100, 0);
        (plan, _) = PlanEdits.AddMachineNode(plan, "B3", "R3", 3, 200, 0);
        plan = PlanEdits.AddLink(plan, Port("n1", "P"), Port("n2", "P"));
        plan = PlanEdits.AddLink(plan, Port("n2", "Q"), Port("n3", "Q"));
        return plan;
    }

    // 新しい ID は「n + いまの最大の数字 + 1」
    [Fact]
    public void NewNodeId_IsOneAboveTheLargestNumber()
    {
        Assert.Equal("n1", PlanEdits.NewNodeId(Plan.Empty));
        var plan = new Plan(ImmutableList.Create<PlanNode>(
            new MachineNode("n1", "B", "R", 1, 0, 0), new MachineNode("n7", "B", "R", 1, 0, 0),
            new MachineNode("x3", "B", "R", 1, 0, 0), new MachineNode("n12a", "B", "R", 1, 0, 0)), ImmutableList<PlanLink>.Empty);
        Assert.Equal("n8", PlanEdits.NewNodeId(plan));
    }

    // 機械の箱を足す．元の計画は変わらない
    [Fact]
    public void AddMachineNode_AddsNodeAndLeavesOriginalUntouched()
    {
        var (plan, id) = PlanEdits.AddMachineNode(Plan.Empty, "B1", "R1", 2, 10, 20);
        Assert.Equal("n1", id);
        Assert.Equal(new MachineNode("n1", "B1", "R1", 2, 10, 20), Assert.Single(plan.Nodes));
        Assert.Empty(Plan.Empty.Nodes);
    }

    // 台数は 1 以上
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void AddMachineNode_CountBelowOne_Throws(int count) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => PlanEdits.AddMachineNode(Plan.Empty, "B", "R", count, 0, 0));

    // 手入力の箱を足す．負の量は入れられない
    [Fact]
    public void AddManualNode_AddsRows()
    {
        var (plan, id) = PlanEdits.AddManualNode(Plan.Empty, "鉱山", [], [new ManualItem("Ore", 60m)], 1, 2);
        var node = Assert.IsType<ManualNode>(plan.FindNode(id));
        Assert.Equal("鉱山", node.Title);
        Assert.Empty(node.Inputs);
        Assert.Equal(new ManualItem("Ore", 60m), Assert.Single(node.Outputs));
        Assert.Throws<ArgumentOutOfRangeException>(() => PlanEdits.AddManualNode(Plan.Empty, "x", [new ManualItem("Ore", -1m)], [], 0, 0));
    }

    // 線を足せる条件
    [Fact]
    public void CanAddLink_ChecksStructure()
    {
        var plan = Chain();
        Assert.True(PlanEdits.CanAddLink(plan, Port("n1", "X"), Port("n3", "X")));
        Assert.False(PlanEdits.CanAddLink(plan, Port("n1", "P"), Port("n2", "P")));      // 同じ線がもうある
        Assert.False(PlanEdits.CanAddLink(plan, Port("n1", "X"), Port("n3", "Y")));      // 製品が違う
        Assert.False(PlanEdits.CanAddLink(plan, Port("n1", "X"), Port("n1", "X")));      // 同じ箱
        Assert.False(PlanEdits.CanAddLink(plan, Port("n9", "X"), Port("n3", "X")));      // 箱が無い
        Assert.False(PlanEdits.CanAddLink(plan, Port("n1", "X"), Port("n9", "X")));
        Assert.Throws<ArgumentException>(() => PlanEdits.AddLink(plan, Port("n1", "P"), Port("n2", "P")));
    }

    // 箱を消すと，つながっていた線も消える．ほかは残る
    [Fact]
    public void RemoveNodes_AlsoRemovesAttachedLinks()
    {
        var plan = PlanEdits.RemoveNodes(Chain(), ["n2", "no-such"]);
        Assert.Equal(["n1", "n3"], plan.Nodes.Select(n => n.Id));
        Assert.Empty(plan.Links);

        var plan2 = PlanEdits.RemoveNodes(Chain(), ["n3"]);
        Assert.Equal(new PlanLink(Port("n1", "P"), Port("n2", "P")), Assert.Single(plan2.Links));
    }

    // 何も変わらないときは，同じインスタンスを返す
    [Fact]
    public void Edits_ThatChangeNothing_ReturnTheSameInstance()
    {
        var plan = Chain();
        Assert.Same(plan, PlanEdits.RemoveNodes(plan, ["no-such"]));
        Assert.Same(plan, PlanEdits.MoveNodes(plan, new Dictionary<string, (double, double)> { ["no-such"] = (1, 1) }));
        Assert.Same(plan, PlanEdits.RemoveLinks(plan, [new PlanLink(Port("n1", "Z"), Port("n2", "Z"))]));
        Assert.Same(plan, PlanEdits.SetCount(plan, "n2", 2));
    }

    // 動かすと，位置だけが変わる
    [Fact]
    public void MoveNodes_ChangesOnlyPositions()
    {
        var plan = PlanEdits.MoveNodes(Chain(), new Dictionary<string, (double, double)> { ["n1"] = (5, 6), ["n3"] = (7, 8) });
        Assert.Equal(new MachineNode("n1", "B1", "R1", 1, 5, 6), plan.FindNode("n1"));
        Assert.Equal(new MachineNode("n2", "B2", "R2", 2, 100, 0), plan.FindNode("n2"));
        Assert.Equal(new MachineNode("n3", "B3", "R3", 3, 7, 8), plan.FindNode("n3"));
        Assert.Equal(2, plan.Links.Count);
    }

    // 台数を変える
    [Fact]
    public void SetCount_ChangesCount()
    {
        var plan = PlanEdits.SetCount(Chain(), "n2", 5);
        Assert.Equal(5, Assert.IsType<MachineNode>(plan.FindNode("n2")).Count);
        Assert.Throws<ArgumentOutOfRangeException>(() => PlanEdits.SetCount(plan, "n2", 0));
        Assert.Throws<ArgumentException>(() => PlanEdits.SetCount(plan, "no-such", 2));
        var (withManual, manualId) = PlanEdits.AddManualNode(plan, "m", [], [], 0, 0);
        Assert.Throws<ArgumentException>(() => PlanEdits.SetCount(withManual, manualId, 2));
    }

    // 手入力の箱を書き換えると，無くなった口の線も消える．残った口の線は残る
    [Fact]
    public void UpdateManualNode_RemovesLinksOfRemovedRows()
    {
        var plan = Chain();
        (plan, var m) = PlanEdits.AddManualNode(plan, "外", [new ManualItem("Q", 5m)], [new ManualItem("P", 10m), new ManualItem("X", 3m)], 0, 0);
        plan = PlanEdits.AddLink(plan, Port(m, "P"), Port("n2", "P"));
        plan = PlanEdits.AddLink(plan, Port(m, "X"), Port("n3", "X"));
        plan = PlanEdits.AddLink(plan, Port("n2", "Q"), Port(m, "Q"));

        var updated = PlanEdits.UpdateManualNode(plan, m, "外 2", [new ManualItem("Q", 6m)], [new ManualItem("P", 12m)]);

        var node = Assert.IsType<ManualNode>(updated.FindNode(m));
        Assert.Equal("外 2", node.Title);
        Assert.Equal(12m, Assert.Single(node.Outputs).PerMonth);
        Assert.Contains(new PlanLink(Port(m, "P"), Port("n2", "P")), updated.Links);
        Assert.Contains(new PlanLink(Port("n2", "Q"), Port(m, "Q")), updated.Links);
        Assert.DoesNotContain(new PlanLink(Port(m, "X"), Port("n3", "X")), updated.Links);
        Assert.Throws<ArgumentException>(() => PlanEdits.UpdateManualNode(plan, "n1", "x", [], []));
    }

    // 線を消す
    [Fact]
    public void RemoveLinks_RemovesOnlyTheGivenLinks()
    {
        var plan = PlanEdits.RemoveLinks(Chain(), [new PlanLink(Port("n1", "P"), Port("n2", "P"))]);
        Assert.Equal(new PlanLink(Port("n2", "Q"), Port("n3", "Q")), Assert.Single(plan.Links));
        Assert.Equal(3, plan.Nodes.Count);
    }

    // 候補から足す: 箱と線が，1 つの計画でいっぺんに足される
    [Fact]
    public void AddProducerFor_AddsNodeAndLinkTogether()
    {
        var (plan, id) = PlanEdits.AddProducerFor(Chain(), Port("n1", "A"), "B0", "R0", 4, -100, 0);
        Assert.Equal("n4", id);
        Assert.Equal(new MachineNode("n4", "B0", "R0", 4, -100, 0), plan.FindNode("n4"));
        Assert.Contains(new PlanLink(Port("n4", "A"), Port("n1", "A")), plan.Links);
        Assert.Equal(3, plan.Links.Count);
        Assert.Throws<ArgumentException>(() => PlanEdits.AddProducerFor(Chain(), Port("no-such", "A"), "B0", "R0", 1, 0, 0));
    }

    [Fact]
    public void AddConsumerFor_AddsNodeAndLinkTogether()
    {
        var (plan, id) = PlanEdits.AddConsumerFor(Chain(), Port("n3", "Z"), "B9", "R9", 1, 300, 0);
        Assert.Contains(new PlanLink(Port("n3", "Z"), Port(id, "Z")), plan.Links);
        Assert.IsType<MachineNode>(plan.FindNode(id));
    }

    [Fact]
    public void AddManualSourceFor_AddsManualNodeWithOneOutputAndLink()
    {
        var (plan, id) = PlanEdits.AddManualSourceFor(Chain(), Port("n1", "A"), "外から", 12.5m, -100, 0);
        var node = Assert.IsType<ManualNode>(plan.FindNode(id));
        Assert.Equal("外から", node.Title);
        Assert.Empty(node.Inputs);
        Assert.Equal(new ManualItem("A", 12.5m), Assert.Single(node.Outputs));
        Assert.Contains(new PlanLink(Port(id, "A"), Port("n1", "A")), plan.Links);
    }
}
```

`GlobalUsings.cs` に `YuukaDev.FactoryPlanner.Core.Plans` を足す．

- [ ] **Step 2: 落ちるのを見る** — Expected: コンパイルエラー（`Plan` が無い）．
- [ ] **Step 3: `Plan.cs` と `PlanEdits.cs` を実装する**（上の決まりのとおり）．
- [ ] **Step 4: 通るのを見る** — Expected: 警告 0，失敗 0．
- [ ] **Step 5: コミット**

```powershell
git add src/YuukaDev.FactoryPlanner.Core/Plans tests/YuukaDev.FactoryPlanner.Core.Tests
git commit -m "feat(core): 計画のモデルと編集を追加"
```

---

### Task 5（重）: 計画ファイル（.fplan）

**Files:**
- Create: `src/YuukaDev.FactoryPlanner.Core/Plans/PlanFile.cs`，`Plans/PlanFileException.cs`
- Test: `tests/YuukaDev.FactoryPlanner.Core.Tests/Plans/PlanFileTests.cs`

**Interfaces:**
- Consumes: `Plan`，`PlanNode` とその 3 種類，`PlanLink`，`PortRef`，`ManualItem`，`PlanEdits`（Task 4），`TempFolder`（Task 1）．
- Produces（名前空間 `YuukaDev.FactoryPlanner.Core.Plans`）:

```csharp
public sealed record PlanView(double X, double Y, double Zoom)
{
    public static PlanView Default { get; }                    // (0, 0, 1)
}
public sealed record PlanDocument(Plan Plan, string? DatasetGameName, PlanView View);   // ファイル 1 つの中身．元に戻す対象は Plan だけ

public enum PlanFileError { BrokenJson, NewerVersion, InvalidContent }
public sealed class PlanFileException : Exception { public PlanFileError Error { get; } }

public static class PlanFile
{
    public const int CurrentFormatVersion = 1;
    public const string Extension = ".fplan";
    public static string Serialize(PlanDocument document);
    public static PlanDocument Deserialize(string json);      // 開けないときは PlanFileException
    public static PlanDocument Load(string path);
    public static void Save(string path, PlanDocument document);
}
```

書く決まり（設計書「計画ファイル」の例と同じ形）:
- 項目の順: `formatVersion`，`dataset`（`gameName`．null なら `null`），`nodes`，`links`，`view`（`x`，`y`，`zoom`）．
- 機械の箱: `id`，`kind`（`"machine"`），`building`，`recipe`，`count`，`x`，`y`．
- 手入力の箱: `id`，`kind`（`"manual"`），`title`，`inputs`，`outputs`（行は `product`，`perMonth`），`x`，`y`．
- 知らない `kind` の箱: `RawJson` のオブジェクトを，項目の順も中身もそのまま書く．ただし `x` と `y` は，いまの `X`・`Y` に置き換える（元に無ければ，末尾に足す）．
- 線: `from`（`node`，`product`），`to`（`node`，`product`）．
- 字下げは 2 文字，改行は `\n`，末尾に改行を 1 つ．日本語は逃がさずそのまま書く．（実装で分かった限界: 全角の空白（U+3000）と，BMP の外の字（`𠮷` など）だけは，.NET の決まりで `\u…` の形で書かれる．読めば元に戻る．）
- 有限でない数（NaN・±∞）の座標は，読むときの既定と同じ値として書く（箱の `x`・`y` は 0．`view` の `x`・`y` は 0，`zoom` は 1）．渡された計画そのものは変えない．（レビュー 1 で足した決まり．JSON に書けない値のせいで保存が失敗し，編集した計画を保存できなくなるのを防ぐ．）
- `Save`: BOM なしの UTF-8．同じフォルダの一時ファイル（名前は `<ファイル名>.<guid>.tmp`）に全部書き，ディスクまで書き切ってから（`Flush(flushToDisk: true)`），元のファイルに置き換える．失敗したら，一時ファイルを消して，例外をそのまま投げる．
- `Load`: UTF-8 として読む（BOM は，あってもなくてもよい）．ファイルが無い・読めないときの例外（`FileNotFoundException` など）は，包まずにそのまま投げる．`PlanFileException` にするのは，中身の問題だけ．

読む決まり:

| 入力 | 扱い |
|---|---|
| JSON として読めない，根がオブジェクトでない | `BrokenJson` |
| `formatVersion` が無い・整数でない・1 より小さい | `InvalidContent` |
| `formatVersion` が 1 より大きい | `NewerVersion` |
| `nodes` / `links` が無い | 空 |
| 箱に，文字列の `id`（空でない）と `kind` が無い．同じ `id` が 2 回 | `InvalidContent` |
| 機械の箱に `building` / `recipe`（文字列）が無い．`count` が無い・整数でない・`int` に収まらない・1 未満 | `InvalidContent` |
| 手入力の箱の行に `product` が無い．`perMonth` が無い・数でない・`decimal` で表せない・負 | `InvalidContent` |
| 手入力の箱の `title` / `inputs` / `outputs` が無い | `""` / 空 / 空 |
| 箱の `x` / `y` が無い・数でない | 0 |
| `kind` が `machine` でも `manual` でもない | `UnknownNode` にして，中身（`RawJson`）をそのまま持つ |
| 線に `from.node` / `from.product` / `to.node` / `to.product`（文字列）が無い | `InvalidContent` |
| まったく同じ線が 2 回 | 最初の 1 本だけにする |
| 線の先の箱が無い | そのまま持つ（消さない） |
| `view` が無い | `PlanView.Default` |
| `view` の `x` / `y` が無い・数でない．`zoom` が無い・数でない・0 以下 | `x`・`y` は 0，`zoom` は 1 |
| `dataset.gameName` が無い | null |
| 知らない項目（根，機械の箱，手入力の箱，線） | 無視する |
| UTF-8 として読めないファイル（BOM つきでも．UTF-16 なども） ※ | `BrokenJson` |
| 知らない `kind` の箱に，書き戻せない文字（片方だけのサロゲート）がある ※ | `BrokenJson` |
| 同じ名前の項目が 2 回ある（どの階層でも） ※ | `InvalidContent` |
| `nodes` / `links` / `title` / `inputs` / `outputs` が，あるのに型が違う（`null` を含む） ※ | `InvalidContent` |
| 箱の `x` / `y`，`view` の数が，`double` に収まらない（`1e400` など） ※ | 「数でない」と同じ |
| `dataset` / `view` がオブジェクトでない．`dataset.gameName` が文字列でない ※ | 無いのと同じ |

※ の行は，実装中に足した決まり．既定の値にして開くと，保存のときに中身が消える・保存できなくなるものは，開かずに断る．`dataset` と `view` は，計画の中身ではなく手がかりなので，緩く読む．

- [ ] **Step 1: テストを書く**

`Plans/PlanFileTests.cs`:

```csharp
namespace YuukaDev.FactoryPlanner.Core.Tests;

public class PlanFileTests
{
    // 設計書「計画ファイル」の例と同じ形（ID は架空のもの）
    private const string SpecExample = """
        {
          "formatVersion": 1,
          "dataset": { "gameName": "<ゲーム名>" },
          "nodes": [
            { "id": "n1", "kind": "machine", "building": "SampleSmelter", "recipe": "SampleSmeltOre", "count": 2, "x": 252, "y": 40 },
            { "id": "n2", "kind": "manual", "title": "鉱山", "inputs": [], "outputs": [ { "product": "Sample_Ore", "perMonth": 60 } ], "x": 16, "y": 74 }
          ],
          "links": [
            { "from": { "node": "n2", "product": "Sample_Ore" }, "to": { "node": "n1", "product": "Sample_Ore" } }
          ],
          "view": { "x": 0, "y": 0, "zoom": 1 }
        }
        """;

    private static PlanFileError ErrorOf(string json) => Assert.Throws<PlanFileException>(() => PlanFile.Deserialize(json)).Error;
    private static string WithNodes(string nodes, string links = "") => $$"""{ "formatVersion": 1, "nodes": [ {{nodes}} ], "links": [ {{links}} ] }""";

    // 設計書の例が読める
    [Fact]
    public void Deserialize_SpecExample()
    {
        var doc = PlanFile.Deserialize(SpecExample);
        Assert.Equal("<ゲーム名>", doc.DatasetGameName);
        Assert.Equal(new PlanView(0, 0, 1), doc.View);
        Assert.Equal(new MachineNode("n1", "SampleSmelter", "SampleSmeltOre", 2, 252, 40), doc.Plan.FindNode("n1"));
        var manual = Assert.IsType<ManualNode>(doc.Plan.FindNode("n2"));
        Assert.Equal("鉱山", manual.Title);
        Assert.Empty(manual.Inputs);
        Assert.Equal(new ManualItem("Sample_Ore", 60m), Assert.Single(manual.Outputs));
        Assert.Equal((16d, 74d), (manual.X, manual.Y));
        Assert.Equal(new PlanLink(new PortRef("n2", "Sample_Ore"), new PortRef("n1", "Sample_Ore")), Assert.Single(doc.Plan.Links));
    }

    // 書いて読むと同じ（もう一度書いた文字列が同じ）
    [Fact]
    public void SerializeThenDeserialize_RoundTrips()
    {
        var doc = PlanFile.Deserialize(SpecExample) with { View = new PlanView(12.5, -3, 0.75) };
        var json = PlanFile.Serialize(doc);
        var again = PlanFile.Deserialize(json);
        Assert.Equal(json, PlanFile.Serialize(again));
        Assert.Equal(new PlanView(12.5, -3, 0.75), again.View);
        Assert.Equal(2, again.Plan.Nodes.Count);
    }

    // 書き方: 日本語はそのまま，改行は \n，末尾に改行，小数の量も正確に
    [Fact]
    public void Serialize_Format()
    {
        var (plan, _) = PlanEdits.AddManualNode(Plan.Empty, "鉱山", [], [new ManualItem("Ore", 12.5m)], 0, 0);
        var json = PlanFile.Serialize(new PlanDocument(plan, null, PlanView.Default));
        Assert.Contains("\"鉱山\"", json);
        Assert.Contains("12.5", json);
        Assert.DoesNotContain("\r", json);
        Assert.EndsWith("}\n", json);
        Assert.Contains("\n  \"nodes\"", json);                         // 字下げは 2 文字
        using var parsed = JsonDocument.Parse(json);
        Assert.Equal(JsonValueKind.Null, parsed.RootElement.GetProperty("dataset").GetProperty("gameName").ValueKind);
        Assert.Equal(1, parsed.RootElement.GetProperty("formatVersion").GetInt32());
    }

    // 知らない kind の箱は，中身をそのまま持ち続け，そのまま書き戻す．動かしたら x と y だけが変わる
    [Fact]
    public void UnknownKind_IsPreserved()
    {
        var doc = PlanFile.Deserialize(WithNodes("""{ "id": "g1", "kind": "group", "children": [1, 2, { "a": "b" }], "x": 5, "y": 6, "note": "メモ" }"""));
        var node = Assert.IsType<UnknownNode>(doc.Plan.FindNode("g1"));
        Assert.Equal("group", node.Kind);
        Assert.Equal((5d, 6d), (node.X, node.Y));

        var moved = doc with { Plan = PlanEdits.MoveNodes(doc.Plan, new Dictionary<string, (double, double)> { ["g1"] = (50, 60) }) };
        using var parsed = JsonDocument.Parse(PlanFile.Serialize(moved));
        var written = parsed.RootElement.GetProperty("nodes")[0];
        Assert.Equal("group", written.GetProperty("kind").GetString());
        Assert.Equal("""[1,2,{"a":"b"}]""", JsonSerializer.Serialize(written.GetProperty("children")));
        Assert.Equal("メモ", written.GetProperty("note").GetString());
        Assert.Equal(50, written.GetProperty("x").GetDouble());
        Assert.Equal(60, written.GetProperty("y").GetDouble());
    }

    // 壊れた JSON は開かない
    [Theory]
    [InlineData("")]
    [InlineData("""{ "formatVersion": 1, "nodes": [""")]
    [InlineData("[]")]
    public void Deserialize_BrokenJson(string json) => Assert.Equal(PlanFileError.BrokenJson, ErrorOf(json));

    // 新しすぎる版は開かない
    [Fact]
    public void Deserialize_NewerVersion() => Assert.Equal(PlanFileError.NewerVersion, ErrorOf("""{ "formatVersion": 2, "nodes": [] }"""));

    // 中身がおかしいものは開かない
    [Theory]
    [InlineData("""{ "nodes": [] }""")]                                                                          // 版が無い
    [InlineData("""{ "formatVersion": 0 }""")]
    [InlineData("""{ "formatVersion": "1" }""")]
    [InlineData("""{ "formatVersion": 1, "nodes": [ { "kind": "machine", "building": "B", "recipe": "R", "count": 1 } ] }""")]                       // id が無い
    [InlineData("""{ "formatVersion": 1, "nodes": [ { "id": "n1", "building": "B", "recipe": "R", "count": 1 } ] }""")]                               // kind が無い
    [InlineData("""{ "formatVersion": 1, "nodes": [ { "id": "n1", "kind": "machine", "building": "B", "recipe": "R", "count": 0 } ] }""")]            // 台数が 0
    [InlineData("""{ "formatVersion": 1, "nodes": [ { "id": "n1", "kind": "machine", "building": "B", "recipe": "R", "count": 1.5 } ] }""")]
    [InlineData("""{ "formatVersion": 1, "nodes": [ { "id": "n1", "kind": "machine", "building": "B", "recipe": "R", "count": 3000000000 } ] }""")]   // int に収まらない
    [InlineData("""{ "formatVersion": 1, "nodes": [ { "id": "n1", "kind": "manual", "outputs": [ { "product": "P", "perMonth": 1e400 } ] } ] }""")]     // decimal で表せない
    [InlineData("""{ "formatVersion": 1, "nodes": [ { "id": "n1", "kind": "machine", "recipe": "R", "count": 1 } ] }""")]                             // building が無い
    [InlineData("""{ "formatVersion": 1, "nodes": [ { "id": "n1", "kind": "manual", "outputs": [ { "product": "P", "perMonth": -1 } ] } ] }""")]      // 負の量
    [InlineData("""{ "formatVersion": 1, "nodes": [ { "id": "n1", "kind": "manual", "outputs": [ { "perMonth": 1 } ] } ] }""")]                       // product が無い
    [InlineData("""{ "formatVersion": 1, "nodes": [ { "id": "n1", "kind": "x" }, { "id": "n1", "kind": "x" } ] }""")]                                 // 同じ id
    [InlineData("""{ "formatVersion": 1, "links": [ { "from": { "node": "n1" }, "to": { "node": "n2", "product": "P" } } ] }""")]                     // 線の製品が無い
    public void Deserialize_InvalidContent(string json) => Assert.Equal(PlanFileError.InvalidContent, ErrorOf(json));

    // 無い項目は，既定の値になる
    [Fact]
    public void Deserialize_Defaults()
    {
        var doc = PlanFile.Deserialize("""{ "formatVersion": 1, "nodes": [ { "id": "m", "kind": "manual" }, { "id": "k", "kind": "machine", "building": "B", "recipe": "R", "count": 3 } ], "view": { "zoom": 0 } }""");
        Assert.Null(doc.DatasetGameName);
        Assert.Equal(PlanView.Default, doc.View);
        var manual = Assert.IsType<ManualNode>(doc.Plan.FindNode("m"));
        Assert.Equal("", manual.Title);
        Assert.Empty(manual.Inputs);
        Assert.Empty(manual.Outputs);
        Assert.Equal(new MachineNode("k", "B", "R", 3, 0, 0), doc.Plan.FindNode("k"));
        Assert.Empty(doc.Plan.Links);
    }

    // まったく同じ線は 1 本にする．先の箱が無い線は，消さずに持つ
    [Fact]
    public void Deserialize_Links()
    {
        const string Link = """{ "from": { "node": "a", "product": "P" }, "to": { "node": "b", "product": "P" } }""";
        const string Dangling = """{ "from": { "node": "a", "product": "P" }, "to": { "node": "gone", "product": "P" } }""";
        var doc = PlanFile.Deserialize(WithNodes("""{ "id": "a", "kind": "manual" }, { "id": "b", "kind": "manual" }""", $"{Link}, {Link}, {Dangling}"));
        Assert.Equal(2, doc.Plan.Links.Count);
        Assert.Contains(new PlanLink(new PortRef("a", "P"), new PortRef("gone", "P")), doc.Plan.Links);
        Assert.Contains("gone", PlanFile.Serialize(doc));
    }

    // 保存: BOM なしの UTF-8．上書きできる．一時ファイルを残さない
    [Fact]
    public void Save_WritesUtf8WithoutBom_AndLeavesNoTempFile()
    {
        using var temp = new TempFolder();
        var path = temp.File("a.fplan");
        var doc = PlanFile.Deserialize(SpecExample);

        PlanFile.Save(path, doc);
        PlanFile.Save(path, doc with { DatasetGameName = "二回目" });

        var bytes = File.ReadAllBytes(path);
        Assert.NotEqual(0xEF, bytes[0]);
        Assert.Equal("二回目", PlanFile.Load(path).DatasetGameName);
        Assert.Equal([path], Directory.GetFiles(temp.Path));
    }

    // 保存の途中で失敗しても，元のファイルが残り，一時ファイルも残らない
    [Fact]
    public void Save_WhenReplacingFails_KeepsTheOriginal()
    {
        using var temp = new TempFolder();
        var path = temp.File("a.fplan");
        var doc = PlanFile.Deserialize(SpecExample);
        PlanFile.Save(path, doc);
        var before = File.ReadAllText(path);

        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.ThrowsAny<Exception>(() => PlanFile.Save(path, doc with { DatasetGameName = "書けないはず" }));
        }

        Assert.Equal(before, File.ReadAllText(path));
        Assert.Equal([path], Directory.GetFiles(temp.Path));
    }

    // 無いファイルを開く
    [Fact]
    public void Load_MissingFile_Throws()
    {
        using var temp = new TempFolder();
        Assert.Throws<FileNotFoundException>(() => PlanFile.Load(temp.File("none.fplan")));
    }
}
```

- [ ] **Step 2: 落ちるのを見る** — Expected: コンパイルエラー（`PlanFile` が無い）．
- [ ] **Step 3: `PlanFile.cs` と `PlanFileException.cs` を実装する**（上の決まりのとおり．書くのは `Utf8JsonWriter`，読むのは `JsonDocument`．知らない `kind` の箱を書くときは `JsonNode` で `x`・`y` を置き換える）．
- [ ] **Step 4: 通るのを見る** — Expected: 警告 0，失敗 0．
- [ ] **Step 5: コミット**

```powershell
git add src/YuukaDev.FactoryPlanner.Core/Plans tests/YuukaDev.FactoryPlanner.Core.Tests
git commit -m "feat(core): 計画ファイル（.fplan）の読み書きを追加"
```

---

### Task 6（重）: 箱の口と量，つなげるかの判定

**Files:**
- Create: `src/YuukaDev.FactoryPlanner.Core/Calculation/PortLookup.cs`
- Create: `tests/YuukaDev.FactoryPlanner.Core.Tests/TestData.cs`
- Test: `tests/YuukaDev.FactoryPlanner.Core.Tests/Calculation/PortLookupTests.cs`

**Interfaces:**
- Consumes: `Dataset`，`Building`，`Recipe`，`RecipeItem`，`LocalizedNames`（Task 3），`Plan`，`PlanNode` とその 3 種類，`PortRef`，`PlanLink`（Task 4），`Rational`（Task 1）．
- Produces（名前空間 `YuukaDev.FactoryPlanner.Core.Calculation`）:

```csharp
public enum PortDirection { Input, Output }
public enum NodeStatus { Ok, MissingInDataset, UnknownKind }
// Quantity = 台数を掛けた月あたりの量（null = 量が決まっていない）．PerMachine = 1 台・月あたりの量（手入力の箱では null）．IsDisposal = 捨てるレシピの入口
public sealed record PortInfo(string ProductId, PortDirection Direction, Rational? Quantity, Rational? PerMachine, bool IsDisposal);
public sealed record NodePorts(string NodeId, NodeStatus Status, ImmutableArray<PortInfo> Inputs, ImmutableArray<PortInfo> Outputs)
{
    public PortInfo? Find(PortDirection direction, string productId);
}
public enum LinkCheck { Ok, NodeNotFound, SameNode, DifferentProduct, NoSuchPort, UnknownQuantity, AlreadyLinked }

public static class PortLookup
{
    public const int TicksPerMonth = 600;
    public static NodePorts Describe(PlanNode node, Dataset dataset);
    public static LinkCheck CheckLink(Plan plan, Dataset dataset, PortRef from, PortRef to);
}
```

- テスト用（名前空間 `YuukaDev.FactoryPlanner.Core.Tests`）:

```csharp
internal static class TestData
{
    // 建物を並べたデータセット．製品は，レシピに出てくる ID から自動で作る（名前なし）．ゲーム名は "test"
    public static Dataset MakeDataset(params Building[] buildings);
    // IsUnlocked = true，名前なし
    public static Building MakeBuilding(string id, int workers, params Recipe[] recipes);
    // items の書き方: "Ore:12, Fuel:3"．量に "?" を書くと不明．末尾に "!" を付けると isRate（"Torque:500!"）．量は小数も書ける（"A:2.5"）．"" は「なし」
    public static Recipe MakeRecipe(string id, int ticks, string inputs, string outputs,
        bool disposal = false, int electricityKw = 0, int generatedKw = 0, bool? unlocked = true);
}
```

`Describe` の決まり:
- 機械の箱: 建物かレシピがデータセットに無ければ `MissingInDataset`（口は空）．あれば，入口・出口をレシピの順に並べる．`PerMachine` = `IsRate` なら量そのまま，そうでなければ 量 × 600 ÷ 所要ティック．`Quantity` = `PerMachine` × 台数．量が null なら両方 null．`IsDisposal` は，捨てるレシピの入口だけ真．
- 手入力の箱: `Ok`．行を口にする．`Quantity` = `PerMonth`，`PerMachine` = null，`IsDisposal` = false．
- 知らない kind の箱: `UnknownKind`（口は空）．
- 同じ側に同じ製品が 2 回出てきたら，最初の位置に 1 つにまとめ，量を足す（どれかが null なら null）．機械の箱でも手入力の箱でも同じ．

`CheckLink` の決まり（上から順に見て，最初に当たったものを返す）: どちらかの箱が無い → `NodeNotFound`．同じ箱 → `SameNode`．製品が違う → `DifferentProduct`．`from` の箱に，その製品の出口が無い，または `to` の箱に，その製品の入口が無い（箱が `Ok` でないときも）→ `NoSuchPort`．どちらかの口の量が null → `UnknownQuantity`．同じ線がもうある → `AlreadyLinked`．それ以外 → `Ok`．

- [ ] **Step 1: テストを書く**

`Calculation/PortLookupTests.cs`:

```csharp
namespace YuukaDev.FactoryPlanner.Core.Tests;

public class PortLookupTests
{
    private static readonly Dataset Data = TestData.MakeDataset(
        TestData.MakeBuilding("Smelter", 6, TestData.MakeRecipe("Smelt", 300, "Ore:12, Fuel:3", "Melt:9, Dross:3, Fume:6")),
        TestData.MakeBuilding("Bench", 4, TestData.MakeRecipe("Slow", 700, "Plate:5", "Part:3")),
        TestData.MakeBuilding("Turbine", 1, TestData.MakeRecipe("Spin", 100, "Steam:4", "Torque:500!")),
        TestData.MakeBuilding("Mixer", 2, TestData.MakeRecipe("Mix", 240, "Water:10", "Gel:6, Lump:?")),
        TestData.MakeBuilding("Vent", 0, TestData.MakeRecipe("VentFume", 200, "Fume:15", "Haze:5", disposal: true)),
        TestData.MakeBuilding("Twice", 1, TestData.MakeRecipe("Dup", 600, "A:1, B:5, A:2", "C:3")));

    private static Rational R(long n, long d = 1) => new(n, d);
    private static MachineNode Machine(string building, string recipe, int count = 1, string id = "n1") => new(id, building, recipe, count, 0, 0);
    private static PortRef Port(string node, string product) => new(node, product);

    // 1 台あたり = 量 × 600 ÷ 所要ティック．箱の量 = 1 台あたり × 台数．口はレシピの順
    [Fact]
    public void Describe_Machine_MultipliesByMonthAndCount()
    {
        var ports = PortLookup.Describe(Machine("Smelter", "Smelt", 2), Data);
        Assert.Equal(NodeStatus.Ok, ports.Status);
        Assert.Equal(["Ore", "Fuel"], ports.Inputs.Select(p => p.ProductId));
        Assert.Equal(["Melt", "Dross", "Fume"], ports.Outputs.Select(p => p.ProductId));
        Assert.Equal(new PortInfo("Ore", PortDirection.Input, R(48), R(24), false), ports.Inputs[0]);
        Assert.Equal(new PortInfo("Fuel", PortDirection.Input, R(12), R(6), false), ports.Inputs[1]);
        Assert.Equal(new PortInfo("Melt", PortDirection.Output, R(36), R(18), false), ports.Outputs[0]);
        Assert.Equal(R(24), ports.Find(PortDirection.Output, "Fume")!.Quantity);
        Assert.Null(ports.Find(PortDirection.Input, "Melt"));
    }

    // 割り切れない量も，正確に持つ
    [Fact]
    public void Describe_NonDivisibleDuration_IsExact()
    {
        var ports = PortLookup.Describe(Machine("Bench", "Slow"), Data);
        Assert.Equal(R(30, 7), ports.Inputs[0].Quantity);
        Assert.Equal(R(18, 7), ports.Outputs[0].Quantity);
    }

    // isRate の量は，所要時間で割らずに，そのまま台数を掛ける
    [Fact]
    public void Describe_RateItem_IsNotNormalized()
    {
        var ports = PortLookup.Describe(Machine("Turbine", "Spin", 3), Data);
        Assert.Equal(R(72), ports.Inputs[0].Quantity);            // 4 × 6 × 3
        Assert.Equal(R(1500), ports.Outputs[0].Quantity);         // 500 × 3
        Assert.Equal(R(500), ports.Outputs[0].PerMachine);
    }

    // 量が決まっていない出口
    [Fact]
    public void Describe_UnknownQuantity_IsNull()
    {
        var lump = PortLookup.Describe(Machine("Mixer", "Mix", 2), Data).Find(PortDirection.Output, "Lump")!;
        Assert.Null(lump.Quantity);
        Assert.Null(lump.PerMachine);
    }

    // 捨てるレシピでは，入口だけに印が付く
    [Fact]
    public void Describe_DisposalRecipe_MarksInputsOnly()
    {
        var ports = PortLookup.Describe(Machine("Vent", "VentFume"), Data);
        Assert.True(ports.Inputs[0].IsDisposal);
        Assert.False(ports.Outputs[0].IsDisposal);
        Assert.Equal(R(45), ports.Inputs[0].Quantity);
        Assert.Equal(R(15), ports.Outputs[0].Quantity);
    }

    // データに無い建物・レシピの箱，知らない kind の箱には，口が無い
    [Fact]
    public void Describe_MissingOrUnknown_HasNoPorts()
    {
        var noBuilding = PortLookup.Describe(Machine("Nope", "Smelt"), Data);
        var noRecipe = PortLookup.Describe(Machine("Smelter", "Nope"), Data);
        var unknown = PortLookup.Describe(new UnknownNode("g", "group", "{}", 0, 0), Data);
        Assert.Equal(NodeStatus.MissingInDataset, noBuilding.Status);
        Assert.Equal(NodeStatus.MissingInDataset, noRecipe.Status);
        Assert.Equal(NodeStatus.UnknownKind, unknown.Status);
        Assert.Empty(noBuilding.Inputs);
        Assert.Empty(noRecipe.Outputs);
        Assert.Empty(unknown.Inputs);
    }

    // 手入力の箱は，入れた量そのまま
    [Fact]
    public void Describe_ManualNode_UsesRowsAsIs()
    {
        var node = new ManualNode("m", "鉱山", ImmutableList.Create(new ManualItem("Part", 2.5m)), ImmutableList.Create(new ManualItem("Ore", 60m)), 0, 0);
        var ports = PortLookup.Describe(node, Data);
        Assert.Equal(NodeStatus.Ok, ports.Status);
        Assert.Equal(new PortInfo("Part", PortDirection.Input, R(5, 2), null, false), Assert.Single(ports.Inputs));
        Assert.Equal(new PortInfo("Ore", PortDirection.Output, R(60), null, false), Assert.Single(ports.Outputs));
    }

    // 手入力の箱に同じ製品の行が 2 つあれば，足して 1 つの口にする
    [Fact]
    public void Describe_ManualNodeWithDuplicateRows_MergesThem()
    {
        var node = new ManualNode("m", "", ImmutableList<ManualItem>.Empty,
            ImmutableList.Create(new ManualItem("Ore", 10m), new ManualItem("Fuel", 1m), new ManualItem("Ore", 2.5m)), 0, 0);
        var ports = PortLookup.Describe(node, Data);
        Assert.Equal(["Ore", "Fuel"], ports.Outputs.Select(p => p.ProductId));
        Assert.Equal(R(25, 2), ports.Outputs[0].Quantity);
    }

    // レシピの同じ側に同じ製品が 2 回出てきても，1 つの口にまとめる
    [Fact]
    public void Describe_RecipeWithDuplicateProduct_MergesThem()
    {
        var ports = PortLookup.Describe(Machine("Twice", "Dup"), Data);
        Assert.Equal(["A", "B"], ports.Inputs.Select(p => p.ProductId));
        Assert.Equal(R(3), ports.Inputs[0].Quantity);
    }

    // つなげるかの判定
    [Fact]
    public void CheckLink_ReportsTheFirstProblem()
    {
        var plan = new Plan(ImmutableList.Create<PlanNode>(
            Machine("Smelter", "Smelt", 1, "s"), Machine("Vent", "VentFume", 1, "v"), Machine("Mixer", "Mix", 1, "x"),
            Machine("Nope", "Nope", 1, "gone"),
            new ManualNode("m", "", ImmutableList.Create(new ManualItem("Lump", 1m), new ManualItem("Fume", 1m)), ImmutableList<ManualItem>.Empty, 0, 0)),
            ImmutableList.Create(new PlanLink(Port("s", "Fume"), Port("v", "Fume"))));

        Assert.Equal(LinkCheck.Ok, PortLookup.CheckLink(plan, Data, Port("s", "Fume"), Port("m", "Fume")));
        Assert.Equal(LinkCheck.NodeNotFound, PortLookup.CheckLink(plan, Data, Port("zz", "Fume"), Port("v", "Fume")));
        Assert.Equal(LinkCheck.SameNode, PortLookup.CheckLink(plan, Data, Port("s", "Fume"), Port("s", "Fume")));
        Assert.Equal(LinkCheck.DifferentProduct, PortLookup.CheckLink(plan, Data, Port("s", "Fume"), Port("v", "Haze")));
        Assert.Equal(LinkCheck.NoSuchPort, PortLookup.CheckLink(plan, Data, Port("s", "Ore"), Port("m", "Ore")));        // Ore は s の入口で，出口ではない
        Assert.Equal(LinkCheck.NoSuchPort, PortLookup.CheckLink(plan, Data, Port("s", "Melt"), Port("v", "Melt")));      // v に Melt の入口は無い
        Assert.Equal(LinkCheck.NoSuchPort, PortLookup.CheckLink(plan, Data, Port("gone", "Fume"), Port("v", "Fume")));   // データに無い箱
        Assert.Equal(LinkCheck.UnknownQuantity, PortLookup.CheckLink(plan, Data, Port("x", "Lump"), Port("m", "Lump")));
        Assert.Equal(LinkCheck.AlreadyLinked, PortLookup.CheckLink(plan, Data, Port("s", "Fume"), Port("v", "Fume")));
    }
}
```

`GlobalUsings.cs` に `YuukaDev.FactoryPlanner.Core.Calculation` を足す．

- [ ] **Step 2: 落ちるのを見る** — Expected: コンパイルエラー（`PortLookup`，`TestData` が無い）．
- [ ] **Step 3: `TestData.cs` と `PortLookup.cs` を実装する**（上の決まりのとおり）．
- [ ] **Step 4: 通るのを見る** — Expected: 警告 0，失敗 0．
- [ ] **Step 5: コミット**

```powershell
git add src/YuukaDev.FactoryPlanner.Core/Calculation tests/YuukaDev.FactoryPlanner.Core.Tests
git commit -m "feat(core): 箱の口と量，つなげるかの判定を追加"
```

---

### Task 7（重）: 流し方（1 つの網の中で，線ごとの流量を決める）

**Files:**
- Create: `src/YuukaDev.FactoryPlanner.Core/Calculation/FlowSolver.cs`
- Test: `tests/YuukaDev.FactoryPlanner.Core.Tests/Calculation/FlowSolverTests.cs`

**Interfaces:**
- Consumes: `Rational`（Task 1）．
- Produces（名前空間 `YuukaDev.FactoryPlanner.Core.Calculation`．`internal`）:

```csharp
internal sealed record FlowOutlet(string Id, Rational Quantity, bool IsManual);      // IsManual = 手入力の箱の出口
internal sealed record FlowInlet(string Id, Rational Demand, bool IsDisposal);       // IsDisposal = 捨てるレシピの入口
internal static class FlowSolver
{
    // 1 つの製品について，線ごとの流量を決める．結果には，渡した線の全部が入る（流れない線は 0）
    public static IReadOnlyDictionary<(string Outlet, string Inlet), Rational> Solve(
        IReadOnlyCollection<FlowOutlet> outlets,
        IReadOnlyCollection<FlowInlet> inlets,
        IReadOnlyCollection<(string Outlet, string Inlet)> links);
}
```

渡し方がおかしいとき（出口どうし・入口どうしで同じ `Id`，線が無い `Id` を指す，同じ線が 2 回，量が負）は `ArgumentException`．出口と入口が同じ `Id` を持つのは構わない（別のものとして扱う）．

**アルゴリズム**（設計書「計算」の 3．このとおりに作る）:

```
前準備
  出口・入口・線を Id の順（Ordinal）に並べ直す（渡された順に依存しないため）．
  flow[線] = 0．
  残り(出口) = Quantity − その出口から出る flow の合計
  残り(入口) = Demand   − その入口に入る flow の合計

段(sources, sinks, usable)
  sources = この段で流し始めてよい出口の集合
  sinks   = この段で流し込んでよい入口の集合
  usable  = この段で，前向き（出口 → 入口）に使ってよい線の集合

  1) 比例で配る（「残り」は，この段の開始時点の値を使う．配っている途中で更新しない）
     各 o ∈ sources（残り(o) > 0）について:
       T = o と線でつながる j ∈ sinks のうち，残り(j) > 0 のもの
       D = Σ 残り(j)（j ∈ T）
       D > 0 なら，各 j ∈ T に  仮[o, j] = 残り(o) × 残り(j) ÷ D
     各 j ∈ sinks について:
       S = Σ 仮[o, j]
       S > 残り(j) なら，その j の 仮[o, j] の全部に  残り(j) ÷ S  を掛ける
     flow += 仮

  2) 流し足す（増加道を，幅優先で探す）
     くり返す:
       残り > 0 の sources を，Id の順に，全部キューに入れて探索を始める
       出口 o からは，usable な線 (o, j) で入口 j へ進める（いくらでも流せる）
       入口 j からは，flow[o', j] > 0 の線を逆にたどって出口 o' へ戻れる（戻せる量は flow[o', j]．usable かどうかは問わない）
       隣は Id の順に見る．一度訪れたものには戻らない
       残り > 0 の sinks に着いたら，そこで探索をやめる（最初に着いたもの）
       着けなければ終わり
       流す量 = 道の上の最小値（出発点の 残り，逆にたどった線の flow，着いた入口の 残り）
       前向きの線には flow を足し，逆にたどった線からは flow を引く

Solve
  第 1 段: 段(機械の出口，ふつうの入口，「機械の出口 → ふつうの入口」の線)
  第 2 段: 段(手入力の出口，ふつうの入口，「入口がふつうの入口」である線の全部)
  第 3 段: 段(機械の出口，捨てる入口，「手入力の出口 → 捨てる入口」以外の線の全部)
```

（機械の出口 = `IsManual` が偽．ふつうの入口 = `IsDisposal` が偽．）

- [ ] **Step 1: テストを書く**

`Calculation/FlowSolverTests.cs`:

```csharp
namespace YuukaDev.FactoryPlanner.Core.Tests;

public class FlowSolverTests
{
    private static FlowOutlet M(string id, long quantity) => new(id, quantity, IsManual: false);     // 機械の出口
    private static FlowOutlet H(string id, long quantity) => new(id, quantity, IsManual: true);      // 手入力の出口
    private static FlowInlet N(string id, long demand) => new(id, demand, IsDisposal: false);        // ふつうの入口
    private static FlowInlet D(string id, long demand) => new(id, demand, IsDisposal: true);         // 捨てる入口
    private static Rational R(long n, long d = 1) => new(n, d);

    private static IReadOnlyDictionary<(string Outlet, string Inlet), Rational> Solve(FlowOutlet[] outlets, FlowInlet[] inlets, params (string, string)[] links) =>
        FlowSolver.Solve(outlets, inlets, links);

    // 設計書の例 1: 出口 60 → 入口 30 と 90: 15 と 45
    [Fact]
    public void Example1_OneOutletTwoInlets_SplitsByDemand()
    {
        var f = Solve([M("o", 60)], [N("a", 30), N("b", 90)], ("o", "a"), ("o", "b"));
        Assert.Equal(R(15), f[("o", "a")]);
        Assert.Equal(R(45), f[("o", "b")]);
    }

    // 設計書の例 2: 出口 60 と 60 → 入口 100: 50 と 50
    [Fact]
    public void Example2_TwoEqualOutletsOneInlet()
    {
        var f = Solve([M("o1", 60), M("o2", 60)], [N("a", 100)], ("o1", "a"), ("o2", "a"));
        Assert.Equal(R(50), f[("o1", "a")]);
        Assert.Equal(R(50), f[("o2", "a")]);
    }

    // 設計書の例 3: 出口 60 と 30 → 入口 60: 40 と 20
    [Fact]
    public void Example3_TwoUnequalOutletsOneInlet()
    {
        var f = Solve([M("o1", 60), M("o2", 30)], [N("a", 60)], ("o1", "a"), ("o2", "a"));
        Assert.Equal(R(40), f[("o1", "a")]);
        Assert.Equal(R(20), f[("o2", "a")]);
    }

    // 出口は，出せる量の全部を差し出して，その比で分け合う: 出口 90 と 30 → 入口 60: 45 と 15
    [Fact]
    public void OutletsShareAnInletInProportionToWhatTheyOffer()
    {
        var f = Solve([M("o1", 90), M("o2", 30)], [N("a", 60)], ("o1", "a"), ("o2", "a"));
        Assert.Equal(R(45), f[("o1", "a")]);
        Assert.Equal(R(15), f[("o2", "a")]);
    }

    // 設計書の例 4: A(100) → X(100)・Y(100)，B(100) → Y だけ: A→X 100，B→Y 100，A→Y 0
    [Fact]
    public void Example4_ReroutesSoThatNothingIsShort()
    {
        var f = Solve([M("A", 100), M("B", 100)], [N("X", 100), N("Y", 100)], ("A", "X"), ("A", "Y"), ("B", "Y"));
        Assert.Equal(R(100), f[("A", "X")]);
        Assert.Equal(R(0), f[("A", "Y")]);
        Assert.Equal(R(100), f[("B", "Y")]);
    }

    // 設計書の例 5: A(100) → X(100)・Y(100)，B(50) → Y だけ: A→X 50，A→Y 50，B→Y 50（足り具合は揃えない）
    [Fact]
    public void Example5_DoesNotEqualizeFillRates()
    {
        var f = Solve([M("A", 100), M("B", 50)], [N("X", 100), N("Y", 100)], ("A", "X"), ("A", "Y"), ("B", "Y"));
        Assert.Equal(R(50), f[("A", "X")]);
        Assert.Equal(R(50), f[("A", "Y")]);
        Assert.Equal(R(50), f[("B", "Y")]);
    }

    // 設計書の例 6: 出口 48 を，ふつうの入口（48）と捨てる入口（60）につなぐ: 48 と 0
    [Fact]
    public void Example6_DisposalTakesOnlyTheRemainder()
    {
        var f = Solve([M("o", 48)], [N("n", 48), D("d", 60)], ("o", "n"), ("o", "d"));
        Assert.Equal(R(48), f[("o", "n")]);
        Assert.Equal(R(0), f[("o", "d")]);
    }

    // 残りがあれば，捨てる入口が受ける: 出口 100 → ふつう 48，捨てる 60: 48 と 52
    [Fact]
    public void DisposalTakesTheRemainder_WhenThereIsOne()
    {
        var f = Solve([M("o", 100)], [N("n", 48), D("d", 60)], ("o", "n"), ("o", "d"));
        Assert.Equal(R(48), f[("o", "n")]);
        Assert.Equal(R(52), f[("o", "d")]);
    }

    // 設計書の例 7: 入口 60 に，機械の出口 48 と手入力の出口 60: 機械から 48，手入力から 12
    [Fact]
    public void Example7_ManualGivesOnlyTheShortfall()
    {
        var f = Solve([M("m", 48), H("h", 60)], [N("a", 60)], ("m", "a"), ("h", "a"));
        Assert.Equal(R(48), f[("m", "a")]);
        Assert.Equal(R(12), f[("h", "a")]);
    }

    // 第 2 段の付け替え: A(機械 100) → X(100)・Y(100)，H(手入力 100) → Y だけ: A→X 100，A→Y 0，H→Y 100
    [Fact]
    public void Stage2_ReroutesMachineFlowSoThatManualCanFillTheRest()
    {
        var f = Solve([M("A", 100), H("H", 100)], [N("X", 100), N("Y", 100)], ("A", "X"), ("A", "Y"), ("H", "Y"));
        Assert.Equal(R(100), f[("A", "X")]);
        Assert.Equal(R(0), f[("A", "Y")]);
        Assert.Equal(R(100), f[("H", "Y")]);
    }

    // 第 3 段の付け替え: A(100) → X(ふつう 100)・Dz(捨てる 100)，B(100) → X だけ: B→X 100，A→X 0，A→Dz 100
    [Fact]
    public void Stage3_ReroutesSoThatDisposalGetsAsMuchAsPossible()
    {
        var f = Solve([M("A", 100), M("B", 100)], [N("X", 100), D("Dz", 100)], ("A", "X"), ("A", "Dz"), ("B", "X"));
        Assert.Equal(R(0), f[("A", "X")]);
        Assert.Equal(R(100), f[("B", "X")]);
        Assert.Equal(R(100), f[("A", "Dz")]);
    }

    // 手入力の出口から，捨てる入口へは流さない
    [Fact]
    public void ManualNeverFlowsIntoDisposal()
    {
        var f = Solve([M("m", 10), H("h", 50)], [D("d", 60)], ("m", "d"), ("h", "d"));
        Assert.Equal(R(10), f[("m", "d")]);
        Assert.Equal(R(0), f[("h", "d")]);
    }

    // 割り切れない量: 出口 100 → 入口 100 が 3 つ: 100/3 ずつ．合計はちょうど 100
    [Fact]
    public void NonDivisibleAmounts_AreExact()
    {
        var f = Solve([M("o", 100)], [N("a", 100), N("b", 100), N("c", 100)], ("o", "a"), ("o", "b"), ("o", "c"));
        Assert.Equal(R(100, 3), f[("o", "a")]);
        Assert.Equal(R(100), f[("o", "a")] + f[("o", "b")] + f[("o", "c")]);
    }

    // 量が 0 の出口・入口，線の無い網
    [Fact]
    public void ZeroAndEmpty()
    {
        Assert.Empty(Solve([M("o", 60)], [N("a", 30)]));
        var f = Solve([M("o", 0)], [N("a", 30), N("b", 0)], ("o", "a"), ("o", "b"));
        Assert.Equal(R(0), f[("o", "a")]);
        Assert.Equal(R(0), f[("o", "b")]);
    }

    // おかしな渡し方は受け付けない
    [Fact]
    public void InvalidInput_Throws()
    {
        Assert.Throws<ArgumentException>(() => Solve([M("o", 1), M("o", 2)], [N("a", 1)]));
        Assert.Throws<ArgumentException>(() => Solve([M("o", 1)], [N("a", 1)], ("o", "zz")));
        Assert.Throws<ArgumentException>(() => Solve([M("o", 1)], [N("a", 1)], ("o", "a"), ("o", "a")));
        Assert.Throws<ArgumentException>(() => Solve([M("o", -1)], [N("a", 1)], ("o", "a")));
    }

    // 必ず成り立つこと（設計書の a〜e）を，乱数で作った小さな網 300 個で確かめる（種は固定）
    [Fact]
    public void Invariants_HoldOnRandomNets()
    {
        var random = new Random(20261228);
        for (var i = 0; i < 300; i++)
        {
            // 機械の出口 1〜4 個，手入力の出口 0〜2 個，ふつうの入口 1〜4 個，捨てる入口 0〜2 個．量は 1〜100 の整数．
            // 出口と入口の組のそれぞれを，確率 1/2 で線にする．
            // 確かめること（a〜e は，設計書「計算」3 の「必ず成り立つこと」）:
            //   a. どの出口も，出る量の合計 ≤ 量．どの入口も，入る量の合計 ≤ 必要量．どの線も 0 以上
            //   b. ふつうの入口に届く量の合計 = 「全部の出口 → ふつうの入口」の最大流（このテストの中に，整数の素朴な最大流を別に書いて比べる）
            //   c. 手入力の出口から出る量の合計 = b の値 −「機械の出口だけ → ふつうの入口」の最大流
            //   d. 同じ網から捨てる入口（と，そこへの線）を除いて解いても，ふつうの入口のそれぞれに届く量の合計が同じ
            //   e. 出口・入口・線を逆の順に並べて渡しても，線ごとの結果が同じ
            //   ほかに: 「手入力の出口 → 捨てる入口」の線は，全部 0
        }
    }
}
```

`Invariants_HoldOnRandomNets` は，コメントのとおりに中身を書く（網の作り方と，比べる相手の最大流は，テストのクラスの中の private なメソッドにする）．

- [ ] **Step 2: 落ちるのを見る** — Expected: コンパイルエラー（`FlowSolver` が無い）．
- [ ] **Step 3: `FlowSolver.cs` を実装する**（上のアルゴリズムのとおり）．
- [ ] **Step 4: 通るのを見る** — Expected: 警告 0，失敗 0．
- [ ] **Step 5: コミット**

```powershell
git add src/YuukaDev.FactoryPlanner.Core/Calculation tests/YuukaDev.FactoryPlanner.Core.Tests
git commit -m "feat(core): 網の流し方を追加"
```

---

### Task 8（重）: 計画全体の計算（余り・不足，「あと k 台」，収支，合計）

**Files:**
- Create: `src/YuukaDev.FactoryPlanner.Core/Calculation/CalcResult.cs`，`Calculation/PlanCalculator.cs`
- Test: `tests/YuukaDev.FactoryPlanner.Core.Tests/Calculation/PlanCalculatorTests.cs`

**Interfaces:**
- Consumes: `PortLookup.Describe`，`NodePorts`，`PortInfo`，`PortDirection`，`NodeStatus`（Task 6），`FlowSolver.Solve`，`FlowOutlet`，`FlowInlet`（Task 7），`Plan` ほか（Task 4），`Dataset` ほか（Task 3），`TestData`（Task 6）．
- Produces（名前空間 `YuukaDev.FactoryPlanner.Core.Calculation`）:

```csharp
public enum PortState { Balanced, Shortage, External, Headroom, Surplus, UnknownQuantity }
// 「〈建物〉をあと Count 台で足りる」．NodeId = 足りない製品を出している箱，BuildingId = その建物
public sealed record MoreMachinesHint(string NodeId, string BuildingId, int Count);
// Delivered = 入口なら届いた量の合計，出口なら流した量の合計．Gap = 不足・外から要る量・余力・余りの量（State による．無ければ 0）
public sealed record PortResult(string ProductId, PortDirection Direction, Rational? Quantity, PortState State, Rational Delivered, Rational Gap, MoreMachinesHint? Hint);
public sealed record NodeResult(string NodeId, NodeStatus Status, ImmutableArray<PortResult> Inputs, ImmutableArray<PortResult> Outputs);
public sealed record LinkResult(Rational? Flow, bool IsToDisposal);              // Flow が null = 計算に入れなかった線
public sealed record ShortageRow(string ProductId, Rational Shortage, Rational Produced, Rational Consumed);
public sealed record ExternalRow(string ProductId, Rational Unconnected, Rational FromManual)
{
    public Rational Total { get; }                                                // Unconnected + FromManual
}
public sealed record SurplusRow(string ProductId, Rational Surplus);
public sealed record DisposalRow(string ProductId, Rational Disposed, Rational Headroom);
public sealed record Balance(ImmutableArray<ShortageRow> Shortages, ImmutableArray<ExternalRow> External, ImmutableArray<SurplusRow> Surplus, ImmutableArray<DisposalRow> Disposal);
public sealed record Totals(long Machines, long Workers, Rational ElectricityConsumedKw, Rational ElectricityGeneratedKw);
public sealed record CalcResult(ImmutableDictionary<string, NodeResult> Nodes, ImmutableDictionary<PlanLink, LinkResult> Links, Balance Balance, Totals Totals);

public static class PlanCalculator
{
    public static CalcResult Calculate(Plan plan, Dataset dataset);
}
```

計算の決まり（設計書「計算」の 2〜8）:

1. 全部の箱を `PortLookup.Describe` で口にする．`Nodes` には全部の箱が入る（`Ok` でない箱は，口が空）．
2. **計算に入れる線**: 両方の箱があって `Ok`，2 つの箱が別，製品が同じ，`From` の箱にその製品の出口があり，`To` の箱にその製品の入口があり，どちらの量も null でない線．それ以外の線は `LinkResult(null, false)`．`Links` には，計画の線の全部が入る．
3. **網**: 計算に入れる線を製品ごとに分け，線でつながった出口と入口のまとまりごとに `FlowSolver.Solve` を呼ぶ．出口・入口の `Id` は箱の ID．`IsManual` は手入力の箱の出口，`IsDisposal` は `PortInfo.IsDisposal`．`LinkResult.IsToDisposal` は，入口が捨てる入口のとき真．
4. **口の状態**（上から順に）:
   - 量が null → `UnknownQuantity`（`Delivered` と `Gap` は 0）．
   - 出口: `Gap` = 量 − 流した量．正なら `Surplus`，0 なら `Balanced`．
   - 捨てる入口: `Gap` = 量 − 届いた量．正なら `Headroom`，0 なら `Balanced`．
   - ふつうの入口で，計算に入れる線が 1 本もつながっていない: 量が正なら `External`（`Gap` = 量），0 なら `Balanced`．
   - ふつうの入口で，つながっている: `Gap` = 量 − 届いた量．正なら `Shortage`，0 なら `Balanced`．
5. **「あと k 台」**: 網の中に `Shortage` の入口があり，その網で出口を持つ箱がちょうど 1 つで，それが機械の箱のとき，k =（その網の不足の合計 ÷ その出口の `PerMachine`）の切り上げ．その網の `Shortage` の入口の全部に，同じ `MoreMachinesHint` を付ける．`PerMachine` が 0 のときは付けない．
6. **収支**（どの欄も，量が 0 の行は出さない．行は，量の大きい順．同じなら製品の ID の順（Ordinal））:
   - `Shortages`: 製品ごとの `Shortage` の `Gap` の合計（並べる量）．`Produced` = その製品の出口の量の合計（`Ok` の箱の全部．手入力の箱も入る），`Consumed` = その製品のふつうの入口の量の合計．
   - `External`: `Unconnected` = `External` の入口の `Gap` の合計．`FromManual` = 手入力の箱の出口から流した量の合計．並べる量は `Total`．
   - `Surplus`: 機械の箱の出口の `Surplus` の `Gap` の合計（手入力の箱の出口は入れない）．
   - `Disposal`: `Disposed` = 捨てる入口に届いた量の合計（並べる量）．`Headroom` = その製品の捨てる入口の `Gap` の合計．`Disposed` が 0 の製品は出さない．
7. **合計**: `Ok` の機械の箱だけを数える．`Machines` = 台数の合計．`Workers` = 建物の労働者（null は 0）× 台数の合計．電力は，レシピの `ElectricityKw` / `GeneratedKw`（null は 0）× 台数の合計．不足があっても，全台がフルに動く前提で数える．台数が大きくてもあふれないように，`long` で数える．
8. 結果は，計画の中の箱と線の並び順に依存しない．
9. 結果の `ImmutableArray` は，`default` のままにしない（空は `ImmutableArray<T>.Empty`）．

- [ ] **Step 1: テストを書く**

`Calculation/PlanCalculatorTests.cs`:

```csharp
namespace YuukaDev.FactoryPlanner.Core.Tests;

public class PlanCalculatorTests
{
    private static readonly Dataset Data = TestData.MakeDataset(
        TestData.MakeBuilding("Smelter", 6, TestData.MakeRecipe("Smelt", 300, "Ore:12, Fuel:3", "Melt:9, Dross:3, Fume:6")),      // 1 台: 24, 6 → 18, 6, 12
        TestData.MakeBuilding("Caster", 2, TestData.MakeRecipe("Cast", 400, "Melt:8", "Plate:8", electricityKw: 40)),             // 1 台: 12 → 12
        TestData.MakeBuilding("Bench", 4, TestData.MakeRecipe("Assemble", 200, "Plate:5", "Part:4", electricityKw: 60)),          // 1 台: 15 → 12
        TestData.MakeBuilding("Vent", 0, TestData.MakeRecipe("VentFume", 200, "Fume:15", "Haze:5", disposal: true)),              // 1 台: 45 → 15
        TestData.MakeBuilding("Dynamo", 1, TestData.MakeRecipe("Generate", 100, "Torque:500!", "", generatedKw: 450)),
        TestData.MakeBuilding("Mixer", 2, TestData.MakeRecipe("Mix", 240, "Water:10", "Gel:6, Lump:?")),
        TestData.MakeBuilding("LoopA", 1, TestData.MakeRecipe("XtoY", 100, "X:10", "Y:10")),
        TestData.MakeBuilding("LoopB", 1, TestData.MakeRecipe("YtoX", 100, "Y:10", "X:10")));

    private static Rational R(long n, long d = 1) => new(n, d);
    private static MachineNode Machine(string id, string building, string recipe, int count) => new(id, building, recipe, count, 0, 0);
    private static ManualNode Manual(string id, string inputs, string outputs) => new(id, id, Items(inputs), Items(outputs), 0, 0);

    // "Ore:48, Fuel:2.5" → 手入力の行
    private static ImmutableList<ManualItem> Items(string text) => text.Length == 0
        ? ImmutableList<ManualItem>.Empty
        : text.Split(',').Select(part => part.Trim().Split(':')).Select(p => new ManualItem(p[0], decimal.Parse(p[1], CultureInfo.InvariantCulture))).ToImmutableList();

    private static PlanLink Link(string from, string to, string product) => new(new PortRef(from, product), new PortRef(to, product));
    private static Plan PlanOf(PlanNode[] nodes, params PlanLink[] links) => new(nodes.ToImmutableList(), links.ToImmutableList());
    private static PortResult In(CalcResult result, string node, string product) => result.Nodes[node].Inputs.Single(p => p.ProductId == product);
    private static PortResult Out(CalcResult result, string node, string product) => result.Nodes[node].Outputs.Single(p => p.ProductId == product);

    // 見本と同じ形の計画: 鉱山（手入力）→ 炉 ×2 → 鋳型 ×4 → 作業台 ×3，炉の煙 → 排気口 ×1
    private static Plan SamplePlan() => PlanOf(
        [Manual("mine", "", "Ore:48"), Machine("s", "Smelter", "Smelt", 2), Machine("c", "Caster", "Cast", 4), Machine("b", "Bench", "Assemble", 3), Machine("v", "Vent", "VentFume", 1)],
        Link("mine", "s", "Ore"), Link("s", "c", "Melt"), Link("c", "b", "Plate"), Link("s", "v", "Fume"));

    // 線の流量
    [Fact]
    public void SamplePlan_LinkFlows()
    {
        var result = PlanCalculator.Calculate(SamplePlan(), Data);
        Assert.Equal(new LinkResult(R(48), false), result.Links[Link("mine", "s", "Ore")]);
        Assert.Equal(new LinkResult(R(36), false), result.Links[Link("s", "c", "Melt")]);
        Assert.Equal(new LinkResult(R(45), false), result.Links[Link("c", "b", "Plate")]);
        Assert.Equal(new LinkResult(R(24), true), result.Links[Link("s", "v", "Fume")]);
    }

    // 口ごとの余り・不足・外から・余力
    [Fact]
    public void SamplePlan_PortStates()
    {
        var result = PlanCalculator.Calculate(SamplePlan(), Data);
        Assert.Equal(new PortResult("Ore", PortDirection.Input, R(48), PortState.Balanced, R(48), R(0), null), In(result, "s", "Ore"));
        Assert.Equal(new PortResult("Fuel", PortDirection.Input, R(12), PortState.External, R(0), R(12), null), In(result, "s", "Fuel"));
        Assert.Equal(new PortResult("Melt", PortDirection.Output, R(36), PortState.Balanced, R(36), R(0), null), Out(result, "s", "Melt"));
        Assert.Equal(new PortResult("Dross", PortDirection.Output, R(12), PortState.Surplus, R(0), R(12), null), Out(result, "s", "Dross"));
        Assert.Equal(new PortResult("Melt", PortDirection.Input, R(48), PortState.Shortage, R(36), R(12), new MoreMachinesHint("s", "Smelter", 1)), In(result, "c", "Melt"));
        Assert.Equal(new PortResult("Plate", PortDirection.Output, R(48), PortState.Surplus, R(45), R(3), null), Out(result, "c", "Plate"));
        Assert.Equal(new PortResult("Part", PortDirection.Output, R(36), PortState.Surplus, R(0), R(36), null), Out(result, "b", "Part"));
        Assert.Equal(new PortResult("Fume", PortDirection.Input, R(45), PortState.Headroom, R(24), R(21), null), In(result, "v", "Fume"));
        Assert.Equal(new PortResult("Haze", PortDirection.Output, R(15), PortState.Surplus, R(0), R(15), null), Out(result, "v", "Haze"));     // 仮想の製品も「余り」
        Assert.Equal(new PortResult("Ore", PortDirection.Output, R(48), PortState.Balanced, R(48), R(0), null), Out(result, "mine", "Ore"));
    }

    // 収支と合計
    [Fact]
    public void SamplePlan_BalanceAndTotals()
    {
        var result = PlanCalculator.Calculate(SamplePlan(), Data);
        Assert.Equal([new ShortageRow("Melt", R(12), R(36), R(48))], result.Balance.Shortages);
        Assert.Equal([new ExternalRow("Ore", R(0), R(48)), new ExternalRow("Fuel", R(12), R(0))], result.Balance.External);
        Assert.Equal([new SurplusRow("Part", R(36)), new SurplusRow("Haze", R(15)), new SurplusRow("Dross", R(12)), new SurplusRow("Plate", R(3))], result.Balance.Surplus);
        Assert.Equal([new DisposalRow("Fume", R(24), R(21))], result.Balance.Disposal);
        Assert.Equal(new Totals(10, 32, R(340), R(0)), result.Totals);      // 機械 2+4+3+1．労働者 12+8+12+0．電力 160+180
    }

    // 箱と線の並び順を入れ替えても，同じ結果
    [Fact]
    public void Result_DoesNotDependOnOrder()
    {
        var plan = SamplePlan();
        var shuffled = new Plan(plan.Nodes.Reverse(), plan.Links.Reverse());
        var a = PlanCalculator.Calculate(plan, Data);
        var b = PlanCalculator.Calculate(shuffled, Data);
        foreach (var node in plan.Nodes)
        {
            Assert.Equal(a.Nodes[node.Id].Inputs, b.Nodes[node.Id].Inputs);
            Assert.Equal(a.Nodes[node.Id].Outputs, b.Nodes[node.Id].Outputs);
        }

        foreach (var link in plan.Links)
        {
            Assert.Equal(a.Links[link], b.Links[link]);
        }

        Assert.Equal(a.Balance.Surplus, b.Balance.Surplus);
        Assert.Equal(a.Totals, b.Totals);
    }

    // 台数を変えると，不足が減り，足りるようになり，出口の余りに変わる（炉 1 台 = 18，鋳型 4 台 = 48）
    [Theory]
    [InlineData(1, PortState.Shortage, 30, 0)]
    [InlineData(2, PortState.Shortage, 12, 0)]
    [InlineData(3, PortState.Balanced, 0, 6)]
    public void ChangingTheCount_ChangesShortageAndSurplus(int smelters, PortState expectedState, long expectedGap, long expectedSurplus)
    {
        var plan = PlanOf([Machine("s", "Smelter", "Smelt", smelters), Machine("c", "Caster", "Cast", 4)], Link("s", "c", "Melt"));
        var result = PlanCalculator.Calculate(plan, Data);
        Assert.Equal(expectedState, In(result, "c", "Melt").State);
        Assert.Equal(R(expectedGap), In(result, "c", "Melt").Gap);
        Assert.Equal(R(expectedSurplus), Out(result, "s", "Melt").Gap);
    }

    // 台数が大きくても，あふれない
    [Fact]
    public void LargeCount_DoesNotOverflow()
    {
        var result = PlanCalculator.Calculate(PlanOf([Machine("s", "Smelter", "Smelt", 2_000_000_000)]), Data);
        Assert.Equal(R(48_000_000_000), In(result, "s", "Ore").Quantity);
        Assert.Equal(new Totals(2_000_000_000, 12_000_000_000, R(0), R(0)), result.Totals);
    }

    // 「あと k 台」の境目: ちょうど割り切れる（54 − 18 = 36 → 2 台），少しだけ足りない（55 − 18 = 37 → 3 台）
    [Theory]
    [InlineData("Melt:54", 2)]
    [InlineData("Melt:55", 3)]
    public void Hint_RoundsUp(string demand, int expected)
    {
        var plan = PlanOf([Machine("s", "Smelter", "Smelt", 1), Manual("use", demand, "")], Link("s", "use", "Melt"));
        Assert.Equal(new MoreMachinesHint("s", "Smelter", expected), In(PlanCalculator.Calculate(plan, Data), "use", "Melt").Hint);
    }

    // 「あと k 台」を出さない場合: 出口を持つ箱が 2 つ，出口を持つ箱が手入力の箱
    [Fact]
    public void Hint_OnlyWhenTheNetHasExactlyOneMachineOutlet()
    {
        var two = PlanOf([Machine("s1", "Smelter", "Smelt", 1), Machine("s2", "Smelter", "Smelt", 1), Manual("use", "Melt:100", "")],
            Link("s1", "use", "Melt"), Link("s2", "use", "Melt"));
        var manual = PlanOf([Manual("src", "", "Melt:10"), Manual("use", "Melt:100", "")], Link("src", "use", "Melt"));

        var a = In(PlanCalculator.Calculate(two, Data), "use", "Melt");
        var b = In(PlanCalculator.Calculate(manual, Data), "use", "Melt");
        Assert.Equal(PortState.Shortage, a.State);
        Assert.Equal(R(64), a.Gap);
        Assert.Null(a.Hint);
        Assert.Equal(PortState.Shortage, b.State);
        Assert.Null(b.Hint);
    }

    // 不足の入口が 2 つある網では，両方に同じ文が付く（不足の合計で数える）
    [Fact]
    public void Hint_IsSharedByAllShortInletsOfTheNet()
    {
        var plan = PlanOf([Machine("s", "Smelter", "Smelt", 1), Manual("u1", "Melt:20", ""), Manual("u2", "Melt:20", "")],
            Link("s", "u1", "Melt"), Link("s", "u2", "Melt"));
        var result = PlanCalculator.Calculate(plan, Data);
        var hint = new MoreMachinesHint("s", "Smelter", 2);          // 不足の合計 22 ÷ 18 → 2 台
        Assert.Equal(hint, In(result, "u1", "Melt").Hint);
        Assert.Equal(hint, In(result, "u2", "Melt").Hint);
        Assert.Equal(R(9), In(result, "u1", "Melt").Delivered);
    }

    // つながっていない捨てる入口は，「外から」ではなく，全量が余力．収支の「外から要る」「捨てる」には出ない
    [Fact]
    public void UnconnectedDisposalInlet_IsHeadroom()
    {
        var result = PlanCalculator.Calculate(PlanOf([Machine("v", "Vent", "VentFume", 2)]), Data);
        Assert.Equal(new PortResult("Fume", PortDirection.Input, R(90), PortState.Headroom, R(0), R(90), null), In(result, "v", "Fume"));
        Assert.Empty(result.Balance.External);
        Assert.Empty(result.Balance.Disposal);
        Assert.Equal([new SurplusRow("Haze", R(30))], result.Balance.Surplus);
    }

    // 手入力の箱の出口は，足りない分だけを出す．使われなかった分は箱の「余り」になるが，収支の「余る・できる」には入らない
    [Fact]
    public void ManualOutlet_GivesOnlyWhatIsNeeded()
    {
        var plan = PlanOf([Manual("src", "", "Melt:60"), Machine("c", "Caster", "Cast", 4)], Link("src", "c", "Melt"));
        var result = PlanCalculator.Calculate(plan, Data);
        Assert.Equal(new PortResult("Melt", PortDirection.Output, R(60), PortState.Surplus, R(48), R(12), null), Out(result, "src", "Melt"));
        Assert.Equal([new ExternalRow("Melt", R(0), R(48))], result.Balance.External);
        Assert.Equal([new SurplusRow("Plate", R(48))], result.Balance.Surplus);
    }

    // 手入力の箱の入口も，つながっていなければ「外から」
    [Fact]
    public void ManualInlet_Unconnected_IsExternal()
    {
        var result = PlanCalculator.Calculate(PlanOf([Manual("town", "Part:2.5", "")]), Data);
        Assert.Equal(new PortResult("Part", PortDirection.Input, R(5, 2), PortState.External, R(0), R(5, 2), null), In(result, "town", "Part"));
        Assert.Equal([new ExternalRow("Part", R(5, 2), R(0))], result.Balance.External);
    }

    // 量が決まっていない出口は計算に入れない．そこからの線は流量なし．先の入口は「外から」
    [Fact]
    public void UnknownQuantityOutlet_IsLeftOut()
    {
        var plan = PlanOf([Machine("x", "Mixer", "Mix", 1), Manual("use", "Lump:5", "")], Link("x", "use", "Lump"));
        var result = PlanCalculator.Calculate(plan, Data);
        Assert.Equal(PortState.UnknownQuantity, Out(result, "x", "Lump").State);
        Assert.Equal(new LinkResult(null, false), result.Links[Link("x", "use", "Lump")]);
        Assert.Equal(PortState.External, In(result, "use", "Lump").State);
    }

    // データに無い箱は計算に入れない．そこへの線は流量なし．合計にも数えない
    [Fact]
    public void MissingNode_IsLeftOut()
    {
        var plan = PlanOf([Machine("s", "Smelter", "Smelt", 1), Machine("gone", "Nope", "Nope", 5), new UnknownNode("g", "group", "{}", 0, 0)],
            Link("s", "gone", "Melt"), Link("s", "g", "Dross"));
        var result = PlanCalculator.Calculate(plan, Data);
        Assert.Equal(NodeStatus.MissingInDataset, result.Nodes["gone"].Status);
        Assert.Equal(NodeStatus.UnknownKind, result.Nodes["g"].Status);
        Assert.Empty(result.Nodes["gone"].Inputs);
        Assert.Equal(new LinkResult(null, false), result.Links[Link("s", "gone", "Melt")]);
        Assert.Equal(new LinkResult(null, false), result.Links[Link("s", "g", "Dross")]);
        Assert.Equal(PortState.Surplus, Out(result, "s", "Melt").State);
        Assert.Equal(new Totals(1, 6, R(0), R(0)), result.Totals);
    }

    // レシピに無い口を指す線，先の箱が無い線は，落ちずに，その線だけを計算から外す
    [Fact]
    public void Calculate_LinkToPortNotInRecipe_IsIgnored()
    {
        var plan = PlanOf([Machine("s", "Smelter", "Smelt", 1), Machine("c", "Caster", "Cast", 1)],
            Link("s", "c", "Dross"),          // 鋳型に Dross の入口は無い
            Link("s", "c", "Nothing"),        // どちらにも無い製品
            Link("s", "nowhere", "Melt"),     // 先の箱が無い
            Link("s", "c", "Melt"));
        var result = PlanCalculator.Calculate(plan, Data);
        Assert.Equal(new LinkResult(null, false), result.Links[Link("s", "c", "Dross")]);
        Assert.Equal(new LinkResult(null, false), result.Links[Link("s", "c", "Nothing")]);
        Assert.Equal(new LinkResult(null, false), result.Links[Link("s", "nowhere", "Melt")]);
        Assert.Equal(new LinkResult(R(12), false), result.Links[Link("s", "c", "Melt")]);
        Assert.Equal(4, result.Links.Count);
    }

    // 輪になっている計画でも，計算が終わり，結果が決まる
    [Fact]
    public void Calculate_CycleBetweenTwoMachines_Terminates()
    {
        var plan = PlanOf([Machine("a", "LoopA", "XtoY", 1), Machine("b", "LoopB", "YtoX", 1)], Link("a", "b", "Y"), Link("b", "a", "X"));
        var result = PlanCalculator.Calculate(plan, Data);
        Assert.Equal(new LinkResult(R(60), false), result.Links[Link("a", "b", "Y")]);
        Assert.Equal(new LinkResult(R(60), false), result.Links[Link("b", "a", "X")]);
        Assert.All(result.Nodes.Values.SelectMany(n => n.Inputs.Concat(n.Outputs)), p => Assert.Equal(PortState.Balanced, p.State));
        Assert.Empty(result.Balance.Shortages);
        Assert.Empty(result.Balance.External);
        Assert.Empty(result.Balance.Surplus);
    }

    // 割り切れない流量でも，余りがちょうど 0 になる
    [Fact]
    public void NonDivisibleFlows_LeaveExactlyZero()
    {
        var plan = PlanOf([Manual("src", "", "Melt:100"), Manual("u1", "Melt:100", ""), Manual("u2", "Melt:100", ""), Manual("u3", "Melt:100", "")],
            Link("src", "u1", "Melt"), Link("src", "u2", "Melt"), Link("src", "u3", "Melt"));
        var result = PlanCalculator.Calculate(plan, Data);
        Assert.Equal(R(100, 3), result.Links[Link("src", "u1", "Melt")].Flow);
        Assert.Equal(new PortResult("Melt", PortDirection.Output, R(100), PortState.Balanced, R(100), R(0), null), Out(result, "src", "Melt"));
        Assert.Equal(R(200, 3), In(result, "u2", "Melt").Gap);
    }

    // 発電と isRate の量
    [Fact]
    public void Generator_TotalsAndRateQuantity()
    {
        var result = PlanCalculator.Calculate(PlanOf([Machine("d", "Dynamo", "Generate", 2)]), Data);
        Assert.Equal(R(1000), In(result, "d", "Torque").Quantity);
        Assert.Equal(new Totals(2, 2, R(0), R(900)), result.Totals);
    }

    // 空の計画
    [Fact]
    public void EmptyPlan_GivesEmptyResult()
    {
        var result = PlanCalculator.Calculate(Plan.Empty, Data);
        Assert.Empty(result.Nodes);
        Assert.Empty(result.Links);
        Assert.Empty(result.Balance.Shortages);
        Assert.Empty(result.Balance.External);
        Assert.Empty(result.Balance.Surplus);
        Assert.Empty(result.Balance.Disposal);
        Assert.Equal(new Totals(0, 0, R(0), R(0)), result.Totals);
    }

    // 箱 200・線 400 の計画でも，すぐに終わる（目安: 2 秒以内）
    [Fact]
    public void LargePlan_IsFastEnough()
    {
        // 出す箱 100 個（Smelter ×1）と，受ける箱 100 個（Caster ×1）．出す箱 i を，受ける箱 i, i+1, i+2, i+3（100 で折り返す）に Melt でつなぐ
        var nodes = new List<PlanNode>();
        var links = new List<PlanLink>();
        for (var i = 0; i < 100; i++)
        {
            nodes.Add(Machine($"s{i}", "Smelter", "Smelt", 1));
            nodes.Add(Machine($"c{i}", "Caster", "Cast", 1));
            for (var k = 0; k < 4; k++)
            {
                links.Add(Link($"s{i}", $"c{(i + k) % 100}", "Melt"));
            }
        }

        var watch = System.Diagnostics.Stopwatch.StartNew();
        var result = PlanCalculator.Calculate(new Plan(nodes.ToImmutableList(), links.ToImmutableList()), Data);
        watch.Stop();

        Assert.Equal(400, result.Links.Count);
        Assert.Empty(result.Balance.Shortages);          // 出す量 18 × 100 ≥ 要る量 12 × 100
        Assert.True(watch.ElapsedMilliseconds < 2000, $"{watch.ElapsedMilliseconds} ms かかった");
    }
}
```

- [ ] **Step 2: 落ちるのを見る** — Expected: コンパイルエラー（`PlanCalculator` が無い）．
- [ ] **Step 3: `CalcResult.cs` と `PlanCalculator.cs` を実装する**（上の決まりのとおり）．
- [ ] **Step 4: 通るのを見る** — Expected: 警告 0，失敗 0．
- [ ] **Step 5: コミット**

```powershell
git add src/YuukaDev.FactoryPlanner.Core/Calculation tests/YuukaDev.FactoryPlanner.Core.Tests
git commit -m "feat(core): 計画全体の計算（過不足・収支・合計）を追加"
```

---

### Task 9（重）: 元に戻す・やり直し

**Files:**
- Create: `src/YuukaDev.FactoryPlanner.Core/Plans/PlanHistory.cs`
- Test: `tests/YuukaDev.FactoryPlanner.Core.Tests/Plans/PlanHistoryTests.cs`

**Interfaces:**
- Consumes: `Plan`，`PlanEdits`，`PortRef`，`ManualItem`（Task 4）．
- Produces（名前空間 `YuukaDev.FactoryPlanner.Core.Plans`）:

```csharp
public sealed class PlanHistory
{
    public PlanHistory(Plan initial);
    public Plan Current { get; }
    public bool CanUndo { get; }
    public bool CanRedo { get; }
    public bool IsDirty { get; }               // Current が，最後に「保存した」と印を付けた計画と別のインスタンス
    public void Apply(Plan next);              // 1 回の操作として積む．やり直しの履歴は捨てる．next が Current と同じインスタンスなら何もしない
    public bool Undo();                        // 戻せなければ false（何も起きない）
    public bool Redo();
    public void MarkSaved();                   // いまの Current を「保存した」とする
    public void Reset(Plan plan);              // 新規・開く: 履歴を空にし，plan を「保存した」とする
    public event EventHandler? Changed;        // Current・CanUndo・CanRedo・IsDirty のどれかが変わったとき
}
```

決まり: 作った直後は `IsDirty` が偽（`initial` が「保存した」計画）．計画は変更できない値なので，履歴は計画のインスタンスの並びでよい（写しを作らない）．元に戻すと，前と同じインスタンスが `Current` になる．履歴の数に上限は付けない．`Apply` 1 回が，元に戻す 1 回ぶん（`PlanEdits` をいくつ重ねた計画でも，`Apply` を 1 回だけ呼べば，1 回で全部戻る．2 段目の「まとめて足す」は，これを使う）．

- [ ] **Step 1: テストを書く**

`Plans/PlanHistoryTests.cs`:

```csharp
namespace YuukaDev.FactoryPlanner.Core.Tests;

public class PlanHistoryTests
{
    private static PortRef Port(string node, string product) => new(node, product);

    private static Plan TwoNodes()
    {
        var plan = Plan.Empty;
        (plan, _) = PlanEdits.AddMachineNode(plan, "B1", "R1", 1, 0, 0);
        (plan, _) = PlanEdits.AddMachineNode(plan, "B2", "R2", 1, 100, 0);
        return plan;
    }

    // 作った直後は，戻せない・やり直せない・変更なし
    [Fact]
    public void New_HasNothingToUndo()
    {
        var history = new PlanHistory(Plan.Empty);
        Assert.Same(Plan.Empty, history.Current);
        Assert.False(history.CanUndo);
        Assert.False(history.CanRedo);
        Assert.False(history.IsDirty);
        Assert.False(history.Undo());
        Assert.False(history.Redo());
    }

    // 箱の追加・線の追加・台数・移動・手入力の箱の編集・線の削除・箱の削除を，順に戻して，順にやり直す
    [Fact]
    public void UndoAndRedo_WalkThroughEveryStep()
    {
        var steps = new List<Plan> { Plan.Empty };
        void Step(Plan next) => steps.Add(next);

        Step(PlanEdits.AddMachineNode(steps[^1], "B1", "R1", 1, 0, 0).Plan);                                             // 箱の追加
        Step(PlanEdits.AddManualNode(steps[^1], "外", [], [new ManualItem("P", 10m)], 0, 0).Plan);
        Step(PlanEdits.AddLink(steps[^1], Port("n2", "P"), Port("n1", "P")));                                            // 線の追加
        Step(PlanEdits.SetCount(steps[^1], "n1", 4));                                                                    // 台数
        Step(PlanEdits.MoveNodes(steps[^1], new Dictionary<string, (double, double)> { ["n1"] = (9, 9) }));              // 移動
        Step(PlanEdits.UpdateManualNode(steps[^1], "n2", "外 2", [], [new ManualItem("P", 20m)]));                       // 手入力の箱の編集
        Step(PlanEdits.RemoveLinks(steps[^1], [new PlanLink(Port("n2", "P"), Port("n1", "P"))]));                        // 線の削除
        Step(PlanEdits.RemoveNodes(steps[^1], ["n1"]));                                                                  // 箱の削除

        var history = new PlanHistory(steps[0]);
        foreach (var plan in steps.Skip(1))
        {
            history.Apply(plan);
        }

        for (var i = steps.Count - 2; i >= 0; i--)
        {
            Assert.True(history.Undo());
            Assert.Same(steps[i], history.Current);
        }

        Assert.False(history.CanUndo);
        for (var i = 1; i < steps.Count; i++)
        {
            Assert.True(history.Redo());
            Assert.Same(steps[i], history.Current);
        }

        Assert.False(history.CanRedo);
    }

    // 候補から足した箱と線は，1 回で戻る
    [Fact]
    public void AddProducerFor_IsOneUndoStep()
    {
        var start = TwoNodes();
        var history = new PlanHistory(start);
        history.Apply(PlanEdits.AddProducerFor(start, Port("n1", "A"), "B0", "R0", 2, -100, 0).Plan);
        Assert.Equal(3, history.Current.Nodes.Count);
        Assert.Single(history.Current.Links);

        Assert.True(history.Undo());
        Assert.Same(start, history.Current);
        Assert.False(history.CanUndo);
    }

    // 戻したあとに新しい操作をすると，やり直しは消える
    [Fact]
    public void Apply_AfterUndo_DropsRedo()
    {
        var a = TwoNodes();
        var b = PlanEdits.SetCount(a, "n1", 2);
        var c = PlanEdits.SetCount(a, "n1", 3);
        var history = new PlanHistory(a);
        history.Apply(b);
        history.Undo();
        Assert.True(history.CanRedo);

        history.Apply(c);
        Assert.False(history.CanRedo);
        Assert.Same(c, history.Current);
        Assert.True(history.Undo());
        Assert.Same(a, history.Current);
    }

    // 同じインスタンスを渡しても，履歴は増えない
    [Fact]
    public void Apply_SameInstance_DoesNothing()
    {
        var plan = TwoNodes();
        var history = new PlanHistory(plan);
        var raised = 0;
        history.Changed += (_, _) => raised++;
        history.Apply(plan);
        Assert.False(history.CanUndo);
        Assert.Equal(0, raised);
    }

    // 保存した所からずれると「変更あり」．戻して同じ所に帰ると「変更なし」
    [Fact]
    public void IsDirty_FollowsTheSavedSnapshot()
    {
        var a = TwoNodes();
        var b = PlanEdits.SetCount(a, "n1", 2);
        var history = new PlanHistory(a);
        history.Apply(b);
        Assert.True(history.IsDirty);

        history.MarkSaved();
        Assert.False(history.IsDirty);
        history.Undo();
        Assert.True(history.IsDirty);
        history.Redo();
        Assert.False(history.IsDirty);
    }

    // 新規・開く: 履歴が空になり，変更なしになる
    [Fact]
    public void Reset_ClearsHistory()
    {
        var history = new PlanHistory(Plan.Empty);
        history.Apply(TwoNodes());
        var opened = PlanEdits.SetCount(TwoNodes(), "n1", 7);

        history.Reset(opened);
        Assert.Same(opened, history.Current);
        Assert.False(history.CanUndo);
        Assert.False(history.CanRedo);
        Assert.False(history.IsDirty);
    }

    // 変わったときにだけ，Changed が上がる
    [Fact]
    public void Changed_IsRaisedOnEveryChange()
    {
        var history = new PlanHistory(Plan.Empty);
        var raised = 0;
        history.Changed += (_, _) => raised++;

        history.Apply(TwoNodes());        // 1
        history.Undo();                   // 2
        history.Redo();                   // 3
        history.MarkSaved();              // 4
        history.Reset(Plan.Empty);        // 5
        Assert.Equal(5, raised);

        Assert.False(history.Undo());     // 戻せないときは上がらない
        Assert.Equal(5, raised);
    }
}
```

- [ ] **Step 2: 落ちるのを見る** — Expected: コンパイルエラー（`PlanHistory` が無い）．
- [ ] **Step 3: `PlanHistory.cs` を実装する**．
- [ ] **Step 4: 通るのを見る** — Expected: 警告 0，失敗 0．
- [ ] **Step 5: コミット**

```powershell
git add src/YuukaDev.FactoryPlanner.Core/Plans tests/YuukaDev.FactoryPlanner.Core.Tests
git commit -m "feat(core): 元に戻す・やり直しを追加"
```

---

### Task 10（重）: 候補と台数

**Files:**
- Create: `src/YuukaDev.FactoryPlanner.Core/Candidates/RecipeCandidates.cs`，`Candidates/MachineCount.cs`
- Test: `tests/YuukaDev.FactoryPlanner.Core.Tests/Candidates/RecipeCandidatesTests.cs`，`Candidates/MachineCountTests.cs`

**Interfaces:**
- Consumes: `Dataset`，`Building`，`Recipe`（Task 3），`PortLookup.TicksPerMonth`（Task 6），`Rational`（Task 1），`TestData`（Task 6）．
- Produces（名前空間 `YuukaDev.FactoryPlanner.Core.Candidates`）:

```csharp
// PerMachine = 対象の製品の，1 台・月あたりの量
public sealed record RecipeCandidate(Building Building, Recipe Recipe, Rational PerMachine);

public static class RecipeCandidates
{
    public static ImmutableArray<RecipeCandidate> Producers(Dataset dataset, string productId, bool unlockedOnly);   // その製品を作るレシピ
    public static ImmutableArray<RecipeCandidate> Consumers(Dataset dataset, string productId, bool unlockedOnly);   // その製品を使うレシピ（捨てるレシピも入る）
}

public static class MachineCount
{
    // needed を満たす最小の台数．needed が 0 以下，perMachine が null か 0 以下なら 1．int に収まらないときは int.MaxValue
    public static int MinimumFor(Rational needed, Rational? perMachine);
    // 「手入力の箱で入れる」で足す量．小数で正確に書けるならその値，書けなければ小数第 1 位に切り上げた値．0 以下なら 0
    public static decimal ManualAmountFor(Rational needed);
}
```

決まり:
- 候補の順は，データセットの中の順（建物の順，その中でレシピの順）．
- `unlockedOnly` が真のとき，建物の `IsUnlocked` が false のもの，レシピの `IsUnlocked` が false のものを外す（null = 不明は，外さない）．
- 対象の製品の量が決まっていない（null）レシピは，候補に入れない（線をつなげないため）．
- 同じ側に対象の製品が 2 回出るレシピは，量を足して数える．`PerMachine` の出し方は Task 6 の `Describe` と同じ（`IsRate` なら量そのまま）．

- [ ] **Step 1: テストを書く**

`Candidates/RecipeCandidatesTests.cs`:

```csharp
namespace YuukaDev.FactoryPlanner.Core.Tests;

public class RecipeCandidatesTests
{
    private static readonly Dataset Data = TestData.MakeDataset(
        TestData.MakeBuilding("Smelter", 6,
            TestData.MakeRecipe("Smelt", 300, "Ore:12", "Melt:9, Fume:6"),
            TestData.MakeRecipe("SmeltRich", 200, "Ore:9", "Melt:10", unlocked: false),
            TestData.MakeRecipe("SmeltMaybe", 600, "Ore:1", "Melt:1", unlocked: null)),
        TestData.MakeBuilding("Vent", 0, TestData.MakeRecipe("VentFume", 200, "Fume:15", "Haze:5", disposal: true)),
        TestData.MakeBuilding("Mixer", 2, TestData.MakeRecipe("Mix", 240, "Water:10", "Melt:?, Gel:6")),
        TestData.MakeBuilding("Turbine", 1, TestData.MakeRecipe("Spin", 100, "Steam:4", "Torque:500!")),
        TestData.MakeBuilding("Lab", 5, TestData.MakeRecipe("Refine", 600, "Melt:2", "Gel:1")) with { IsUnlocked = false });

    private static Rational R(long n, long d = 1) => new(n, d);
    private static string[] Ids(ImmutableArray<RecipeCandidate> candidates) => candidates.Select(c => $"{c.Building.Id}/{c.Recipe.Id}").ToArray();

    // 作るレシピ: 解放済みだけ．不明（null）は残す．量が決まっていないものは入れない
    [Fact]
    public void Producers_UnlockedOnly()
    {
        var found = RecipeCandidates.Producers(Data, "Melt", unlockedOnly: true);
        Assert.Equal(["Smelter/Smelt", "Smelter/SmeltMaybe"], Ids(found));
        Assert.Equal(R(18), found[0].PerMachine);
        Assert.Equal(R(1), found[1].PerMachine);
    }

    // 解放済みに絞らないとき
    [Fact]
    public void Producers_All()
    {
        var found = RecipeCandidates.Producers(Data, "Melt", unlockedOnly: false);
        Assert.Equal(["Smelter/Smelt", "Smelter/SmeltRich", "Smelter/SmeltMaybe"], Ids(found));
        Assert.Equal(R(30), found[1].PerMachine);
    }

    // 使うレシピ: 捨てるレシピも入る．解放されていない建物のレシピは，絞ると外れる
    [Fact]
    public void Consumers()
    {
        Assert.Equal(["Vent/VentFume"], Ids(RecipeCandidates.Consumers(Data, "Fume", unlockedOnly: true)));
        Assert.Equal(R(45), RecipeCandidates.Consumers(Data, "Fume", unlockedOnly: true)[0].PerMachine);
        Assert.Empty(RecipeCandidates.Consumers(Data, "Melt", unlockedOnly: true));
        Assert.Equal(["Lab/Refine"], Ids(RecipeCandidates.Consumers(Data, "Melt", unlockedOnly: false)));
    }

    // isRate の量は，そのまま
    [Fact]
    public void Producers_RateItem() => Assert.Equal(R(500), RecipeCandidates.Producers(Data, "Torque", unlockedOnly: true)[0].PerMachine);

    // 無い製品
    [Fact]
    public void UnknownProduct_HasNoCandidates()
    {
        Assert.Empty(RecipeCandidates.Producers(Data, "Nope", unlockedOnly: false));
        Assert.Empty(RecipeCandidates.Consumers(Data, "Nope", unlockedOnly: false));
    }
}
```

`Candidates/MachineCountTests.cs`:

```csharp
namespace YuukaDev.FactoryPlanner.Core.Tests;

public class MachineCountTests
{
    private static Rational R(long n, long d = 1) => new(n, d);

    // 必要量を満たす最小の台数
    [Theory]
    [InlineData(12, 1, 18, 1, 1)]
    [InlineData(36, 1, 18, 1, 2)]       // ちょうど
    [InlineData(37, 1, 18, 1, 3)]       // 少しだけ超える
    [InlineData(1, 3, 18, 1, 1)]
    [InlineData(100, 3, 30, 7, 8)]      // 33.33… ÷ 4.28… = 7.77… → 8
    [InlineData(0, 1, 18, 1, 1)]        // 足りない量が無ければ 1
    [InlineData(-5, 1, 18, 1, 1)]
    [InlineData(10, 1, 0, 1, 1)]        // 1 台の量が 0 なら 1
    public void MinimumFor_RoundsUp(long needN, long needD, long perN, long perD, int expected) =>
        Assert.Equal(expected, MachineCount.MinimumFor(R(needN, needD), R(perN, perD)));

    // 1 台の量が分からないとき，台数が大きすぎるとき
    [Fact]
    public void MinimumFor_EdgeCases()
    {
        Assert.Equal(1, MachineCount.MinimumFor(R(10), null));
        Assert.Equal(int.MaxValue, MachineCount.MinimumFor(R(long.MaxValue), R(1, 1000)));
    }

    // 手入力の箱の量: 小数で正確に書けるならそのまま，書けなければ小数第 1 位に切り上げ
    [Theory]
    [InlineData(12, 1, "12")]
    [InlineData(25, 2, "12.5")]
    [InlineData(1, 8, "0.125")]
    [InlineData(100, 3, "33.4")]
    [InlineData(30, 7, "4.3")]
    [InlineData(0, 1, "0")]
    [InlineData(-3, 1, "0")]
    public void ManualAmountFor_IsExactOrRoundedUp(long n, long d, string expected) =>
        Assert.Equal(decimal.Parse(expected, CultureInfo.InvariantCulture), MachineCount.ManualAmountFor(R(n, d)));
}
```

`GlobalUsings.cs` に `YuukaDev.FactoryPlanner.Core.Candidates` を足す．

- [ ] **Step 2: 落ちるのを見る** — Expected: コンパイルエラー（`RecipeCandidates` が無い）．
- [ ] **Step 3: `RecipeCandidates.cs` と `MachineCount.cs` を実装する**．
- [ ] **Step 4: 通るのを見る** — Expected: 警告 0，失敗 0．
- [ ] **Step 5: 行のカバレッジを見る**

Run: `dotnet test --project tests/YuukaDev.FactoryPlanner.Core.Tests --coverlet --coverlet-include "[YuukaDev.FactoryPlanner.Core]*" --coverlet-threshold 80 --coverlet-threshold-type line`
Expected: 終了コード 0（Core の行のカバレッジが 80% 以上）．届かなければ，踏んでいない分岐のテストを足す．

- [ ] **Step 6: コミット**

```powershell
git add src/YuukaDev.FactoryPlanner.Core/Candidates tests/YuukaDev.FactoryPlanner.Core.Tests
git commit -m "feat(core): レシピの候補と台数の計算を追加"
```

---

## 実行のしかた（進める側のメモ）

- 任せる単位: [Task 1] → [Task 2・3] → [Task 4・5] → **レビュー 1**（土台: 数・データセット・計画のモデルとファイル）→ [Task 6・7] → [Task 8] → [Task 9・10] → **最後のレビュー**（ブランチ全体）．同じチェックアウトで，1 体ずつ．
- 作業ブランチは `feature/1-foundation`（`dev` から切ってある）．
- 手で確かめるものは，この計画には無い（画面も MOD も無いため）．

## この計画が受け持つ，設計書の項目

| 設計書 | Task |
|---|---|
| 「データセット」の形式・決まり（読む側），「形式の定義は 1 か所に持つ」，書き手 → 読み手のテスト | 2，3 |
| 「見本のデータ」 | 3 |
| 「データの切り替え」のうち，一覧（名前・MOD の数・日時）と，版が合わない理由 | 3 |
| 「言語」のうち，名前が無いときの代わり | 3 |
| 「画面」のうち，数字の出し方 | 1 |
| 「計算」1（箱の量） | 6 |
| 「計算」2・3（網，流し方） | 7，8 |
| 「計算」4〜8（余りと不足，あと k 台，収支，合計，計算に入れないもの），速さ | 8 |
| 「計画ファイル」（保存していない変更を聞く所は B） | 5 |
| 「元に戻す・やり直しの対象」 | 9 |
| 「構成」の，2 段目と共有する 3 つ（候補，最小の台数，箱と線をまとめて足す） | 4（まとめて足す），10 |

B に回すもの: 画面の全部，検索，「解放済みだけ」の絞り込みの画面側，言語の切り替え，設定とログ，データセットの読み直し，配り方，README．
C に回すもの: 書き出し MOD，入れる・外す道具，実機での確かめ．

## 次の計画への申し送り（実装とレビューで分かったこと）

### 画面（計画 B）

- 線を足す前に，`PortLookup.CheckLink` で確かめる（`PlanEdits.CanAddLink` は，データを見ない．知らない kind の箱への線も許す）．
- 変化の有無は，参照で見る．`Plan`・`ManualNode`・`NodePorts`・`NodeResult`・`CalcResult`・`DatasetEntry` の `==` は，中のリストや例外を参照で比べるので，中身の比較には使えない．
- `PlanHistory.Changed` は，何も変わらない操作では出ない．画面の最初の表示を `Changed` に頼らない．`IsDirty` は `Plan` だけを見る（データの名前 `DatasetGameName` と，表示位置 `View` の変化は入らない）．
- データに無い箱，知らない kind の箱，レシピから消えた製品には，口が無い（`Describe` は空を返す）．線は計画に残るので，画面は `plan.Links` の `PortRef` から，仮の丸を作る．
- 点線（捨てる入口への線）は，`LinkResult.IsToDisposal` ではなく，行き先の口の `IsDisposal`（`PortLookup.Describe`）で決める（計算に入れない線は，`IsToDisposal` が偽になるため）．
- 捨てる入口には，「手入力の箱で入れる」の候補を出さない（手入力の出口から捨てる入口へは流れないので，流量 0 の線になるだけ．その網の「あと k 台」も消える）．
- 余り・不足の印は，丸めた数字ではなく，Core が返す口の状態（`PortState`）で決める（0.05 未満の余りや不足は，数字が「0.0」になる）．
- 左の一覧の「1 台・月あたりの量」は，`PortLookup.RecipePorts(レシピ, 向き, 1)` で出す．「解放済みだけ」の条件は，`RecipeCandidates` の中にしか無い．画面に写さず，Core に関数を出して使う．
- 例外: `PlanFile.Load`／`Save` は，I/O の例外（`IOException`，`UnauthorizedAccessException`）をそのまま投げる（`PlanFileException` は，中身の問題だけ）．`Save` は，保存先を別のプログラムが開いている間は失敗する（元のファイルは残る）．失敗を出して，やり直せるようにする．`DatasetCatalog.List` は，置き場所の列挙の失敗（権限など）を捕まえない．一覧を出す所で受ける．
- ログ: データセットの読み込みの失敗は，`DatasetException`（一覧では `DatasetEntry.Error`）の説明と `InnerException` を残す．
- アイコンの画像は，ファイルをつかんだままにしない読み方にする（MOD が置き換えられるように）．
- 座標と倍率は，有限の数だけを渡す（NaN や無限大は，保存で 0・1 に書き換わる）．
- 計画ファイルの知らない項目は，保存で消える．項目を足すときは，`formatVersion` を上げる．
- 速さ: 線 400 本の 1 つの網で 14〜37 ms（流量の分母は最大 498 桁）．計算は編集のたびに走るので，大きな計画で遅ければ，ここを見る．
- Nodify 7.3.0 は，.NET 11 で動くことを確かめてある．
- `Rational.ToDecimalRounded` は，いまはテストからしか呼ばれていない．画面でも使わなければ，消す．

### MOD（計画 C）

- プロジェクトは net48．`DatasetFormat` のソースをリンクして使う（`LangVersion latest` と `Nullable enable` が要る．リポジトリの `Directory.Build.props` で足りるかを，本物のプロジェクトで確かめる）．
- `dataset.json` の置き換えは，`File.Replace`（初回だけ `File.Move`）．`File.Move` での上書きは，アプリが読んでいる間は失敗する．失敗しても，ゲームを止めない．
- `exportedAtUtc` は，ISO 8601 で書く（読めない形は，黙って「不明」になる）．
- 労働者と電力（消費・発電）は，必ず書く（無いと，合計では 0 として数えられる）．
