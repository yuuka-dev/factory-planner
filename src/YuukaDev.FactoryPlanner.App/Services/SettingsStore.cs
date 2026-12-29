using System.Buffers;
using System.Collections.Immutable;
using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using YuukaDev.FactoryPlanner.App.Localization;
using YuukaDev.FactoryPlanner.App.Themes;

namespace YuukaDev.FactoryPlanner.App.Services;

/// <summary>設定のファイル（<c>settings.json</c>．BOM なしの UTF-8，字下げつき）の読み書き．</summary>
internal sealed class SettingsStore(AppPaths paths, AppLog log)
{
    private static readonly JsonWriterOptions WriterOptions = new()
    {
        Indented = true,
        // かな・漢字は \u にせず，そのまま書く（HTML に埋め込むものではないので，緩い方でよい）
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>
    /// 読む．無い・読めない・壊れているときは <see cref="AppSettings.Default"/>．変な値の項目は，その項目だけ既定にする．
    /// 例外を出さない．
    /// </summary>
    public AppSettings Load()
    {
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(paths.SettingsFile));
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                log.Error($"設定の中身の形が違うので，既定にします: {paths.SettingsFile}");
                return AppSettings.Default;
            }

            var language = ReadString(root, "language");
            var theme = ReadString(root, "theme");
            return new AppSettings(
                Loc.FromCode(language) is null ? null : language,
                ReadString(root, "lastDatasetFolder") is { Length: > 0 } folder ? folder : null,
                ReadRecentFiles(root),
                ReadWindow(root))
            {
                // 知らないテーマは，決めていない扱い（一覧の書き方にそろえて覚える）
                Theme = AppTheme.IsKnown(theme) ? AppTheme.Find(theme).Id : null,
            };
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            // まだ保存していないだけなので，ログは書かない
            return AppSettings.Default;
        }
        catch (Exception e)
        {
            log.Error($"設定が読めないので，既定にします: {paths.SettingsFile}（{e.Message.ReplaceLineEndings(" ")}）");
            return AppSettings.Default;
        }
    }

    /// <summary>
    /// 一時ファイル（<c>settings.json.tmp</c>）に書いてから置き換える．失敗しても例外を出さず，ログに書く．
    /// 窓の値が有限でないときは，窓の項目だけを書かない．
    /// </summary>
    public void Save(AppSettings settings)
    {
        var temporary = paths.SettingsFile + ".tmp";
        try
        {
            Directory.CreateDirectory(paths.Root);
            File.WriteAllBytes(temporary, Serialize(settings));
            File.Move(temporary, paths.SettingsFile, overwrite: true);
        }
        catch (Exception e)
        {
            log.Error($"設定を保存できませんでした: {paths.SettingsFile}", e);
            DeleteTemporary(temporary);
        }
    }

    // 置き換えられなかった一時ファイルは，残さない
    private static void DeleteTemporary(string temporary)
    {
        try
        {
            File.Delete(temporary);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // 消せなくてもよい（次の保存で上書きする）
        }
    }

    private static byte[] Serialize(AppSettings settings)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer, WriterOptions))
        {
            writer.WriteStartObject();
            writer.WriteString("language", settings.Language);
            writer.WriteString("theme", settings.Theme);
            writer.WriteString("lastDatasetFolder", settings.LastDatasetFolder);
            writer.WriteStartArray("recentFiles");
            foreach (var file in settings.RecentFiles)
            {
                writer.WriteStringValue(file);
            }

            writer.WriteEndArray();
            // 有限でない値（NaN，無限大）は JSON に書けない．窓の項目だけを落として，ほかの項目は保存する
            if (settings.Window is { IsFinite: true } window)
            {
                writer.WriteStartObject("window");
                writer.WriteNumber("left", window.Left);
                writer.WriteNumber("top", window.Top);
                writer.WriteNumber("width", window.Width);
                writer.WriteNumber("height", window.Height);
                writer.WriteBoolean("maximized", window.IsMaximized);
                writer.WriteEndObject();
            }

            writer.WriteEndObject();
        }

        return buffer.WrittenSpan.ToArray();
    }

    private static ImmutableList<string> ReadRecentFiles(JsonElement root)
    {
        if (!root.TryGetProperty("recentFiles", out var files) || files.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        return files.EnumerateArray()
            .Select(AsString)
            .OfType<string>()
            .Where(static file => file.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(AppSettings.MaxRecentFiles)
            .ToImmutableList();
    }

    private static WindowPlacement? ReadWindow(JsonElement root)
    {
        if (!root.TryGetProperty("window", out var window) || window.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        if (ReadNumber(window, "left") is not { } left
            || ReadNumber(window, "top") is not { } top
            || ReadNumber(window, "width") is not { } width
            || ReadNumber(window, "height") is not { } height
            || width < WindowPlacement.MinSize
            || height < WindowPlacement.MinSize)
        {
            return null;
        }

        var maximized = window.TryGetProperty("maximized", out var value) && value.ValueKind == JsonValueKind.True;
        return new WindowPlacement(left, top, width, height, maximized);
    }

    private static string? ReadString(JsonElement owner, string name) =>
        owner.TryGetProperty(name, out var value) ? AsString(value) : null;

    // 文字列でなければ null．片方だけのサロゲートの \u 書きは，文字にするところで例外になるので，これも null
    private static string? AsString(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        try
        {
            return value.GetString();
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    // 有限の数でなければ null（1e999 のような大きすぎる数も）
    private static double? ReadNumber(JsonElement owner, string name) =>
        owner.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number
            && value.TryGetDouble(out var number) && double.IsFinite(number)
            ? number
            : null;
}
