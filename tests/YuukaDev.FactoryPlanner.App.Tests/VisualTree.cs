using System.Windows.Media;

namespace YuukaDev.FactoryPlanner.App.Tests;

/// <summary>画面の部品の木（ビジュアルツリー）をたどる，テスト用の補助．</summary>
public static class VisualTree
{
    /// <summary>
    /// <paramref name="root"/> の下にある <typeparamref name="T"/> の部品を，深さ優先で全部返す（<paramref name="root"/> 自身は含めない）．
    /// 部品が並べられたあと（配置が済んだあと）に呼ぶこと．並べる前は，テンプレートの中身がまだ無い．
    /// </summary>
    /// <typeparam name="T">探す部品の型．</typeparam>
    /// <param name="root">探し始める部品．</param>
    /// <returns>見つかった部品．</returns>
    public static IEnumerable<T> Descendants<T>(DependencyObject root)
        where T : DependencyObject
    {
        ArgumentNullException.ThrowIfNull(root);

        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match)
            {
                yield return match;
            }

            foreach (var descendant in Descendants<T>(child))
            {
                yield return descendant;
            }
        }
    }
}
