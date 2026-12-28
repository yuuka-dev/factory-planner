using System.Text;

namespace YuukaDev.FactoryPlanner.Core.Tests;

/// <summary>ゲームの代わりの <see cref="IExportHost"/>．返す値と失敗のしかたを指定でき，呼ばれた記録が残る．</summary>
internal sealed class FakeHost : IExportHost
{
    /// <summary><see cref="ReadSnapshot"/> が返すもの（差し替えたり，中身を変えたりできる）．</summary>
    public RawSnapshot Snapshot { get; set; } = ExportSamples.Snapshot();

    /// <summary>真なら，<see cref="ReadSnapshot"/> が例外を出す．</summary>
    public bool ReadThrows { get; set; }

    /// <summary>真なら，<see cref="Info"/> が，記録してから例外を出す．</summary>
    public bool InfoThrows { get; set; }

    /// <summary>真なら，<see cref="Error"/> が，記録してから例外を出す．</summary>
    public bool ErrorThrows { get; set; }

    /// <summary>絵が無いことにする場所．</summary>
    public HashSet<string> NullPaths { get; } = new(StringComparer.Ordinal);

    /// <summary>描くと例外になる場所．</summary>
    public HashSet<string> FailingPaths { get; } = new(StringComparer.Ordinal);

    /// <summary>何回目（1 から）の <see cref="RenderIcon"/> を例外にするか．</summary>
    public Func<int, bool> FailsOnCall { get; set; } = static _ => false;

    /// <summary><see cref="RenderIcon"/> のたびに動かすもの．</summary>
    public Action? OnRender { get; set; }

    /// <summary><see cref="ReadSnapshot"/> を呼ばれた回数（例外を出した回も数える）．</summary>
    public int ReadCount { get; private set; }

    /// <summary><see cref="RenderIcon"/> を呼ばれた場所（呼ばれた順）．</summary>
    public List<string> RenderedPaths { get; } = new();

    public List<string> Infos { get; } = new();

    public List<(Exception Exception, string Message)> Errors { get; } = new();

    /// <summary>このホストを呼んだスレッド．</summary>
    public HashSet<int> CallerThreads { get; } = new();

    /// <summary>場所から決まる，見本の「PNG」の中身．</summary>
    public static byte[] BytesFor(string sourcePath) => Encoding.UTF8.GetBytes("Sample_png:" + sourcePath);

    public RawSnapshot ReadSnapshot()
    {
        RecordCaller();
        ReadCount++;
        return ReadThrows ? throw new InvalidOperationException("Sample_read") : Snapshot;
    }

    public byte[]? RenderIcon(string sourcePath)
    {
        RecordCaller();
        RenderedPaths.Add(sourcePath);
        OnRender?.Invoke();
        if (FailingPaths.Contains(sourcePath) || FailsOnCall(RenderedPaths.Count))
        {
            // 何回目の例外かが分かるように，番号を付ける
            throw new InvalidOperationException($"Sample_render_{RenderedPaths.Count}");
        }

        return NullPaths.Contains(sourcePath) ? null : BytesFor(sourcePath);
    }

    public void Info(string message)
    {
        RecordCaller();
        Infos.Add(message);
        if (InfoThrows)
        {
            throw new InvalidOperationException("Sample_info");
        }
    }

    public void Error(Exception exception, string message)
    {
        RecordCaller();
        Errors.Add((exception, message));
        if (ErrorThrows)
        {
            throw new InvalidOperationException("Sample_error");
        }
    }

    private void RecordCaller() => CallerThreads.Add(Environment.CurrentManagedThreadId);
}

/// <summary>渡された仕事を，その場で動かす係．</summary>
internal sealed class InlineWorker : IBackgroundWorker
{
    public void Post(Action work) => work();
}

/// <summary>渡された仕事をためておき，<see cref="RunAll"/> で順に動かす係（書き込みが終わらない間を作る）．</summary>
internal sealed class ManualWorker : IBackgroundWorker
{
    private readonly Queue<Action> _queue = new();

    public void Post(Action work) => _queue.Enqueue(work);

    public void RunAll()
    {
        while (_queue.TryDequeue(out var work))
        {
            work();
        }
    }
}

/// <summary>仕事を受け付けずに例外を出すこともできる係．受け付けるときは，その場で動かす．</summary>
internal sealed class RefusingWorker : IBackgroundWorker
{
    /// <summary>真の間は，<see cref="Post"/> が <see cref="Failure"/> を出す．</summary>
    public bool Refuses { get; set; }

    /// <summary><see cref="Post"/> が出す例外．</summary>
    public Exception Failure { get; } = new InvalidOperationException("Sample_post");

    public void Post(Action work)
    {
        if (Refuses)
        {
            throw Failure;
        }

        work();
    }
}

/// <summary>見本の読み取りの結果（架空のデータ）．</summary>
internal static class ExportSamples
{
    /// <summary><see cref="Snapshot"/> の，絵のあるものの ID．アイコンを描く順（製品の ID の順，建物の ID の順）．</summary>
    public static readonly string[] IconIds = ["Sample_Ore", "Sample_Plate", "Sample_Slag", "Sample_Furnace", "Sample_Press"];

    /// <summary>その ID の絵の場所．アイコンのファイル名は <c>ID.png</c> になる．</summary>
    public static string IconPathFor(string id) => $"Assets/Sample/{id}.png";

    /// <summary>建物 2 つと製品 3 つ．どれにも絵があるので，アイコンは 5 個．</summary>
    public static RawSnapshot Snapshot()
    {
        var snapshot = new RawSnapshot { GameName = "見本のゲーム", GameVersion = "1.0", Language = "ja-JP" };
        snapshot.Mods.Add(new RawMod { Id = "sample-core", DisplayName = "見本の本体", Version = "1.0", Kind = DatasetFields.ModKindCore });
        snapshot.Mods.Add(new RawMod { Id = "sample-mod", DisplayName = "見本の MOD", Version = "2.0", Kind = DatasetFields.ModKindThirdParty });
        foreach (var id in new[] { "Sample_Ore", "Sample_Plate", "Sample_Slag" })
        {
            snapshot.Products.Add(new RawProduct
            {
                Id = id,
                Kind = DatasetFields.ProductKindLoose,
                ModId = "sample-mod",
                IconPath = IconPathFor(id),
                Name = id,
            });
        }

        snapshot.Buildings.Add(Building("Sample_Furnace", "Sample_Ore", "Sample_Plate"));
        snapshot.Buildings.Add(Building("Sample_Press", "Sample_Plate", "Sample_Slag"));
        return snapshot;
    }

    /// <summary>絵のある建物を <paramref name="count"/> 個足す（アイコンが同じ数だけ増える）．呼ぶのは 1 回だけ．</summary>
    public static void AddBuildings(RawSnapshot snapshot, int count)
    {
        for (var i = 0; i < count; i++)
        {
            snapshot.Buildings.Add(Building($"Sample_Extra{i}", "Sample_Ore", "Sample_Slag"));
        }
    }

    // 入力 1 つ，出力 1 つのレシピを持つ建物
    private static RawBuilding Building(string id, string input, string output)
    {
        var recipe = new RawRecipe { Id = $"{id}_Recipe", DurationTicks = 200, IsUnlocked = true };
        recipe.Inputs.Add(new RawItem { ProductId = input, Quantity = 1 });
        recipe.Outputs.Add(new RawItem { ProductId = output, Quantity = 1 });

        var building = new RawBuilding { Id = id, ModId = "sample-mod", IconPath = IconPathFor(id), IsUnlocked = true, Workers = 1, Name = id };
        building.Recipes.Add(recipe);
        return building;
    }
}
