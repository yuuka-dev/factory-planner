using System;
using System.Collections.Generic;
using System.Linq;
using YuukaDev.FactoryPlanner.DatasetFormat;

namespace YuukaDev.FactoryPlanner.Export;

/// <summary>
/// 書き出し MOD がゲームの画面に出す文言の表．言語の選び方は <see cref="LanguageMatch"/>．
/// 英語が元で，ほかの言語に無い鍵は，英語で出す．ゲームのログに書く文は，ここに入れない．
/// </summary>
public static class ModTexts
{
    /// <summary>道具の並びのボタンの名前．</summary>
    public const string Button = "button";

    /// <summary>書き出せたときの知らせ（<c>{0}</c> = 機械の数，<c>{1}</c> = 線の数）．</summary>
    public const string Exported = "exported";

    /// <summary>読めない建物があった．</summary>
    public const string PartlyUnread = "partlyUnread";

    /// <summary>上限で打ち切った．</summary>
    public const string Truncated = "truncated";

    /// <summary>知らせの，文と文の間に置くもの（前後の空白も含めて使う）．</summary>
    public const string Separator = "separator";

    /// <summary>範囲に，書き出すものが無かった．</summary>
    public const string NoMachines = "noMachines";

    /// <summary>書き出しに失敗した．</summary>
    public const string Failed = "failed";

    private const string English = "en";

    private static readonly string[] KeyList =
    {
        Button, Exported, PartlyUnread, Truncated, Separator, NoMachines, Failed,
    };

    // 言語ごとの表．並びは Languages の順（LanguageMatch は，合い方が同じなら，先のものを選ぶ）
    private static readonly (string Language, Dictionary<string, string> Table)[] Entries =
    {
        ("en", new()
        {
            [Button] = "Export to Factory Planner",
            [Exported] = "Exported to Factory Planner (machines: {0}, links: {1})",
            [PartlyUnread] = "Some buildings could not be read",
            [Truncated] = "Reading stopped at the limit",
            [Separator] = ". ",
            [NoMachines] = "No machine with a recipe in the selected area",
            [Failed] = "Export to Factory Planner failed. See the game log.",
        }),
        // 英語と違う文言が無いので，空（英語で出る）
        ("en-GB", new()),
        ("ca", new()
        {
            [Button] = "Exporta a Factory Planner",
            [Exported] = "Exportat a Factory Planner (màquines: {0}, enllaços: {1})",
            [PartlyUnread] = "No s'han pogut llegir alguns edificis",
            [Truncated] = "La lectura s'ha aturat al límit",
            [Separator] = ". ",
            [NoMachines] = "No hi ha cap màquina amb recepta a la zona seleccionada",
            [Failed] = "Ha fallat l'exportació a Factory Planner. Consulteu el registre del joc.",
        }),
        ("cs", new()
        {
            [Button] = "Export do Factory Planner",
            [Exported] = "Exportováno do Factory Planner (stroje: {0}, spoje: {1})",
            [PartlyUnread] = "Některé budovy se nepodařilo přečíst",
            [Truncated] = "Čtení se zastavilo na limitu",
            [Separator] = ". ",
            [NoMachines] = "Ve vybrané oblasti není žádný stroj s receptem",
            [Failed] = "Export do Factory Planner se nezdařil. Viz protokol hry.",
        }),
        ("de", new()
        {
            [Button] = "An Factory Planner exportieren",
            [Exported] = "An Factory Planner exportiert (Maschinen: {0}, Verbindungen: {1})",
            [PartlyUnread] = "Einige Gebäude konnten nicht gelesen werden",
            [Truncated] = "Lesen am Limit abgebrochen",
            [Separator] = ". ",
            [NoMachines] = "Keine Maschine mit Rezept im ausgewählten Bereich",
            [Failed] = "Export an Factory Planner fehlgeschlagen. Siehe Spielprotokoll.",
        }),
        ("es", new()
        {
            [Button] = "Exportar a Factory Planner",
            [Exported] = "Exportado a Factory Planner (máquinas: {0}, enlaces: {1})",
            [PartlyUnread] = "No se pudieron leer algunos edificios",
            [Truncated] = "La lectura se detuvo en el límite",
            [Separator] = ". ",
            [NoMachines] = "No hay máquinas con receta en la zona seleccionada",
            [Failed] = "Error al exportar a Factory Planner. Consulta el registro del juego.",
        }),
        ("et", new()
        {
            [Button] = "Ekspordi: Factory Planner",
            [Exported] = "Eksporditud: Factory Planner (masinaid: {0}, ühendusi: {1})",
            [PartlyUnread] = "Mõnda ehitist ei õnnestunud lugeda",
            [Truncated] = "Lugemine peatus piirmäära juures",
            [Separator] = ". ",
            [NoMachines] = "Valitud alal pole retseptiga masinaid",
            [Failed] = "Factory Planneri eksport ebaõnnestus. Vaata mängu logi.",
        }),
        ("fr", new()
        {
            [Button] = "Exporter vers Factory Planner",
            [Exported] = "Exporté vers Factory Planner (machines : {0}, liens : {1})",
            [PartlyUnread] = "Certains bâtiments n'ont pas pu être lus",
            [Truncated] = "Lecture arrêtée à la limite",
            [Separator] = ". ",
            [NoMachines] = "Aucune machine avec recette dans la zone sélectionnée",
            [Failed] = "Échec de l'exportation vers Factory Planner. Consultez le journal du jeu.",
        }),
        ("hu", new()
        {
            [Button] = "Export: Factory Planner",
            [Exported] = "Exportálva ide: Factory Planner (gépek: {0}, kapcsolatok: {1})",
            [PartlyUnread] = "Néhány épületet nem sikerült beolvasni",
            [Truncated] = "A beolvasás a korlátnál leállt",
            [Separator] = ". ",
            [NoMachines] = "A kijelölt területen nincs recepttel rendelkező gép",
            [Failed] = "Nem sikerült exportálni ide: Factory Planner. Lásd a játék naplóját.",
        }),
        ("it", new()
        {
            [Button] = "Esporta in Factory Planner",
            [Exported] = "Esportato in Factory Planner (macchine: {0}, collegamenti: {1})",
            [PartlyUnread] = "Impossibile leggere alcune strutture",
            [Truncated] = "Lettura interrotta al limite",
            [Separator] = ". ",
            [NoMachines] = "Nessuna macchina con ricetta nell'area selezionata",
            [Failed] = "Esportazione in Factory Planner non riuscita. Controlla il log del gioco.",
        }),
        ("ja", new()
        {
            [Button] = "Factory Planner へ書き出す",
            [Exported] = "機械 {0} 台・線 {1} 本を書き出しました",
            [PartlyUnread] = "一部の建物を読めませんでした",
            [Truncated] = "上限で打ち切りました",
            [Separator] = "．",
            [NoMachines] = "箱にできる機械がありません",
            [Failed] = "Factory Planner への書き出しに失敗しました．ゲームのログを見てください．",
        }),
        ("ko", new()
        {
            [Button] = "Factory Planner로 내보내기",
            [Exported] = "Factory Planner로 내보냈습니다 (기계: {0}, 연결선: {1})",
            [PartlyUnread] = "일부 건물을 읽지 못했습니다",
            [Truncated] = "한도에 도달하여 읽기를 중단했습니다",
            [Separator] = ". ",
            [NoMachines] = "선택한 영역에 제작법이 지정된 기계가 없습니다",
            [Failed] = "Factory Planner로 내보내지 못했습니다. 게임 로그를 확인하세요.",
        }),
        ("nb", new()
        {
            [Button] = "Eksporter til Factory Planner",
            [Exported] = "Eksportert til Factory Planner (maskiner: {0}, koblinger: {1})",
            [PartlyUnread] = "Noen bygninger kunne ikke leses",
            [Truncated] = "Lesingen stoppet ved grensen",
            [Separator] = ". ",
            [NoMachines] = "Ingen maskin med oppskrift i det valgte området",
            [Failed] = "Eksporten til Factory Planner mislyktes. Se spilloggen.",
        }),
        ("nl", new()
        {
            [Button] = "Exporteren naar Factory Planner",
            [Exported] = "Geëxporteerd naar Factory Planner (machines: {0}, verbindingen: {1})",
            [PartlyUnread] = "Sommige gebouwen konden niet worden gelezen",
            [Truncated] = "Lezen gestopt bij de limiet",
            [Separator] = ". ",
            [NoMachines] = "Geen machine met recept in het geselecteerde gebied",
            [Failed] = "Exporteren naar Factory Planner mislukt. Zie het spellogboek.",
        }),
        ("pl", new()
        {
            [Button] = "Eksport do Factory Planner",
            [Exported] = "Wyeksportowano do Factory Planner (maszyny: {0}, połączenia: {1})",
            [PartlyUnread] = "Nie udało się odczytać części budynków",
            [Truncated] = "Odczyt przerwano na limicie",
            [Separator] = ". ",
            [NoMachines] = "Brak maszyn z recepturą w zaznaczonym obszarze",
            [Failed] = "Eksport do Factory Planner nie powiódł się. Zobacz dziennik gry.",
        }),
        ("pt-BR", new()
        {
            [Button] = "Exportar para o Factory Planner",
            [Exported] = "Exportado para o Factory Planner (máquinas: {0}, ligações: {1})",
            [PartlyUnread] = "Não foi possível ler algumas construções",
            [Truncated] = "A leitura parou no limite",
            [Separator] = ". ",
            [NoMachines] = "Nenhuma máquina com receita na área selecionada",
            [Failed] = "Falha ao exportar para o Factory Planner. Veja o log do jogo.",
        }),
        ("ru", new()
        {
            [Button] = "Экспорт в Factory Planner",
            [Exported] = "Экспортировано в Factory Planner (установки: {0}, связи: {1})",
            [PartlyUnread] = "Часть построек прочитать не удалось",
            [Truncated] = "Чтение остановлено по достижении предела",
            [Separator] = ". ",
            [NoMachines] = "В выбранной области нет установок с рецептом",
            [Failed] = "Не удалось экспортировать в Factory Planner. См. журнал игры.",
        }),
        ("sv", new()
        {
            [Button] = "Exportera till Factory Planner",
            [Exported] = "Exporterat till Factory Planner (maskiner: {0}, kopplingar: {1})",
            [PartlyUnread] = "Vissa byggnader kunde inte läsas",
            [Truncated] = "Inläsningen stoppades vid gränsen",
            [Separator] = ". ",
            [NoMachines] = "Ingen maskin med recept i det markerade området",
            [Failed] = "Exporten till Factory Planner misslyckades. Se spelets logg.",
        }),
        ("tr", new()
        {
            [Button] = "Factory Planner'a aktar",
            [Exported] = "Factory Planner'a aktarıldı (makine: {0}, bağlantı: {1})",
            [PartlyUnread] = "Bazı binalar okunamadı",
            [Truncated] = "Okuma sınıra ulaşınca durdu",
            [Separator] = ". ",
            [NoMachines] = "Seçili alanda tarifi olan makine yok",
            [Failed] = "Factory Planner'a aktarma başarısız oldu. Oyun günlüğüne bakın.",
        }),
        ("uk", new()
        {
            [Button] = "Експорт у Factory Planner",
            [Exported] = "Експортовано у Factory Planner (установки: {0}, зв’язки: {1})",
            [PartlyUnread] = "Деякі будівлі не вдалося прочитати",
            [Truncated] = "Читання зупинено на граничній кількості",
            [Separator] = ". ",
            [NoMachines] = "У вибраній області немає установок із рецептом",
            [Failed] = "Не вдалося експортувати у Factory Planner. Див. журнал гри.",
        }),
        ("zh-Hans", new()
        {
            [Button] = "导出到 Factory Planner",
            [Exported] = "已导出到 Factory Planner（机器：{0}，连接线：{1}）",
            [PartlyUnread] = "部分建筑无法读取",
            [Truncated] = "已达上限，停止读取",
            [Separator] = "。",
            [NoMachines] = "所选区域内没有设定了配方的机器",
            [Failed] = "导出到 Factory Planner 失败。请查看游戏日志。",
        }),
        ("zh-Hant", new()
        {
            [Button] = "匯出到 Factory Planner",
            [Exported] = "已匯出到 Factory Planner（機器：{0}，連接線：{1}）",
            [PartlyUnread] = "部分建築物無法讀取",
            [Truncated] = "已達上限，停止讀取",
            [Separator] = "。",
            [NoMachines] = "選取範圍內沒有已設定配方的機器",
            [Failed] = "匯出到 Factory Planner 失敗。請查看遊戲記錄檔。",
        }),
    };

    /// <summary>表にある言語のコード．</summary>
    public static IReadOnlyList<string> Languages { get; } = Entries.Select(entry => entry.Language).ToArray();

    /// <summary>鍵の全部．</summary>
    public static IReadOnlyList<string> Keys => KeyList;

    /// <summary>言語の表にある分だけの文言．表に無い言語は，空．</summary>
    /// <param name="language"><see cref="Languages"/> のコード．</param>
    public static IReadOnlyDictionary<string, string> Table(string language)
    {
        foreach (var entry in Entries)
        {
            if (entry.Language == language)
            {
                return entry.Table;
            }
        }

        return new Dictionary<string, string>();
    }

    /// <summary>
    /// ゲームの言語の文言を返す．その言語に無ければ英語，英語にも無ければ鍵そのもの．
    /// </summary>
    /// <param name="cultureId">ゲームの言語（<c>ja-JP</c> など）．分からなければ <c>null</c>（英語になる）．</param>
    /// <param name="key">鍵．</param>
    public static string Get(string? cultureId, string key)
    {
        string? language = LanguageMatch.Pick(cultureId, Languages);
        if (language != null && Table(language).TryGetValue(key, out var text))
        {
            return text;
        }

        return Table(English).TryGetValue(key, out var fallback) ? fallback : key;
    }

    /// <summary>
    /// <see cref="Get"/> の文言に，引数を差し込む．差し込みで例外が出たら英語の文言に差し込み，それも駄目なら鍵を返す．
    /// </summary>
    /// <param name="cultureId">ゲームの言語．</param>
    /// <param name="key">鍵．</param>
    /// <param name="args">差し込む値．</param>
    public static string Format(string? cultureId, string key, params object[] args) =>
        TryFormat(Get(cultureId, key), args) ?? TryFormat(Get(null, key), args) ?? key;

    /// <summary>
    /// 書き出せたときの知らせを組み立てる．欠けがあるときは，成功の文のあとに足す．
    /// </summary>
    /// <param name="cultureId">ゲームの言語．</param>
    /// <param name="machines">機械の数．</param>
    /// <param name="links">線の数．</param>
    /// <param name="partlyUnread">読めない建物があった．</param>
    /// <param name="truncated">上限で打ち切った．</param>
    public static string ExportedNotice(string? cultureId, int machines, int links, bool partlyUnread, bool truncated)
    {
        string text = Format(cultureId, Exported, machines, links);
        if (partlyUnread)
        {
            text += Get(cultureId, Separator) + Get(cultureId, PartlyUnread);
        }

        if (truncated)
        {
            text += Get(cultureId, Separator) + Get(cultureId, Truncated);
        }

        return text;
    }

    private static string? TryFormat(string format, object[] args)
    {
        try
        {
            return string.Format(format, args);
        }
        catch (Exception)
        {
            // ゲームの中で呼ぶので，どの例外も外に出さない
            return null;
        }
    }
}
