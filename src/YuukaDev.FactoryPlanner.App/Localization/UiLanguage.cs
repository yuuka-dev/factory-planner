using YuukaDev.FactoryPlanner.DatasetFormat;

namespace YuukaDev.FactoryPlanner.App.Localization;

/// <summary>
/// 画面の言語 1 つ．1 つの言語に実体は 1 つ（<see cref="All"/> にあるもの）なので，参照で比べる．
/// ゲームが対応する言語と同じ 22 個で，文言は <c>Localization/Strings/{<see cref="Code"/>}.json</c> にある．
/// </summary>
public sealed class UiLanguage
{
    private const string DefaultFont = "Segoe UI";

    private UiLanguage(string code, string nativeName, string fontFamily = DefaultFont)
    {
        Code = code;
        NativeName = nativeName;
        FontFamily = fontFamily;
    }

    /// <summary>英語．文言の元で，合う言語が無いときの既定．</summary>
    public static UiLanguage English { get; } = new("en", "English");

    /// <summary>日本語．</summary>
    public static UiLanguage Japanese { get; } = new("ja", "日本語", "Noto Sans JP, Meiryo UI");

    /// <summary>選べる言語．画面の一覧に出す順（英語が先頭，あとはコードの順）．</summary>
    // 静的な値は書いた順に作られるので，English と Japanese より後ろに置く
    public static IReadOnlyList<UiLanguage> All { get; } =
    [
        English,
        new("en-GB", "English (UK)"),
        new("ca", "Català"),
        new("cs", "Čeština"),
        new("de", "Deutsch"),
        new("es", "Español"),
        new("et", "Eesti"),
        new("fr", "Français"),
        new("hu", "Magyar"),
        new("it", "Italiano"),
        Japanese,
        new("ko", "한국어", "Malgun Gothic, Segoe UI"),
        new("nb", "Norsk bokmål"),
        new("nl", "Nederlands"),
        new("pl", "Polski"),
        new("pt-BR", "Português (Brasil)"),
        new("ru", "Русский"),
        new("sv", "Svenska"),
        new("tr", "Türkçe"),
        new("uk", "Українська"),
        new("zh-Hans", "简体中文", "Microsoft YaHei UI, Segoe UI"),
        new("zh-Hant", "繁體中文", "Microsoft JhengHei UI, Segoe UI"),
    ];

    /// <summary>言語コード（BCP 47）．設定に書く値で，文言のファイルの名前．</summary>
    public string Code { get; }

    /// <summary>その言語で書いた，言語の名前．</summary>
    public string NativeName { get; }

    /// <summary>画面のフォントの並び．</summary>
    public string FontFamily { get; }

    /// <summary>コードが一致する言語（大文字・小文字は区別しない）．無ければ null．</summary>
    public static UiLanguage? FromCode(string? code) =>
        All.FirstOrDefault(language => string.Equals(language.Code, code, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// 文化の名前（<c>de-AT</c>，<c>zh-TW</c> など）にいちばん合う言語（決まりは <see cref="LanguageMatch"/>）．
    /// 合うものが無ければ英語．
    /// </summary>
    public static UiLanguage FromCulture(string? cultureName) =>
        FromCode(LanguageMatch.Pick(cultureName, All.Select(language => language.Code))) ?? English;

    /// <inheritdoc />
    public override string ToString() => Code;
}
