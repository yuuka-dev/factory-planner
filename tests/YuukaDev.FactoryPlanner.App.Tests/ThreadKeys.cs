using System.Runtime.InteropServices;

namespace YuukaDev.FactoryPlanner.App.Tests;

/// <summary>
/// テストのスレッドの「キーとマウスのボタンの押下の表」を書き換える．
/// WPF のキーの割り当て（<c>KeyBinding</c>）と Nodify の操作の割り当ては，テストが上げたキーの知らせではなく，
/// <c>Keyboard.Modifiers</c>（Windows がスレッドごとに持つ押下の表）で Shift・Ctrl・Alt を見る．
/// 作者が同じ PC でキーを押している最中にテストが動くと，その表に「押している」が写ることがあり，
/// 修飾キーなしの割り当て（<c>Delete</c>，<c>Esc</c>）が当たらずに，テストがたまに落ちた（2026-12-28 に確かめた）．
/// この表はスレッドごとのものなので，書き換えても，実際の入力にも，ほかのスレッドにも影響しない．
/// </summary>
internal static class ThreadKeys
{
    // Shift，Ctrl，Alt（左右の区別なし・左・右）の仮想キーコード
    private static readonly int[] Modifiers = [0x10, 0x11, 0x12, 0xA0, 0xA1, 0xA2, 0xA3, 0xA4, 0xA5];

    /// <summary>このスレッドでは，何も押していないことにする．偽のキー・マウスの知らせを上げる前に呼ぶ．</summary>
    public static void ReleaseAll() => Write(new byte[256]);

    /// <summary>このスレッドでは，指定したキーだけを押していることにする（割り当ての Ctrl などを当てるため）．使ったら <see cref="ReleaseAll"/> で戻す．</summary>
    public static void Hold(params System.Windows.Input.Key[] keys)
    {
        var state = new byte[256];
        foreach (var key in keys)
        {
            state[System.Windows.Input.KeyInterop.VirtualKeyFromKey(key)] = 0x80;
        }

        Write(state);
    }

    /// <summary>
    /// このスレッドでは，Shift・Ctrl・Alt を押していることにする（作者がキーを押している状態のまね）．
    /// テストの補助が，知らせを上げる前に <see cref="ReleaseAll"/> を呼んでいることの見張りに使う．
    /// </summary>
    public static void HoldModifiers()
    {
        var state = new byte[256];
        foreach (var key in Modifiers)
        {
            // 最上位のビットが「押している」
            state[key] = 0x80;
        }

        Write(state);
    }

    private static void Write(byte[] state)
    {
        if (!SetKeyboardState(state))
        {
            throw new InvalidOperationException("このスレッドのキーの表を書き換えられませんでした．");
        }
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetKeyboardState(byte[] state);
}
