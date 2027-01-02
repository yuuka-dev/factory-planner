using System.ComponentModel;
using System.Globalization;
using YuukaDev.FactoryPlanner.DatasetFormat;

namespace YuukaDev.FactoryPlanner.App.Localization;

/// <summary>画面の文言．言語を変えると，結び付けている所が全部変わる．</summary>
public sealed class Loc : INotifyPropertyChanged
{
    private readonly Func<UiLanguage, string, string> _text;
    private UiLanguage _language;

    // 開いているデータセットの名前が入っている言語（分からなければ空）
    private string[] _datasetLanguages = [];

    // 名前を引くたびに選び直さないように，言語かデータセットの言語が変わったときだけ作る
    private string _dataLanguage;

    /// <summary>日本語で作る．</summary>
    public Loc()
        : this(UiLanguage.Japanese)
    {
    }

    /// <summary>言語を指定して作る．</summary>
    /// <param name="language">最初の言語．</param>
    public Loc(UiLanguage language)
        : this(language, Texts.Get)
    {
    }

    /// <summary>文言の引き方を指定して作る（壊れた訳のふるまいを，テストで確かめるため）．</summary>
    /// <param name="language">最初の言語．</param>
    /// <param name="text">言語と鍵から，文言を返す．</param>
    internal Loc(UiLanguage language, Func<UiLanguage, string, string> text)
    {
        _language = language;
        _text = text;
        _dataLanguage = FindDataLanguage();
    }

    /// <summary>XAML が使う 1 つ．裏側のクラスは，コンストラクタで受け取る（テストは自分の <see cref="Loc"/> を作る）．</summary>
    public static Loc Instance { get; } = new();

    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>言語が変わったあと（<see cref="PropertyChanged"/> を上げたあと）に上がる．</summary>
    public event Action? LanguageChanged;

    /// <summary>いまの言語．同じ値を入れたときは，何もしない．</summary>
    public UiLanguage Language
    {
        get => _language;
        set
        {
            if (_language == value)
            {
                return;
            }

            _language = value;

            // 知らせを受ける側が名前を引くので，先に作り直す
            _dataLanguage = FindDataLanguage();

            // "Item[]" は，添字への結び付けを全部作り直させる名前（System.Windows.Data.Binding.IndexerName と同じ）．
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Language)));
            LanguageChanged?.Invoke();
        }
    }

    /// <summary>
    /// データセットの名前を引く言語コード．開いているデータセットに画面の言語に合うものがあれば，その書き方のコード．
    /// 無ければ <c>en-US</c>（データセットの言語が分からない間は，日本語だけ <c>ja-JP</c>）．
    /// </summary>
    public string DataLanguage => _dataLanguage;

    /// <summary><see cref="DataLanguage"/> の文化（名前の並べ替えに使う）．文化として読めないコードなら，不変の文化．</summary>
    public CultureInfo DataCulture
    {
        get
        {
            try
            {
                return CultureInfo.GetCultureInfo(DataLanguage);
            }
            catch (ArgumentException)
            {
                // データセットのファイルに書いてある言語なので，何が来るか分からない（CultureNotFoundException もここ）
                return CultureInfo.InvariantCulture;
            }
        }
    }

    /// <summary>開いているデータセットの言語を教える．空なら，分からない扱いに戻る．</summary>
    /// <param name="languages">データセットの <c>languages</c>．</param>
    public void SetDatasetLanguages(IEnumerable<string> languages)
    {
        _datasetLanguages = [.. languages];
        _dataLanguage = FindDataLanguage();
    }

    /// <summary>鍵の，いまの言語の文言．無い鍵は，鍵そのもの．</summary>
    public string this[string key] => _text(Language, key);

    /// <summary>
    /// 鍵の文言に，引数を差し込む（<c>string.Format</c>．数の書き方は文化に依存しない）．
    /// 訳の差し込みの書き方が壊れていれば，英語の文言に差し込む．それも駄目なら，鍵を返す（画面を止めない）．
    /// </summary>
    /// <param name="key">鍵．</param>
    /// <param name="args">差し込む値．</param>
    public string Format(string key, params object?[] args) =>
        TryFormat(this[key], args) ?? TryFormat(_text(UiLanguage.English, key), args) ?? key;

    /// <summary>OS などの文化から言語を選ぶ（<see cref="UiLanguage.FromCulture"/>）．</summary>
    public static UiLanguage FromCulture(CultureInfo culture) => UiLanguage.FromCulture(culture.Name);

    /// <summary>設定に書く値（言語コード）．</summary>
    public static string ToCode(UiLanguage language) => language.Code;

    /// <summary><see cref="ToCode"/> の逆．知らないコードは null．</summary>
    public static UiLanguage? FromCode(string? code) => UiLanguage.FromCode(code);

    private static string? TryFormat(string format, object?[] args)
    {
        try
        {
            return string.Format(CultureInfo.InvariantCulture, format, args);
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private string FindDataLanguage()
    {
        // データセットの書き方のコードを返すと，名前はそのまま当たる（LocalizedNames.Resolve の速い道）
        if (LanguageMatch.Pick(Language.Code, _datasetLanguages) is { } matched)
        {
            return matched;
        }

        return _datasetLanguages.Length == 0 && Language == UiLanguage.Japanese ? "ja-JP" : "en-US";
    }
}
