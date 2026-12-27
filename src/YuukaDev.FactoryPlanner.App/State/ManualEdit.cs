using System.Collections.Immutable;
using YuukaDev.FactoryPlanner.Core.Plans;

namespace YuukaDev.FactoryPlanner.App.State;

/// <summary>手入力の箱の中身（編集の結果）．</summary>
/// <param name="Title">題．</param>
/// <param name="Inputs">入口の行．</param>
/// <param name="Outputs">出口の行．</param>
internal sealed record ManualEdit(string Title, ImmutableList<ManualItem> Inputs, ImmutableList<ManualItem> Outputs);
