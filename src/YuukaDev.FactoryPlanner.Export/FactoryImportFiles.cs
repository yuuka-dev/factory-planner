using System;
using System.Globalization;
using System.IO;
using System.Linq;
using YuukaDev.FactoryPlanner.DatasetFormat;

namespace YuukaDev.FactoryPlanner.Export;

/// <summary>囲った範囲を 1 回書き出した結果．</summary>
public sealed class FactoryImportResult
{
    /// <summary>結果を作る．</summary>
    public FactoryImportResult(string? path, int machines, int boxes, int links)
    {
        Path = path;
        Machines = machines;
        Boxes = boxes;
        Links = links;
    }

    /// <summary>書いたファイル．箱が 1 つも無くて書かなかったときは null．</summary>
    public string? Path { get; }

    /// <summary>箱にした機械の数（四角の中の，レシピを割り当てた機械．複数レシピの機械も 1 台）．</summary>
    public int Machines { get; }

    /// <summary>箱の数．</summary>
    public int Boxes { get; }

    /// <summary>線の数．</summary>
    public int Links { get; }
}

/// <summary>取り込みのファイルを，データセットのフォルダの下の <c>imports</c> に書く．</summary>
public static class FactoryImportFiles
{
    /// <summary>
    /// 新しいファイルの場所（<c>imports\yyyyMMdd-HHmmss-fff.json</c>．時刻は UTC）．
    /// 既にあれば，名前の後ろに <c>-2</c>，<c>-3</c>，… を付ける．フォルダもファイルも作らない．
    /// </summary>
    /// <param name="datasetFolder">データセットのフォルダ．</param>
    /// <param name="utcNow">書き出した時刻．UTC でなければ，UTC に直す．</param>
    /// <param name="exists">その場所にファイルがあるかを答える．</param>
    public static string NewFilePath(string datasetFolder, DateTime utcNow, Func<string, bool> exists)
    {
        var folder = Path.Combine(datasetFolder, FactoryImportFields.ImportsFolder);
        var stem = utcNow.ToUniversalTime().ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture);
        var path = Path.Combine(folder, stem + FactoryImportFields.FileExtension);
        for (var number = 2; exists(path); number++)
        {
            path = Path.Combine(folder,
                stem + "-" + number.ToString(CultureInfo.InvariantCulture) + FactoryImportFields.FileExtension);
        }

        return path;
    }

    /// <summary>
    /// 取り込みのファイルを書く．フォルダが無ければ作る．<see cref="AtomicFile"/> で書くので，
    /// アプリが書きかけの中身を読むことはない．失敗すれば例外を出すので，裏のスレッドから呼んで受ける．
    /// </summary>
    /// <returns>書いたファイルの場所．</returns>
    public static string Write(string datasetFolder, FactoryImportDto import, DateTime utcNow)
    {
        var path = NewFilePath(datasetFolder, utcNow, File.Exists);
        AtomicFile.WriteAllText(path, FactoryImportJsonWriter.Write(import));
        return path;
    }

    /// <summary>
    /// 囲った範囲をまとめて，箱が 1 つ以上あるときだけ書く．ゲームの型には触らないので，裏のスレッドから呼べる．
    /// </summary>
    /// <param name="selection">ゲームから読んだままの建物と口．</param>
    /// <param name="datasetFolder">データセットのフォルダ．</param>
    /// <param name="utcNow">書き出した時刻．</param>
    public static FactoryImportResult Export(RawSelection selection, string datasetFolder, DateTime utcNow)
    {
        var import = FactoryImportAssembler.Assemble(selection, utcNow);
        var machines = selection.Entities.Count(static entity =>
            entity.InArea && entity.Kind == RawEntityKind.Machine && entity.RecipeIds.Count > 0);
        var path = import.Boxes.Count >= 1 ? Write(datasetFolder, import, utcNow) : null;
        return new FactoryImportResult(path, machines, import.Boxes.Count, import.Links.Count);
    }
}
