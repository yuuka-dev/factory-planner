using System;
using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using Mafi;
using Mafi.Core;
using Mafi.Core.GameLoop;
using Mafi.Core.Terrain;
using Mafi.Localization;
using Mafi.Unity.InputControl;
using Mafi.Unity.Terrain;
using Mafi.Unity.Ui;
using Mafi.Unity.Ui.Hud;
using Mafi.Unity.UiStatic.Toolbar;
using Mafi.Unity.UiToolkit;
using UnityEngine;
using UnityEngine.EventSystems;
using YuukaDev.FactoryPlanner.Export;

namespace YuukaDev.FactoryPlanner.ExportMod;

/// <summary>
/// 左下の道具の並びのボタンと，範囲を選ぶモード．左ボタンを押した所から離した所までの四角の工場を書き出す．
/// 右クリックか Esc でやめる．離したときは四角を覚えるだけにして，建物は次の同期の段（シミュレーションが止まっている間）に読む．
/// 同期の段が来なければ（一時停止中など），少し待って入力の段で読む．
/// ゲームの値を読むのはメインスレッドだけで，まとめと書き込みは裏の係に任せる．
/// </summary>
/// <remarks>ゲームから呼ばれる入口は，どれも例外を外へ出さない．ゲームの状態は変えず，セーブにも何も残さない．</remarks>
internal sealed class SelectionTool : IToolbarItemController, IDisposable
{
    private const string IconPath = Mafi.Unity.Assets.Unity.UserInterface.Toolbox.SelectArea_svg;

    // 道具の並びの中の順．本体の道具の後ろに置く
    private const float ButtonOrder = 900f;

    private static readonly Color OutlineColor = new Color(0.2f, 0.8f, 1f, 1f);

    private readonly DependencyResolver _resolver;
    private readonly IBackgroundWorker _worker;

    // 裏の仕事の結果の知らせ．メインスレッドの入力の更新で取り出して実行する
    private readonly ConcurrentQueue<Action> _notices = new ConcurrentQueue<Action>();

    private UiContext? _context;
    private TerrainCursor? _cursor;
    private TerrainAreaOutlineRenderer? _outline;
    private IGameLoopEvents? _loop;
    private SelectionReader? _reader;

    private bool _active;
    private bool _disposed;
    private bool _failureLogged;
    private bool _blockedStartLogged;
    private Tile2i? _dragOrigin;
    private Tile2i _dragEnd;

    // 離した四角と，書き出し先．読むまで持つ．入力の段も同期の段もメインスレッドで呼ばれる（本体の説明による）ので，
    // lock は要らない
    private readonly DeferredRead<(SelectionArea Area, string Folder)> _pending =
        new DeferredRead<(SelectionArea Area, string Folder)>();

    public SelectionTool(DependencyResolver resolver, IBackgroundWorker worker)
    {
        _resolver = resolver;
        _worker = worker;
    }

    public ControllerConfig Config => ControllerConfig.Tool;

    public bool IsVisible => !_disposed;

    public bool DeactivateShortcutsIfNotVisible => true;

    // 見える・見えないは変わらないので，知らせない
    public event Action<IToolbarItemController> VisibilityChanged
    {
        add { }
        remove { }
    }

    /// <summary>必要な部品を取り出して，ボタンを足す．失敗すれば例外を出す（呼ぶ側で受けて，<see cref="Dispose"/> する）．</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Register()
    {
        _context = Require<UiContext>();
        _cursor = Require<NewInstanceOf<TerrainCursor>>().Instance;
        _outline = Require<NewInstanceOf<TerrainAreaOutlineRenderer>>().Instance;
        ToolbarHud toolbar = Require<ToolbarHud>();
        _reader = new SelectionReader(_resolver);

        // セーブに残らない形で受ける
        _loop = _resolver.Resolve<IGameLoopEvents>();
        _loop.InputUpdate.AddNonSaveable(this, OnInputUpdate);
        _loop.SyncUpdate.AddNonSaveable(this, OnSyncUpdate);

        toolbar.AddToolButton(
            new LocStrFormatted(Text("Export to Factory Planner", "Factory Planner へ書き出す")), this, IconPath, ButtonOrder);
        Log.Info("FactoryPlannerExport: ボタンを足しました（ToolbarHud.AddToolButton）．");
    }

    private T Require<T>()
        where T : class
    {
        if (!_resolver.TryResolve(out T part))
        {
            throw new InvalidOperationException("ゲームの部品を取り出せません: " + typeof(T).Name);
        }

        return part;
    }

    public void Activate()
    {
        try
        {
            _active = true;
            _failureLogged = false;
            _blockedStartLogged = false;
            _dragOrigin = null;
            _cursor?.Activate();
            Log.Info("FactoryPlannerExport: 範囲を選ぶモードに入りました．");
        }
        catch (Exception ex)
        {
            LogOnce(ex, "FactoryPlannerExport: 範囲を選ぶモードに入れませんでした．");
        }
    }

    public void Deactivate()
    {
        _active = false;
        _dragOrigin = null;
        try
        {
            _outline?.ClearArea();
        }
        catch (Exception ex)
        {
            Log.Exception(ex, "FactoryPlannerExport: 四角の表示を消せませんでした．");
        }

        try
        {
            _cursor?.Deactivate();
        }
        catch (Exception ex)
        {
            Log.Exception(ex, "FactoryPlannerExport: 地面のカーソルを止められませんでした．");
        }
    }

    // モードの間，毎フレーム，メインスレッドで呼ばれる
    public bool InputUpdate()
    {
        try
        {
            return UpdateSelection();
        }
        catch (Exception ex)
        {
            LogOnce(ex, "FactoryPlannerExport: 範囲を選ぶ途中で失敗しました．モードを抜けます．");
            Leave();
            return false;
        }
    }

    public void Dispose()
    {
        _disposed = true;
        _pending.Cancel();
        try
        {
            _loop?.InputUpdate.RemoveNonSaveable(this, OnInputUpdate);
        }
        catch (Exception)
        {
            // 終了の途中の後始末なので，捨てる
        }

        try
        {
            _loop?.SyncUpdate.RemoveNonSaveable(this, OnSyncUpdate);
        }
        catch (Exception)
        {
            // 同上
        }

        Leave();
        try
        {
            _outline?.Dispose();
        }
        catch (Exception)
        {
            // 同上
        }

        _loop = null;
        _outline = null;
        _cursor = null;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool UpdateSelection()
    {
        if (!_active || _disposed || _context == null || _cursor == null || _outline == null)
        {
            return false;
        }

        ShortcutsManager shortcuts = _context.ShortcutsManager;
        if (Input.GetKeyDown(KeyCode.Escape) || shortcuts.IsSecondaryActionUp)
        {
            Leave();
            return true;
        }

        if (!_dragOrigin.HasValue)
        {
            // 画面の部品（ボタンなど）の上で押したものは，始まりにしない
            bool overUi = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
            if (!shortcuts.IsPrimaryActionDown)
            {
                return false;
            }

            bool hasCursor = _cursor.HasValue;
            if (overUi || !hasCursor)
            {
                // 実機で原因を切り分けるためのログ．モードに入るたびに 1 回だけ
                if (!_blockedStartLogged)
                {
                    _blockedStartLogged = true;
                    Log.Info("FactoryPlannerExport: 左ボタンは押されましたが，ドラッグを始めていません（画面の部品の上: "
                        + (overUi ? "はい" : "いいえ") + "・地面のカーソルの位置: " + (hasCursor ? "あり" : "なし") + "）．");
                }

                return false;
            }

            _dragOrigin = _cursor.Tile2iClampedToLimits;
            _dragEnd = _dragOrigin.Value;
            Log.Info($"FactoryPlannerExport: ドラッグを始めました（{_dragEnd.X}, {_dragEnd.Y}）．");
            ShowOutline(_outline, AreaOf(_dragOrigin.Value, _dragEnd));
            return true;
        }

        if (_cursor.HasValue)
        {
            _dragEnd = _cursor.Tile2iClampedToLimits;
            ShowOutline(_outline, AreaOf(_dragOrigin.Value, _dragEnd));
        }

        if (shortcuts.IsPrimaryActionUp)
        {
            SelectionArea area = AreaOf(_dragOrigin.Value, _dragEnd);
            Leave();
            Request(area);
        }

        return true;
    }

    private static SelectionArea AreaOf(Tile2i from, Tile2i to) => new SelectionArea(from.X, from.Y, to.X, to.Y);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void ShowOutline(TerrainAreaOutlineRenderer outline, SelectionArea area) =>
        outline.SetArea(
            new RectangleTerrainArea2i(new Tile2i(area.MinX, area.MinY), new RelTile2i(area.Width, area.Height)), OutlineColor);

    // モードを抜ける
    private void Leave()
    {
        if (!_active)
        {
            return;
        }

        try
        {
            _context?.InputMgr.DeactivateController(this);
        }
        catch (Exception ex)
        {
            LogOnce(ex, "FactoryPlannerExport: 範囲を選ぶモードを抜けられませんでした．");
        }
    }

    // 入力の更新の中では，読む範囲と書き出し先を覚えるだけにする（この段では，シミュレーションが動いていることがある）
    private void Request(SelectionArea area)
    {
        try
        {
            Log.Info($"FactoryPlannerExport: 四角を取りました（{area.MinX}, {area.MinY}）〜（{area.MaxX}, {area.MaxY}）");

            // データの書き出し（ExportPump）と同じフォルダにする
            string folder = ExportNames.DatasetFolderFor(
                ExportNames.DefaultDatasetsRoot(), GameReader.GameNameOf(_resolver) ?? "");
            _pending.Request((area, folder));
        }
        catch (Exception ex)
        {
            ReportFailure(ex);
        }
    }

    // 同期の段（シミュレーションが止まっていて，メインスレッドと揃っている間）に，毎回呼ばれる．頼まれていれば，建物を読む
    private void OnSyncUpdate(GameTime time)
    {
        try
        {
            if (!_disposed && _pending.TryTakeOnSync(out (SelectionArea Area, string Folder) request))
            {
                Log.Info("FactoryPlannerExport: 同期の段で読みます．");
                Export(request.Area, request.Folder);
            }
        }
        catch (Exception ex)
        {
            Log.Exception(ex, "FactoryPlannerExport: 同期の段で，範囲を読めませんでした．");
        }
    }

    // 建物はここで読み切る．まとめと書き込みは，ゲームの型に触らないので，裏の係に任せる
    private void Export(SelectionArea area, string folder)
    {
        try
        {
            SelectionReader reader = _reader!;
            RawSelection selection = reader.Read(area.MinX, area.MinY, area.MaxX, area.MaxY);
            int failures = reader.Failures;
            bool truncated = selection.Truncated;
            DateTime utcNow = DateTime.UtcNow;
            _worker.Post(() =>
            {
                try
                {
                    FactoryImportResult result = FactoryImportFiles.Export(selection, folder, utcNow);
                    _notices.Enqueue(() => Report(result, failures, truncated));
                }
                catch (Exception ex)
                {
                    _notices.Enqueue(() => ReportFailure(ex));
                }
            });
        }
        catch (Exception ex)
        {
            // 同期の段では画面に触らず，次の入力の更新で知らせる
            _notices.Enqueue(() => ReportFailure(ex));
        }
    }

    // 同期の段が来ないときの読み取りと，裏の仕事の知らせ．毎フレーム，メインスレッドで呼ばれる
    private void OnInputUpdate(GameTime time)
    {
        try
        {
            if (!_disposed && _pending.TryTakeOnFrame(out (SelectionArea Area, string Folder) request))
            {
                Log.Info("FactoryPlannerExport: 同期の段が来ないので，入力の段で読みます．");
                Export(request.Area, request.Folder);
            }
        }
        catch (Exception ex)
        {
            Log.Exception(ex, "FactoryPlannerExport: 入力の段で，範囲を読めませんでした．");
        }

        try
        {
            while (_notices.TryDequeue(out Action notice))
            {
                notice();
            }
        }
        catch (Exception ex)
        {
            Log.Exception(ex, "FactoryPlannerExport: 書き出しの結果を知らせられませんでした．");
        }
    }

    private void Report(FactoryImportResult result, int failures, bool truncated)
    {
        if (result.Path != null)
        {
            Log.Info($"FactoryPlannerExport: 範囲を書き出しました（機械 {result.Machines}・箱 {result.Boxes}・線 {result.Links}）: {result.Path}");
            string english = $"Exported to Factory Planner (machines: {result.Machines}, links: {result.Links})";
            string japanese = $"機械 {result.Machines} 台・線 {result.Links} 本を書き出しました";

            // 欠けがあるときは，成功の文のあとに足す
            if (failures > 0)
            {
                english += ". Some buildings could not be read";
                japanese += "．一部の建物を読めませんでした";
            }

            if (truncated)
            {
                english += ". Reading stopped at the limit";
                japanese += "．上限で打ち切りました";
            }

            Notify(toasts => toasts.ShowSuccess(new LocStrFormatted(Text(english, japanese))));
        }
        else if (failures > 0)
        {
            Log.Warning($"FactoryPlannerExport: 建物を {failures} 件読めず，箱が 0 個なので，ファイルは書きません．");
            NotifyFailed();
        }
        else
        {
            Log.Info("FactoryPlannerExport: 箱にできる機械がありません（箱 0・線 0）．ファイルは書きません．");
            Notify(toasts => toasts.ShowGeneral(new LocStrFormatted(Text(
                "No machine with a recipe in the selected area", "箱にできる機械がありません"))));
        }
    }

    private void ReportFailure(Exception exception)
    {
        Log.Exception(exception, "FactoryPlannerExport: 範囲の書き出しに失敗しました．");
        NotifyFailed();
    }

    private void NotifyFailed() =>
        Notify(toasts => toasts.ShowFailure(new LocStrFormatted(Text(
            "Export to Factory Planner failed. See the game log.",
            "Factory Planner への書き出しに失敗しました．ゲームのログを見てください．"))));

    // ゲームの画面に短い知らせを出す．出せなくても，ログには結果が残っている
    private void Notify(Action<ToastNotificationProvider> show)
    {
        try
        {
            ShowToast(show);
        }
        catch (Exception ex)
        {
            Log.Exception(ex, "FactoryPlannerExport: 画面に知らせを出せませんでした．");
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void ShowToast(Action<ToastNotificationProvider> show)
    {
        ToastNotificationProvider? toasts = _context?.UiRoot.ToastNotifProvider;
        if (toasts != null)
        {
            show(toasts);
        }
    }

    // ゲームの言語が日本語なら日本語，ほかは英語
    private static string Text(string english, string japanese)
    {
        try
        {
            return IsJapanese() ? japanese : english;
        }
        catch (Exception)
        {
            return english;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool IsJapanese() =>
        (LocalizationManager.CurrentLangInfo.CultureInfoId ?? "").StartsWith("ja", StringComparison.OrdinalIgnoreCase);

    private void LogOnce(Exception exception, string message)
    {
        if (!_failureLogged)
        {
            _failureLogged = true;
            Log.Exception(exception, message);
        }
    }
}
