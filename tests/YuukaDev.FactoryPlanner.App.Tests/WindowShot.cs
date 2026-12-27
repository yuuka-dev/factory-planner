using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace YuukaDev.FactoryPlanner.App.Tests;

/// <summary>
/// 画面の部品を PNG に写す，テスト用の補助．人が目で見て，見本と比べるためのもので，絵の中身は確かめない．
/// </summary>
public static class WindowShot
{
    /// <summary>PNG を置くフォルダ（<c>%TEMP%\FactoryPlannerTests\shots</c>）．</summary>
    public static string Folder { get; } = Path.Combine(Path.GetTempPath(), "FactoryPlannerTests", "shots");

    /// <summary>
    /// <paramref name="element"/> を，いまの大きさ（<c>ActualWidth</c> × <c>ActualHeight</c>．96 dpi）で PNG にして，
    /// <c>&lt;Folder&gt;\&lt;name&gt;.png</c> に書く（あれば上書き）．並べたあと（配置が済んだあと）に呼ぶこと．
    /// </summary>
    /// <param name="element">写す部品．</param>
    /// <param name="name">ファイルの名前（拡張子なし）．</param>
    /// <returns>書いたファイルの場所．</returns>
    public static string Save(FrameworkElement element, string name)
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var width = Math.Max(1, (int)Math.Ceiling(element.ActualWidth));
        var height = Math.Max(1, (int)Math.Ceiling(element.ActualHeight));
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(element);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));

        Directory.CreateDirectory(Folder);
        var path = Path.Combine(Folder, name + ".png");
        using var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read);
        encoder.Save(stream);
        return path;
    }
}
