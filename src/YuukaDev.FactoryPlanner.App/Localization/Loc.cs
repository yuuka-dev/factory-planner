using System.ComponentModel;
using System.Globalization;

namespace YuukaDev.FactoryPlanner.App.Localization;

/// <summary>画面の文言．言語を変えると，結び付けている所が全部変わる．</summary>
public sealed class Loc : INotifyPropertyChanged
{
    private UiLanguage _language;

    /// <summary>言語を指定して作る．</summary>
    /// <param name="language">最初の言語．</param>
    public Loc(UiLanguage language = UiLanguage.Japanese) => _language = language;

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

            // "Item[]" は，添字への結び付けを全部作り直させる名前（System.Windows.Data.Binding.IndexerName と同じ）．
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Language)));
            LanguageChanged?.Invoke();
        }
    }

    /// <summary>データセットの名前を引く言語コード（<c>ja-JP</c> / <c>en-US</c>）．</summary>
    public string DataLanguage => Language == UiLanguage.English ? "en-US" : "ja-JP";

    /// <summary>鍵の，いまの言語の文言．無い鍵は，鍵そのもの．</summary>
    public string this[string key] => Texts.Get(Language, key);

    /// <summary>鍵の文言に，引数を差し込む（<c>string.Format</c>．数の書き方は文化に依存しない）．</summary>
    /// <param name="key">鍵．</param>
    /// <param name="args">差し込む値．</param>
    public string Format(string key, params object?[] args) =>
        string.Format(CultureInfo.InvariantCulture, this[key], args);

    /// <summary>OS などの文化から言語を選ぶ．言語が <c>ja</c> なら日本語，ほかは英語．</summary>
    public static UiLanguage FromCulture(CultureInfo culture) =>
        culture.TwoLetterISOLanguageName == "ja" ? UiLanguage.Japanese : UiLanguage.English;

    /// <summary>設定に書く値（<c>ja</c> / <c>en</c>）．</summary>
    public static string ToCode(UiLanguage language) => language == UiLanguage.English ? "en" : "ja";

    /// <summary><see cref="ToCode"/> の逆．<c>ja</c> / <c>en</c> 以外は null．</summary>
    public static UiLanguage? FromCode(string? code) => code switch
    {
        "ja" => UiLanguage.Japanese,
        "en" => UiLanguage.English,
        _ => null,
    };
}
