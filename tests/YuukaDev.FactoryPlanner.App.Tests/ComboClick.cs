using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Xunit;

namespace YuukaDev.FactoryPlanner.App.Tests;

/// <summary>
/// 選ぶ欄（ComboBox）の項目を，マウスで押したのと同じ道筋で選ぶ．
/// <c>SelectedIndex</c> に入れるのとは道筋が違う: 押したときは，欄が選択を書き換えている途中で，結び付けた先へ値が渡る．
/// その途中で同じ欄の選択がもう一度変わると，WPF が例外を投げる．
/// </summary>
internal static class ComboClick
{
    /// <summary>欄を開き，<paramref name="index"/> 番目の項目を押す．</summary>
    /// <param name="combo">選ぶ欄．</param>
    /// <param name="index">押す項目の番号．</param>
    /// <param name="flush">画面の処理を進める．</param>
    public static void Select(ComboBox combo, int index, Action flush)
    {
        combo.IsDropDownOpen = true;
        flush();
        var item = Assert.IsType<ComboBoxItem>(combo.ItemContainerGenerator.ContainerFromIndex(index));
        Assert.True(item.IsEnabled);
        item.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left)
        {
            RoutedEvent = UIElement.MouseLeftButtonUpEvent,
        });
        flush();
    }
}
