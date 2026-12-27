using System;
using Mafi;
using Mafi.Collections;
using Mafi.Core.Game;
using Mafi.Core.Mods;
using Mafi.Core.Prototypes;

namespace YuukaDev.FactoryPlanner.ExportMod;

/// <summary>
/// MOD の入口．いまは骨組みだけで，読み込まれたことをログに書く（書き出しの処理は，まだ入っていない）．
/// ゲームの状態は変えず，セーブにも何も残さない．
/// </summary>
public sealed class FactoryPlannerExportMod : IMod
{
    public ModManifest Manifest { get; }

    public ModJsonConfig JsonConfig { get; }

    public Option<IConfig> ModConfig { get; set; }

    // ゲームの状態には関わらない
    public bool IsUiOnly => true;

    public FactoryPlannerExportMod(ModManifest manifest)
    {
        Manifest = manifest;
        JsonConfig = new ModJsonConfig(this);
    }

    void IMod.RegisterPrototypes(ProtoRegistrator registrator)
    {
    }

    void IMod.RegisterDependencies(DependencyResolverBuilder depBuilder, ProtosDb protosDb, bool gameWasLoaded)
    {
    }

    void IMod.EarlyInit(DependencyResolver resolver)
    {
    }

    void IMod.MigrateJsonConfig(VersionSlim savedVersion, Dict<string, object> savedValues)
    {
    }

    void IMod.Initialize(DependencyResolver resolver, bool gameWasLoaded)
    {
        try
        {
            Log.Info("FactoryPlannerExport: 読み込まれました．");
        }
        catch (Exception)
        {
            // ログに書けなくても，ゲームは止めない
        }
    }

    public void Dispose()
    {
    }
}
