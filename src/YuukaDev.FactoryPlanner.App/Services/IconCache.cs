using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace YuukaDev.FactoryPlanner.App.Services;

/// <summary>絵のファイルを読んで，凍らせた画像にして覚える．UI のスレッドから使う．</summary>
internal sealed class IconCache
{
    private readonly Dictionary<string, ImageSource?> _images = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>画面（XAML のコンバーター）が使う 1 つ．</summary>
    public static IconCache Shared { get; } = new();

    /// <summary>覚えている数（読めなかったものも含む）．</summary>
    public int Count => _images.Count;

    /// <summary>読む．読めなければ null（読めなかったことも覚える）．ファイルを開いたままにしない．</summary>
    /// <param name="path">絵のファイル．null と空は，覚えずに null．</param>
    public ImageSource? Get(string? path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return null;
        }

        if (!_images.TryGetValue(path, out var image))
        {
            image = Read(path);
            _images.Add(path, image);
        }

        return image;
    }

    /// <summary>覚えたものを全部忘れる（データを読み直すとき）．</summary>
    public void Clear() => _images.Clear();

    private static ImageSource? Read(string path)
    {
        try
        {
            // 書き出す側が書いている・置き換えている間も開けるようにして，全部を読み，すぐ閉じる
            var bytes = new MemoryStream();
            using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                file.CopyTo(bytes);
            }

            bytes.Position = 0;
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = bytes;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception)
        {
            return null;   // 無い・絵でない・壊れている
        }
    }
}
