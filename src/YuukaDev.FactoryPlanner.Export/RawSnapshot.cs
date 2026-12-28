using System.Collections.Generic;

namespace YuukaDev.FactoryPlanner.Export;

/// <summary>
/// ゲームから読んだままの値の入れ物．ゲームの型には依存しない．
/// MOD がゲームのスレッドで詰め，<see cref="DatasetAssembler"/> が <c>dataset.json</c> の形に組み立てる．
/// </summary>
public sealed class RawSnapshot
{
    /// <summary>ゲームの名前（セーブのフォルダの名前になるもの）．取れなければ空．</summary>
    public string GameName { get; set; } = "";

    /// <summary>ゲームの版．取れなければ空．</summary>
    public string GameVersion { get; set; } = "";

    /// <summary>いまの表示言語のコード（例 <c>ja-JP</c>）．取れなければ空．</summary>
    public string Language { get; set; } = "";

    /// <summary>そのゲームで有効な MOD（本体と DLC を含む）．</summary>
    public List<RawMod> Mods { get; } = new();

    /// <summary>読んだレシピの入出力に出てきた製品．順は問わない．</summary>
    public List<RawProduct> Products { get; } = new();

    /// <summary>読んだ建物．順は問わない．</summary>
    public List<RawBuilding> Buildings { get; } = new();

    /// <summary>集落のデータ．読めなければ null．</summary>
    public RawSettlement? Settlement { get; set; }

    /// <summary>農場・作物・肥料・畜産のデータ．読めなければ null．</summary>
    public RawFarming? Farming { get; set; }

    /// <summary>読み取りで分かったこと（読めなかった項目など）．報告のファイルに 1 行ずつ書く．</summary>
    public List<string> Notes { get; } = new();
}

/// <summary>有効な MOD の 1 つ．</summary>
public sealed class RawMod
{
    /// <summary>MOD の ID．</summary>
    public string Id { get; set; } = "";

    /// <summary>MOD の表示名．</summary>
    public string DisplayName { get; set; } = "";

    /// <summary>MOD の版．</summary>
    public string Version { get; set; } = "";

    /// <summary>本体・DLC・そのほかの MOD の区別（<c>DatasetFields</c> の <c>ModKind…</c>）．分からなければ空．</summary>
    public string Kind { get; set; } = "";
}

/// <summary>製品の 1 つ．</summary>
public sealed class RawProduct
{
    /// <summary>製品の ID．</summary>
    public string Id { get; set; } = "";

    /// <summary>製品の種類（<c>DatasetFields</c> の <c>ProductKind…</c>）．分からなければ空．</summary>
    public string Kind { get; set; } = "";

    /// <summary>この製品を定義している MOD の ID．分からなければ空．</summary>
    public string ModId { get; set; } = "";

    /// <summary>ゲームの中の，アイコンの絵の場所．無ければ null か空．</summary>
    public string? IconPath { get; set; }

    /// <summary>いまの表示言語の名前．</summary>
    public string Name { get; set; } = "";

    /// <summary>英語の名前．取れなければ null か空．</summary>
    public string? EnglishName { get; set; }

    /// <summary>電力を表す製品か．真なら，製品としては書き出さず，レシピの消費と発電の kW に回す．</summary>
    public bool IsElectricity { get; set; }
}

/// <summary>建物の 1 つ．</summary>
public sealed class RawBuilding
{
    /// <summary>建物の ID．</summary>
    public string Id { get; set; } = "";

    /// <summary>この建物を定義している MOD の ID．分からなければ空．</summary>
    public string ModId { get; set; } = "";

    /// <summary>ゲームの中の，アイコンの絵の場所．無ければ null か空．</summary>
    public string? IconPath { get; set; }

    /// <summary>解放済みで，使える状態か．</summary>
    public bool IsUnlocked { get; set; }

    /// <summary>1 台あたりの労働者の数．</summary>
    public int Workers { get; set; }

    /// <summary>1 台を建てるのに要る資材（<see cref="RawItem.IsRate"/> は見ない）．読めなかったときは null．空ならただで建つ．</summary>
    public List<RawItem>? BuildCost { get; set; }

    /// <summary>いまの表示言語の名前．</summary>
    public string Name { get; set; } = "";

    /// <summary>英語の名前．取れなければ null か空．</summary>
    public string? EnglishName { get; set; }

    /// <summary>この建物で使えるレシピ．順は，ゲームが持っている順．</summary>
    public List<RawRecipe> Recipes { get; } = new();
}

/// <summary>ある建物で使えるレシピの 1 つ．</summary>
public sealed class RawRecipe
{
    /// <summary>レシピの ID．空のことや，同じ建物の中で重なることがある（組み立てるときに直す）．</summary>
    public string Id { get; set; } = "";

    /// <summary>いまの表示言語の名前．名前の無いレシピが多いので，空のことが多い．</summary>
    public string Name { get; set; } = "";

    /// <summary>英語の名前．取れなければ null か空．</summary>
    public string? EnglishName { get; set; }

    /// <summary>解放済みか．</summary>
    public bool IsUnlocked { get; set; }

    /// <summary>1 回にかかる時間（ティック）．0 以下のことがある（組み立てるときに直すか，飛ばす）．</summary>
    public int DurationTicks { get; set; }

    /// <summary>出力を捨てる理由（ゲームの列挙の名前）．分からなければ空．</summary>
    public string DestroyReason { get; set; } = "";

    /// <summary>このレシピで動かすときの電力の消費（kW）．入力に電力の製品があれば，組み立てるときにその量が足される．</summary>
    public int ElectricityKw { get; set; }

    /// <summary>入力．</summary>
    public List<RawItem> Inputs { get; } = new();

    /// <summary>出力．</summary>
    public List<RawItem> Outputs { get; } = new();
}

/// <summary>レシピの入出力か，建設の資材の 1 つ．</summary>
public sealed class RawItem
{
    /// <summary>製品の ID．</summary>
    public string ProductId { get; set; } = "";

    /// <summary>量．出力の 0 は「実行するときに決まる」の意味．</summary>
    public long Quantity { get; set; }

    /// <summary>月あたりに直さない量か（真なら，所要時間で割らずに，そのまま台数を掛けて使う）．</summary>
    public bool IsRate { get; set; }
}
