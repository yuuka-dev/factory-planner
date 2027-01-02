namespace YuukaDev.FactoryPlanner.Core.Imports;

/// <summary>取り込みのファイルを読めなかった理由．</summary>
public enum FactoryImportError
{
    /// <summary>中身が読めない．</summary>
    Invalid,

    /// <summary>形式の版が新しい（アプリが古い）．</summary>
    TooNew,
}

/// <summary>取り込みのファイルを読めなかったことを表す例外．</summary>
public sealed class FactoryImportException : Exception
{
    /// <summary>理由と説明を指定して作る．</summary>
    public FactoryImportException(FactoryImportError reason, string message, Exception? innerException = null)
        : base(message, innerException) => Reason = reason;

    /// <summary>読めなかった理由．</summary>
    public FactoryImportError Reason { get; }
}
