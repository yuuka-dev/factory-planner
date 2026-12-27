namespace YuukaDev.FactoryPlanner.Core.Plans;

/// <summary>計画ファイルを開けなかった理由．</summary>
public enum PlanFileError
{
    /// <summary>JSON として読めない（根がオブジェクトでないものを含む）．</summary>
    BrokenJson,

    /// <summary>形式の版が新しい（アプリが古い）．</summary>
    NewerVersion,

    /// <summary>JSON ではあるが，中身がおかしい．</summary>
    InvalidContent,
}

/// <summary>計画ファイルを開けなかったことを表す例外．</summary>
public sealed class PlanFileException : Exception
{
    /// <summary>理由と説明を指定して作る．</summary>
    public PlanFileException(PlanFileError error, string message, Exception? innerException = null)
        : base(message, innerException) => Error = error;

    /// <summary>開けなかった理由．</summary>
    public PlanFileError Error { get; }
}
