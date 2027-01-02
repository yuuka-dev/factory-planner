using System;
using System.Collections.Generic;

namespace YuukaDev.FactoryPlanner.Export;

/// <summary>ゲームの中で囲った範囲の建物の，箱と線にするうえでの区別．</summary>
public enum RawEntityKind
{
    /// <summary>レシピを割り当てる機械．</summary>
    Machine,

    /// <summary>通すだけの建物（コンベア，パイプ，分岐，ソーター，リフト，倉庫）．</summary>
    Connector,

    /// <summary>それ以外の建物．</summary>
    Other,
}

/// <summary>口がつながっている向き．</summary>
public enum RawPortRole
{
    /// <summary>つながっていない．</summary>
    None,

    /// <summary>入口としてつながっている．</summary>
    Input,

    /// <summary>出口としてつながっている．</summary>
    Output,
}

/// <summary>建物の口の 1 つ．</summary>
public sealed class RawSelectionPort
{
    /// <summary>向き．</summary>
    public RawPortRole Role { get; set; }

    /// <summary>つながった先の建物の番号（<see cref="RawSelectionEntity.Id"/>）．無ければ -1．</summary>
    public int ConnectedEntityId { get; set; } = -1;

    /// <summary>この口を通れる製品の ID．分からなければ null（どの製品も通れる）．</summary>
    public List<string>? AllowedProductIds { get; set; }
}

/// <summary>建物の 1 つ．</summary>
public sealed class RawSelectionEntity
{
    /// <summary>建物の番号（ゲームの中の，建物ごとの番号）．</summary>
    public int Id { get; set; }

    /// <summary>区別．</summary>
    public RawEntityKind Kind { get; set; }

    /// <summary>建物の種類の ID（<c>dataset.json</c> の建物の ID）．</summary>
    public string ProtoId { get; set; } = "";

    /// <summary>占めるタイルが，囲った四角に入っているか．たどりのためだけに読んだ建物は偽．</summary>
    public bool InArea { get; set; }

    /// <summary>割り当てたレシピの ID（機械のとき）．</summary>
    public List<string> RecipeIds { get; } = new();

    /// <summary>口．</summary>
    public List<RawSelectionPort> Ports { get; } = new();
}

/// <summary>レシピの入出力の製品（量は，線をたどるのに要らない）．</summary>
public sealed class RawSelectionRecipe
{
    /// <summary>入力の製品の ID．</summary>
    public List<string> InputProductIds { get; } = new();

    /// <summary>出力の製品の ID．</summary>
    public List<string> OutputProductIds { get; } = new();
}

/// <summary>
/// ゲームから読んだままの，囲った範囲の建物と口．ゲームの型には依存しない．
/// 箱と線にするのは <see cref="FactoryImportAssembler"/>．
/// </summary>
public sealed class RawSelection
{
    /// <summary>建物．囲った四角の外の建物も，線をたどるのに要るものは入れる．</summary>
    public List<RawSelectionEntity> Entities { get; } = new();

    /// <summary>レシピの ID → 入出力の製品．</summary>
    public Dictionary<string, RawSelectionRecipe> Recipes { get; } = new(StringComparer.Ordinal);

    /// <summary>上限に当たって，読むのを途中でやめたか．</summary>
    public bool Truncated { get; set; }
}
