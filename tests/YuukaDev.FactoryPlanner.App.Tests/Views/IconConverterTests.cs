using System.Windows.Media;
using YuukaDev.FactoryPlanner.App.Views;

namespace YuukaDev.FactoryPlanner.App.Tests;

/// <summary>絵のファイルの場所を画像にする変換のテスト．</summary>
public sealed class IconConverterTests
{
    private readonly IconConverter _converter = new();

    // 見本の絵の場所は，画像になる．
    [Fact]
    public void SampleIcon_BecomesImage()
    {
        Sta.Run(() =>
        {
            var path = Path.Combine(SampleData.Folder, "icons", "Sample_Ore.png");

            var image = Convert(path);

            Assert.IsAssignableFrom<ImageSource>(image);
        });
    }

    // 無いファイル・絵でないファイル・null・空・文字列でない値は，例外を出さずに null．
    [Fact]
    public void MissingOrWrongValue_IsNull()
    {
        Sta.Run(() =>
        {
            using var temp = new TempFolder();
            var notPicture = temp.File("broken.png");
            File.WriteAllText(notPicture, "not a picture");

            Assert.Null(Convert(temp.File("nothing.png")));
            Assert.Null(Convert(notPicture));
            Assert.Null(Convert(null));
            Assert.Null(Convert(""));
            Assert.Null(Convert(12));
        });
    }

    private object? Convert(object? value) =>
        _converter.Convert(value, typeof(ImageSource), null, CultureInfo.InvariantCulture);
}
