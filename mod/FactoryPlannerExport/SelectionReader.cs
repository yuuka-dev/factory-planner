using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Mafi;
using Mafi.Collections.ImmutableCollections;
using Mafi.Collections.ReadonlyCollections;
using Mafi.Core.Buildings.Storages;
using Mafi.Core.Entities;
using Mafi.Core.Entities.Static;
using Mafi.Core.Entities.Static.Layout;
using Mafi.Core.Factory.Lifts;
using Mafi.Core.Factory.Machines;
using Mafi.Core.Factory.Recipes;
using Mafi.Core.Factory.Sorters;
using Mafi.Core.Factory.Transports;
using Mafi.Core.Factory.Zippers;
using Mafi.Core.Ports;
using Mafi.Core.Ports.Io;
using Mafi.Core.Products;
using YuukaDev.FactoryPlanner.Export;

namespace YuukaDev.FactoryPlanner.ExportMod;

/// <summary>
/// 囲った四角の中の建物と口を，ゲームの型に依存しない <see cref="RawSelection"/> に写す．
/// メインスレッドの，シミュレーションが止まっている間（ふつうは同期の段．来なければ入力の段）に呼ぶ．
/// 読むだけで，ゲームの状態は変えない．
/// </summary>
/// <remarks>
/// 本体の型に触る処理は，<see cref="GameReader"/> と同じく，別のメソッドに分けてインライン展開を止めてある．
/// 建物 1 つの失敗は数えて飛ばす（残りの建物は読む）．
/// </remarks>
internal sealed class SelectionReader
{
    // 読む建物の上限
    private const int MaxEntities = 50000;

    private readonly DependencyResolver _resolver;

    private Exception? _firstFailure;
    private bool _tilesFailed;
    private bool _portMappingFailed;
    private int _connectedPorts;
    private int _portsWithoutDirection;
    private int _portsWithBothDirections;
    private int _filteredOutputPorts;
    private int _closedOutputPorts;
    private int _unfilteredOutputPorts;

    public SelectionReader(DependencyResolver resolver) => _resolver = resolver;

    /// <summary>直前の読み取りで，読めずに飛ばした建物の数．</summary>
    public int Failures { get; private set; }

    /// <summary>
    /// 四角（タイルの座標．両端を含む）に 1 つでも入っている口を持つ建物と，四角の外の通すだけの建物を読む．
    /// </summary>
    public RawSelection Read(int minX, int minY, int maxX, int maxY)
    {
        Reset();
        var area = new SelectionArea(minX, minY, maxX, maxY);
        var inside = new List<IEntityWithPorts>();
        var outside = new List<IEntityWithPorts>();
        Collect(area, inside, outside);

        List<IEntityWithPorts> picked = ImportSelectionRules.TakeUpTo(inside, outside, MaxEntities, out bool truncated);
        var selection = new RawSelection { Truncated = truncated };
        int machines = 0;
        int connectors = 0;
        int others = 0;
        for (int i = 0; i < picked.Count; i++)
        {
            try
            {
                RawSelectionEntity? raw = ReadEntity(picked[i], i < inside.Count, selection);
                if (raw == null)
                {
                    continue;
                }

                selection.Entities.Add(raw);
                if (raw.Kind == RawEntityKind.Machine)
                {
                    machines++;
                }
                else if (raw.Kind == RawEntityKind.Connector)
                {
                    connectors++;
                }
                else
                {
                    others++;
                }
            }
            catch (Exception ex)
            {
                Fail(ex);
            }
        }

        Log.Info($"FactoryPlannerExport: 建物を読みました（機械 {machines}・通すだけ {connectors}・ほか {others}．"
            + $"四角の中 {inside.Count}・外の通すだけ {outside.Count}" + (truncated ? "．上限で打ち切りました" : "") + "）");
        Log.Info($"FactoryPlannerExport: 口を読みました（つながった口 {_connectedPorts}・向きが分からない {_portsWithoutDirection}・"
            + $"入口と出口の両方 {_portsWithBothDirections}．機械の出口: 製品で絞った {_filteredOutputPorts}"
            + $"（うち出る製品なし {_closedOutputPorts}）・絞れない {_unfilteredOutputPorts}）");
        if (_firstFailure != null)
        {
            Log.Exception(_firstFailure, $"FactoryPlannerExport: 読めずに飛ばした建物が {Failures} 件あります（最初の 1 件の例外）．");
        }

        return selection;
    }

    private void Reset()
    {
        Failures = 0;
        _firstFailure = null;
        _tilesFailed = false;
        _portMappingFailed = false;
        _connectedPorts = 0;
        _portsWithoutDirection = 0;
        _portsWithBothDirections = 0;
        _filteredOutputPorts = 0;
        _closedOutputPorts = 0;
        _unfilteredOutputPorts = 0;
    }

    private void Fail(Exception exception)
    {
        Failures++;
        _firstFailure ??= exception;
    }

    // ゲームの全部の建物から，四角の中の口を持つ建物と，四角の外の通すだけの建物を集める
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void Collect(SelectionArea area, List<IEntityWithPorts> inside, List<IEntityWithPorts> outside)
    {
        IIndexable<IEntity> all = _resolver.Resolve<IEntitiesManager>().Entities;

        // 列挙子は使わない（読んでいる間に建物が増減しても，例外にならないように）
        for (int i = 0; i < all.Count; i++)
        {
            try
            {
                Sort(all[i], area, inside, outside);
            }
            catch (Exception ex)
            {
                Fail(ex);
            }
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void Sort(IEntity entity, SelectionArea area, List<IEntityWithPorts> inside, List<IEntityWithPorts> outside)
    {
        if (entity is not IEntityWithPorts withPorts || entity.IsDestroyed)
        {
            return;
        }

        if (IsInArea(withPorts, area))
        {
            inside.Add(withPorts);
        }
        else if (KindOf(withPorts) == RawEntityKind.Connector)
        {
            outside.Add(withPorts);
        }
    }

    // 占めるタイルが 1 つでも四角に入っているか．占めるタイルを読めなければ，中心のタイルで決める
    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool IsInArea(IStaticEntity entity, SelectionArea area)
    {
        Tile2i center = entity.CenterTile.Xy;
        if (!_tilesFailed)
        {
            try
            {
                return HasTileInArea(entity, center, area);
            }
            catch (Exception ex)
            {
                _tilesFailed = true;
                Log.Exception(ex, "FactoryPlannerExport: 占めるタイルを読めません．建物の中心のタイルで，四角の中かを決めます．");
            }
        }

        return area.Contains(center.X, center.Y);
    }

    // 占めるタイルは，中心のタイルからの相対の位置
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool HasTileInArea(IStaticEntity entity, Tile2i center, SelectionArea area)
    {
        ImmutableArray<OccupiedTileRelative> tiles = entity.OccupiedTiles;
        if (!tiles.IsValid || tiles.Length == 0)
        {
            return area.Contains(center.X, center.Y);
        }

        for (int i = 0; i < tiles.Length; i++)
        {
            RelTile2i offset = tiles[i].RelCoord;
            if (area.Contains(center.X + offset.X, center.Y + offset.Y))
            {
                return true;
            }
        }

        return false;
    }

    // 機械／通すだけ（コンベア・パイプ，分岐，小さい分岐，ソーター，リフト，倉庫）／ほか
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static RawEntityKind KindOf(IEntityWithPorts entity) => entity switch
    {
        Machine => RawEntityKind.Machine,
        Transport or Zipper or MiniZipper or Sorter or Lift or Storage => RawEntityKind.Connector,
        _ => RawEntityKind.Other,
    };

    // 建物の番号が負なら null（番号 -1 は「つながっていない」の意味に使っているため）
    [MethodImpl(MethodImplOptions.NoInlining)]
    private RawSelectionEntity? ReadEntity(IEntityWithPorts entity, bool inArea, RawSelection selection)
    {
        int id = entity.Id.Value;
        if (id < 0)
        {
            Log.Warning($"FactoryPlannerExport: 建物の番号が負なので飛ばします: {id}");
            return null;
        }

        var raw = new RawSelectionEntity
        {
            Id = id,
            Kind = KindOf(entity),
            ProtoId = entity.Prototype.Id.Value ?? "",
            InArea = inArea,
        };

        // 機械の出口から出られる製品を決めるための，レシピの出力と口の対応．分からなければ null
        List<RawOutputPorts>? outputs = entity is Machine machine ? ReadRecipes(machine, raw, selection) : null;
        ReadPorts(entity, raw, outputs);
        return raw;
    }

    // 割り当てたレシピを写し，出力と口の対応を返す（1 つでも対応が分からなければ null）
    [MethodImpl(MethodImplOptions.NoInlining)]
    private List<RawOutputPorts>? ReadRecipes(Machine machine, RawSelectionEntity raw, RawSelection selection)
    {
        var outputs = new List<RawOutputPorts>();
        bool known = true;
        IIndexable<RecipeProto> assigned = machine.RecipesAssigned;
        for (int i = 0; i < assigned.Count; i++)
        {
            RecipeProto recipe = assigned[i];
            string id = recipe.Id.Value ?? "";
            if (id.Length == 0)
            {
                continue;
            }

            raw.RecipeIds.Add(id);
            if (!selection.Recipes.ContainsKey(id))
            {
                selection.Recipes.Add(id, ReadRecipe(recipe));
            }

            // 対応が読めなくても，レシピは残す（製品で絞らないだけ）
            if (known && !_portMappingFailed)
            {
                try
                {
                    known = TryReadOutputPorts(machine, recipe, outputs);
                }
                catch (Exception ex)
                {
                    _portMappingFailed = true;
                    Log.Exception(ex, "FactoryPlannerExport: 出力と口の対応を読めません．線の製品は，レシピの出力と入力だけで決めます．");
                }
            }
        }

        return known && !_portMappingFailed ? outputs : null;
    }

    // 製品の ID は，データセットの書き出し（GameReader）と同じ決まりで取る
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static RawSelectionRecipe ReadRecipe(RecipeProto recipe)
    {
        var raw = new RawSelectionRecipe();
        foreach (RecipeInput input in recipe.AllInputs)
        {
            if (GameReader.IsShownInput(input))
            {
                raw.InputProductIds.Add(input.Product.Id.Value ?? "");
            }
        }

        ProductProto? recyclables = GameReader.RecyclablesOf(recipe);
        foreach (RecipeOutput output in recipe.AllOutputs)
        {
            if (GameReader.IsShownOutput(output, recyclables))
            {
                raw.OutputProductIds.Add(output.Product.Id.Value ?? "");
            }
        }

        return raw;
    }

    // その機械でのレシピの割り当て（OutputPorts は，RecipeProto.AllOutputs と同じ順）から，出力ごとの口の名前を足す
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool TryReadOutputPorts(Machine machine, RecipeProto recipe, List<RawOutputPorts> outputs)
    {
        IIndexable<MachineRecipeBinding> bindings = machine.Prototype.RecipeBindings;
        for (int i = 0; i < bindings.Count; i++)
        {
            MachineRecipeBinding binding = bindings[i];
            if (binding.Recipe != recipe)
            {
                continue;
            }

            ImmutableArray<ImmutableArray<IoPortTemplate>> ports = binding.OutputPorts;
            if (ports.Length != recipe.AllOutputs.Length)
            {
                return false;
            }

            ProductProto? recyclables = GameReader.RecyclablesOf(recipe);
            for (int k = 0; k < ports.Length; k++)
            {
                RecipeOutput output = recipe.AllOutputs[k];
                if (!GameReader.IsShownOutput(output, recyclables))
                {
                    continue;
                }

                // 口を持たない製品は，一覧が作られていないことがある
                var names = new List<char>();
                if (ports[k].IsValid)
                {
                    foreach (IoPortTemplate template in ports[k])
                    {
                        names.Add(template.Name);
                    }
                }

                outputs.Add(new RawOutputPorts(output.Product.Id.Value ?? "", names));
            }

            return true;
        }

        return false;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void ReadPorts(IEntityWithPorts entity, RawSelectionEntity raw, List<RawOutputPorts>? outputs)
    {
        ImmutableArray<IoPort> ports = entity.Ports;
        var names = new List<char>(ports.Length);
        foreach (IoPort port in ports)
        {
            names.Add(port.Name);
        }

        foreach (IoPort port in ports)
        {
            RawSelectionPort rawPort = ReadPort(port);
            if (raw.Kind == RawEntityKind.Machine && rawPort.Role == RawPortRole.Output)
            {
                rawPort.AllowedProductIds = outputs == null
                    ? null
                    : ImportSelectionRules.AllowedProducts(port.Name, names, outputs);
                if (rawPort.AllowedProductIds == null)
                {
                    _unfilteredOutputPorts++;
                }
                else
                {
                    _filteredOutputPorts++;
                    if (rawPort.AllowedProductIds.Count == 0)
                    {
                        _closedOutputPorts++;
                    }
                }
            }

            raw.Ports.Add(rawPort);
        }
    }

    // 向きは，つながり方で決める（出口としてつながっている → 出口．入口としてつながっている → 入口．ほかは，無し）
    [MethodImpl(MethodImplOptions.NoInlining)]
    private RawSelectionPort ReadPort(IoPort port)
    {
        var raw = new RawSelectionPort();
        Option<IoPort> connected = port.ConnectedPort;
        if (connected.IsNone)
        {
            return raw;
        }

        int ownerId = connected.Value.OwnerEntity.Id.Value;
        if (ownerId < 0)
        {
            return raw;
        }

        bool asOutput = port.IsConnectedAsOutput;
        bool asInput = port.IsConnectedAsInput;
        raw.Role = asOutput ? RawPortRole.Output : asInput ? RawPortRole.Input : RawPortRole.None;
        raw.ConnectedEntityId = ownerId;

        _connectedPorts++;
        if (!asOutput && !asInput)
        {
            _portsWithoutDirection++;
        }
        else if (asOutput && asInput)
        {
            _portsWithBothDirections++;
        }

        return raw;
    }
}
