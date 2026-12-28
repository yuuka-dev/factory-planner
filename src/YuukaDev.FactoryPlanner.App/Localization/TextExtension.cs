using System.Windows.Data;
using System.Windows.Markup;

namespace YuukaDev.FactoryPlanner.App.Localization;

/// <summary>
/// XAML で <c>{l:Text menu.file}</c> と書く．<see cref="Loc.Instance"/> の添字への結び付け（<c>Mode=OneWay</c>）を返すので，
/// 言語を変えると，その場で変わる．
/// </summary>
/// <param name="key">文言の鍵．</param>
[MarkupExtensionReturnType(typeof(object))]
public sealed class TextExtension(string key) : MarkupExtension
{
    /// <inheritdoc />
    public override object ProvideValue(IServiceProvider serviceProvider) =>
        new Binding($"[{key}]") { Source = Loc.Instance, Mode = BindingMode.OneWay }.ProvideValue(serviceProvider);
}
