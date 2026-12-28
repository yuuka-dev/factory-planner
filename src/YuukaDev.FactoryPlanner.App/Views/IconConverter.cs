using System.Globalization;
using System.Windows.Data;
using YuukaDev.FactoryPlanner.App.Services;

namespace YuukaDev.FactoryPlanner.App.Views;

/// <summary>絵のファイルの場所（文字列）を，<c>IconCache.Shared</c> の画像にする．文字列でなければ null．</summary>
public sealed class IconConverter : IValueConverter
{
    /// <inheritdoc />
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is string path ? IconCache.Shared.Get(path) : null;

    /// <summary>画像から場所へは戻さない．</summary>
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => Binding.DoNothing;
}
