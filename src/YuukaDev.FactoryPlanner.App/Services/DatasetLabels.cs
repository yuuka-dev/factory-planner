using System.Globalization;
using System.IO;
using YuukaDev.FactoryPlanner.App.Localization;
using YuukaDev.FactoryPlanner.Core.Datasets;

namespace YuukaDev.FactoryPlanner.App.Services;

/// <summary>データセットの，上の一覧に出す文字を作る．</summary>
internal static class DatasetLabels
{
    /// <summary>上の一覧に出す文字．</summary>
    /// <param name="choice">一覧の 1 件．</param>
    /// <param name="loc">言語．</param>
    /// <param name="zone">書き出した時刻を出すときの時差（テストで決めるため．既定は <see cref="TimeZoneInfo.Local"/>）．</param>
    public static string For(DatasetChoice choice, Loc loc, TimeZoneInfo? zone = null)
    {
        var name = string.IsNullOrEmpty(choice.GameName)
            ? Path.GetFileName(Path.TrimEndingDirectorySeparator(choice.FolderPath))
            : choice.GameName;
        var text = choice.Status switch
        {
            DatasetEntryStatus.Ok when choice.ExportedAtUtc is { } time => loc.Format(
                "dataset.label", name, choice.ThirdPartyModCount, FormatTime(time, zone ?? TimeZoneInfo.Local)),
            DatasetEntryStatus.Ok => loc.Format("dataset.label.noTime", name, choice.ThirdPartyModCount),
            DatasetEntryStatus.TooOld => loc.Format("dataset.tooOld", name),
            DatasetEntryStatus.TooNew => loc.Format("dataset.tooNew", name),
            _ => loc.Format("dataset.broken", name),
        };

        return choice.IsSample ? loc.Format("dataset.sample", text) : text;
    }

    private static string FormatTime(DateTimeOffset time, TimeZoneInfo zone) =>
        TimeZoneInfo.ConvertTime(time, zone).ToString("M/d HH:mm", CultureInfo.InvariantCulture);
}
