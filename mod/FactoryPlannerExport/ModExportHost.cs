using System;
using Mafi;
using YuukaDev.FactoryPlanner.Export;

namespace YuukaDev.FactoryPlanner.ExportMod;

/// <summary>書き出しの進行（<see cref="ExportPump"/>）に，ゲームの側の仕事を渡す．どれも，メインスレッドから呼ばれる．</summary>
internal sealed class ModExportHost : IExportHost
{
    private readonly GameReader _reader;
    private readonly IconRenderer? _icons;

    /// <param name="reader">ゲームの値を読む係．</param>
    /// <param name="icons">絵を PNG にする係．用意できなかったときは null（アイコンは，どれも「絵が無い」になる）．</param>
    public ModExportHost(GameReader reader, IconRenderer? icons)
    {
        _reader = reader;
        _icons = icons;
    }

    public RawSnapshot ReadSnapshot() => _reader.Read();

    public byte[]? RenderIcon(string sourcePath) => _icons?.Render(sourcePath);

    public void Info(string message) => Log.Info(message);

    public void Error(Exception exception, string message) => Log.Exception(exception, message);
}
