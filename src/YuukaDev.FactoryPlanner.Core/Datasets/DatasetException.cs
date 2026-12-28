namespace YuukaDev.FactoryPlanner.Core.Datasets;

/// <summary>データセットを読めなかった理由．</summary>
public enum DatasetError
{
    /// <summary>フォルダか <c>dataset.json</c> が無い．</summary>
    NotFound,

    /// <summary>中身が読めない．</summary>
    Broken,

    /// <summary>形式の版が古い（ゲームで書き出し直す）．</summary>
    TooOld,

    /// <summary>形式の版が新しい（アプリが古い）．</summary>
    TooNew,
}

/// <summary>データセットを読めなかったことを表す例外．</summary>
public sealed class DatasetException : Exception
{
    /// <summary>理由と説明を指定して作る．</summary>
    public DatasetException(DatasetError error, string message, Exception? innerException = null)
        : base(message, innerException) => Error = error;

    /// <summary>読めなかった理由．</summary>
    public DatasetError Error { get; }
}
