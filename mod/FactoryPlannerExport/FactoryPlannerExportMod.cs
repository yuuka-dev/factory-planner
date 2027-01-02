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
    private SelectionTool? _selectionTool;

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

    // データの書き出しと，範囲の書き出しのボタンは，別々に受ける（片方の失敗で，もう片方を止めない）
    void IMod.Initialize(DependencyResolver resolver, bool gameWasLoaded)
    {
        try
        {
            _worker = new SerialWorker(ex => Log.Exception(ex, "FactoryPlannerExport: 書き込みの途中で失敗しました．"));
        }
        catch (Exception ex)
        {
            Log.Exception(ex, "FactoryPlannerExport: 起動に失敗しました．データは書き出されません．");
            return;
        }

        try
        {
            Start(resolver, _worker);
        }
        catch (Exception ex)
        {
            StopExportIgnoringErrors();
            Log.Exception(ex, "FactoryPlannerExport: 起動に失敗しました．データは書き出されません．");
        }

        try
        {
            AddSelectionTool(resolver, _worker);
        }
        catch (Exception ex)
        {
            RemoveSelectionToolIgnoringErrors();
            Log.Exception(ex, "FactoryPlannerExport: 範囲の書き出しのボタンを足せませんでした．");
        }
    }

    public void Dispose() => StopIgnoringErrors();

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void RememberMods(ProtoRegistrator registrator) => _allMods = registrator.AllMods;

    // ほかの MOD の初期化が終わってから読むために，ここでは読まない．最初のフレームで読む
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void Start(DependencyResolver resolver, SerialWorker worker)
    {
        var host = new ModExportHost(new GameReader(resolver, _allMods), IconRenderer.TryCreate(resolver));
        _pump = new ExportPump(new ExportPumpOptions { DatasetsRoot = ExportNames.DefaultDatasetsRoot() }, host, worker);

        _loop = resolver.Resolve<IGameLoopEvents>();
        _unlocked = resolver.Resolve<UnlockedProtosDb>();
        // セーブに残らない形で受ける
        _loop.InputUpdate.AddNonSaveable(this, OnInputUpdate);
        _unlocked.OnUnlockedSetChanged.AddNonSaveable(this, OnUnlockChanged);
    }

    // 左下のボタン．本体の UI の型に触るので，別のメソッドにする
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AddSelectionTool(DependencyResolver resolver, SerialWorker worker)
    {
        _selectionTool = new SelectionTool(resolver, worker);
        _selectionTool.Register();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void DisposeSelectionTool() => _selectionTool?.Dispose();

    private void RemoveSelectionToolIgnoringErrors()
    {
        try
        {
            DisposeSelectionTool();
        }
        catch (Exception)
        {
        }

        _selectionTool = null;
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

    // 後始末の失敗は捨てる（終了の途中で呼ぶため）
    private void StopIgnoringErrors()
    {
        // 裏の係を止める前に，ボタンの側を片付ける（止めた係に仕事を渡さないように）
        RemoveSelectionToolIgnoringErrors();
        StopExportIgnoringErrors();

        try
        {
            _worker?.Dispose();
        }
        catch (Exception)
        {
        }

        _worker = null;
    }

    // データの書き出しだけを止める．起動に失敗したあとでも呼ぶ
    private void StopExportIgnoringErrors()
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
    }
}
