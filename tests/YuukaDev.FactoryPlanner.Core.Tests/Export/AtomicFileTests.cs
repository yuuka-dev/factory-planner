using System.Diagnostics;
using System.Text;

namespace YuukaDev.FactoryPlanner.Core.Tests;

public class AtomicFileTests
{
    // 新しいファイルに書くと，中身が合い，一時ファイルは残らない
    [Fact]
    public void Write_NewFile()
    {
        using var temp = new TempFolder();
        var path = temp.File("data.bin");
        var bytes = Encoding.ASCII.GetBytes("Sample_new");

        AtomicFile.WriteAllBytes(path, bytes);

        Assert.Equal(bytes, File.ReadAllBytes(path));
        Assert.False(File.Exists(path + ".tmp"));
    }

    // 無いフォルダの中のパスにも書ける
    [Fact]
    public void Write_CreatesMissingFolder()
    {
        using var temp = new TempFolder();
        var path = Path.Combine(temp.Path, "Sample_a", "Sample_b", "data.bin");
        var bytes = Encoding.ASCII.GetBytes("Sample_deep");

        AtomicFile.WriteAllBytes(path, bytes);

        Assert.Equal(bytes, File.ReadAllBytes(path));
    }

    // 既にあるファイルは，新しい中身になる
    [Fact]
    public void Write_ReplacesExisting()
    {
        using var temp = new TempFolder();
        var path = temp.File("data.bin");
        File.WriteAllBytes(path, Encoding.ASCII.GetBytes("Sample_old_content"));
        var bytes = Encoding.ASCII.GetBytes("Sample_new");

        AtomicFile.WriteAllBytes(path, bytes);

        Assert.Equal(bytes, File.ReadAllBytes(path));
    }

    // 文字列は BOM の無い UTF-8 で書く
    [Fact]
    public void WriteAllText_IsUtf8WithoutBom()
    {
        using var temp = new TempFolder();
        var path = temp.File("text.txt");

        AtomicFile.WriteAllText(path, "見本");

        var bytes = File.ReadAllBytes(path);
        Assert.False(bytes is [0xEF, 0xBB, 0xBF, ..]);
        Assert.Equal("見本", File.ReadAllText(path));
    }

    // 前の書き込みの一時ファイルが残っていても，上書きして書ける
    [Fact]
    public void Write_OverwritesStaleTemp()
    {
        using var temp = new TempFolder();
        var path = temp.File("data.bin");
        // 新しい中身より長いごみを置く（切り詰めずに開くと，末尾にごみが残って分かる）．
        File.WriteAllBytes(path + ".tmp", Encoding.ASCII.GetBytes("Sample_garbage_longer_than_the_new_content"));
        var bytes = Encoding.ASCII.GetBytes("Sample_new");

        AtomicFile.WriteAllBytes(path, bytes);

        Assert.Equal(bytes, File.ReadAllBytes(path));
        Assert.False(File.Exists(path + ".tmp"));
    }

    // 読み手が削除も共有して開いている最中でも置き換えられ，読み手は古い中身を最後まで読める
    [Fact]
    public void Write_WhileReaderHoldsWithShareDelete_Succeeds()
    {
        using var temp = new TempFolder();
        var path = temp.File("data.bin");
        var oldBytes = Pattern(200 * 1024, 251);
        var newBytes = Pattern(1024, 13);
        File.WriteAllBytes(path, oldBytes);

        using (var reader = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
        {
            var head = new byte[16];
            reader.ReadExactly(head);

            AtomicFile.WriteAllBytes(path, newBytes);

            using var seen = new MemoryStream();
            seen.Write(head);
            reader.CopyTo(seen);
            Assert.Equal(oldBytes, seen.ToArray());
        }

        Assert.Equal(newBytes, File.ReadAllBytes(path));
    }

    // 読み手が削除を共有せずに開いたままなら，IOException になり，古いファイルが残り，一時ファイルは残らない
    [Fact]
    public void Write_WhileReaderHoldsWithoutShareDelete_FailsAndKeepsOld()
    {
        using var temp = new TempFolder();
        var path = temp.File("data.bin");
        var oldBytes = Encoding.ASCII.GetBytes("Sample_old");
        File.WriteAllBytes(path, oldBytes);

        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.Throws<IOException>(() =>
                AtomicFile.WriteAllBytes(path, Encoding.ASCII.GetBytes("Sample_new"), attempts: 3, retryDelayMilliseconds: 10));
        }

        Assert.Equal(oldBytes, File.ReadAllBytes(path));
        Assert.False(File.Exists(path + ".tmp"));
    }

    // 読み手が途中で閉じれば，やり直して書ける（タイミングに依存する）
    [Fact]
    public void Write_SucceedsOnceReaderLetsGo()
    {
        using var temp = new TempFolder();
        var path = temp.File("data.bin");
        File.WriteAllBytes(path, Encoding.ASCII.GetBytes("Sample_old"));
        var bytes = Encoding.ASCII.GetBytes("Sample_new");
        var reader = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        var closer = new Thread(() =>
        {
            Thread.Sleep(100);
            reader.Dispose();
        });
        closer.Start();

        try
        {
            AtomicFile.WriteAllBytes(path, bytes, attempts: 100, retryDelayMilliseconds: 20);
        }
        finally
        {
            Assert.True(closer.Join(5000));
        }

        Assert.Equal(bytes, File.ReadAllBytes(path));
    }

    // 回数が 1 より小さくても，1 回は試す
    [Fact]
    public void Write_AttemptsBelowOne_TriesOnce()
    {
        using var temp = new TempFolder();
        var path = temp.File("data.bin");
        var bytes = Encoding.ASCII.GetBytes("Sample_once");

        AtomicFile.WriteAllBytes(path, bytes, attempts: 0, retryDelayMilliseconds: 10);

        Assert.Equal(bytes, File.ReadAllBytes(path));
    }

    // 待つ時間が 0 以下でも，止まったままにならない（待たずにやり直して，最後の失敗を出す）
    [Theory]
    [InlineData(-1)]   // Thread.Sleep にそのまま渡すと，無限に待つ値
    [InlineData(-5)]   // Thread.Sleep にそのまま渡すと，引数の例外になる値
    [InlineData(0)]
    public async Task Write_NonPositiveRetryDelay_DoesNotWait(int retryDelayMilliseconds)
    {
        using var temp = new TempFolder();
        var path = temp.File("data.bin");
        var oldBytes = Encoding.ASCII.GetBytes("Sample_old");
        File.WriteAllBytes(path, oldBytes);
        var cancellation = TestContext.Current.CancellationToken;

        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var write = Task.Run(
                () => Assert.Throws<IOException>(() => AtomicFile.WriteAllBytes(
                    path, Encoding.ASCII.GetBytes("Sample_new"), attempts: 3, retryDelayMilliseconds)),
                cancellation);

            var finished = await Task.WhenAny(write, Task.Delay(5000, cancellation));

            Assert.True(ReferenceEquals(write, finished), "5 秒たっても戻らない");
            await write;
        }

        Assert.Equal(oldBytes, File.ReadAllBytes(path));
        Assert.False(File.Exists(path + ".tmp"));
    }

    // 引数の誤りは，書き込みを試す前に，待たずにそのまま出す．
    // （やり直す例外を IOException と UnauthorizedAccessException に絞っていることは，ここでは確かめていない．
    //   書き込みの途中でそれ以外の例外を起こす入力が無いため）
    [Fact]
    public void Write_ArgumentError_ThrowsWithoutWaiting()
    {
        var watch = Stopwatch.StartNew();

        // やり直しに入っていれば 3 秒以上かかるので，時間で分かる．
        Assert.Throws<ArgumentException>(() =>
            AtomicFile.WriteAllBytes("", [1], attempts: 2, retryDelayMilliseconds: 3000));

        Assert.True(watch.ElapsedMilliseconds < 2000, $"{watch.ElapsedMilliseconds} ms かかった");
    }

    // パスが null，中身が null のときは，何も書かずに例外になる
    [Fact]
    public void Write_NullArguments_Throw()
    {
        using var temp = new TempFolder();
        var path = temp.File("data.bin");

        Assert.Throws<ArgumentException>(() => AtomicFile.WriteAllBytes(null!, [1]));
        Assert.Throws<ArgumentNullException>(() => AtomicFile.WriteAllBytes(path, null!));
        Assert.Throws<ArgumentNullException>(() => AtomicFile.WriteAllText(path, null!));

        Assert.Empty(Directory.GetFiles(temp.Path));
    }

    // 位置で中身が決まるバイト列
    private static byte[] Pattern(int length, int modulus)
    {
        var bytes = new byte[length];
        for (var i = 0; i < length; i++)
        {
            bytes[i] = (byte)(i % modulus);
        }

        return bytes;
    }
}
