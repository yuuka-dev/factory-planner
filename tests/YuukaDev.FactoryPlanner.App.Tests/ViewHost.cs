using System.Windows.Input;
using System.Windows.Threading;

namespace YuukaDev.FactoryPlanner.App.Tests;

/// <summary>
/// 画面の外の窓（<c>Left = -32000</c>，<c>ShowActivated = false</c>，<c>ShowInTaskbar = false</c>）に部品を載せて出す．
/// <see cref="Sta.Run(Action)"/> の中で使う．作者が同じ PC を使っているので，画面に何も出さず，作業の窓を奪わない．
/// </summary>
internal sealed class ViewHost : IDisposable
{
    public ViewHost(FrameworkElement content, double width = 1100, double height = 640)
    {
        content.Width = width;
        content.Height = height;
        Window = new Window
        {
            Content = content,
            SizeToContent = SizeToContent.WidthAndHeight,
            Left = -32000,
            Top = -32000,
            ShowActivated = false,
            ShowInTaskbar = false,
        };
        Window.Show();
        Flush();
    }

    /// <summary>部品を載せた窓．</summary>
    public Window Window { get; }

    /// <summary>たまっている結び付け・配置・描画を，全部済ませる（ApplicationIdle まで回す）．</summary>
    public void Flush() => Flush(Window);

    /// <summary><see cref="ViewHost"/> を使わずに出した窓でも，同じように回せるように．</summary>
    public static void Flush(Window window)
    {
        window.UpdateLayout();
        var frame = new DispatcherFrame();
        window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => frame.Continue = false));
        Dispatcher.PushFrame(frame);
    }

    public void Dispose()
    {
        // テストの中でマウスを掴んだままにしない
        Mouse.Capture(null);
        Window.Close();
    }
}
