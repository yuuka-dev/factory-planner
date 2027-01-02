using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Mafi;
using Mafi.Base.Prototypes.Machines.PowerGenerators;
using Mafi.Collections.ImmutableCollections;
using Mafi.Collections.ReadonlyCollections;
using Mafi.Core;
using Mafi.Core.Buildings.Farms;
using Mafi.Core.Buildings.Settlements;
using Mafi.Core.Economy;
using Mafi.Core.Entities;
using Mafi.Core.Factory.Machines;
using Mafi.Core.Factory.NuclearReactors;
using Mafi.Core.Factory.Recipes;
using Mafi.Core.Game;
using Mafi.Core.Mods;
using Mafi.Core.Population;
using Mafi.Core.Products;
using Mafi.Core.PropertiesDb;
using Mafi.Core.Prototypes;
using Mafi.Localization;
using YuukaDev.FactoryPlanner.DatasetFormat;
using YuukaDev.FactoryPlanner.Export;

namespace YuukaDev.FactoryPlanner.ExportMod;

/// <summary>
/// ゲームの値を読んで，自前の入れ物（<see cref="RawSnapshot"/>）に写す．本体の建物・レシピ・製品の型に触るのは，ここだけ．
/// メインスレッドから呼ぶ．読むだけで，ゲームの状態は変えない．
/// </summary>
/// <remarks>
/// 本体の型に触る処理は，1 つずつ別のメソッドに分けて，インライン展開を止めてある．
/// 本体の更新でメンバーが無くなったときの例外は，それを使うメソッドを初めて呼ぶときに出るので，
/// 呼ぶ側の try で受けられるようにするため．
/// </remarks>
internal sealed class GameReader
{
    private readonly DependencyResolver _resolver;
    private readonly ImmutableArray<IMod> _allMods;
    private RawSnapshot _snapshot = new RawSnapshot();
    private Dictionary<string, RawProduct> _products = new Dictionary<string, RawProduct>(StringComparer.Ordinal);
    private Dictionary<string, ModManifest> _modsSeen = new Dictionary<string, ModManifest>(StringComparer.Ordinal);
    private List<string> _absoluteRecipes = new List<string>();
    private List<KeyValuePair<RawBuilding, Proto>> _costTargets = new List<KeyValuePair<RawBuilding, Proto>>();
    private bool _englishFailed;

    /// <param name="resolver">ゲームの部品を取り出す入口．</param>
    /// <param name="allMods">そのゲームで有効な MOD の一覧．受け取れていなければ，既定値のままでよい．</param>
    public GameReader(DependencyResolver resolver, ImmutableArray<IMod> allMods)
    {
        _resolver = resolver;
        _allMods = allMods;
    }

    /// <summary>
    /// いまのゲームの値を読む．機械を読めなければ，例外を出す（その回の書き出しをあきらめる）．
    /// ほかの項目は，読めなかったことを <see cref="RawSnapshot.Notes"/> に書いて続ける（ゲームのログにも書く）．
    /// </summary>
    public RawSnapshot Read()
    {
        _snapshot = new RawSnapshot();
        _products = new Dictionary<string, RawProduct>(StringComparer.Ordinal);
        _modsSeen = new Dictionary<string, ModManifest>(StringComparer.Ordinal);
        _absoluteRecipes = new List<string>();
        _costTargets = new List<KeyValuePair<RawBuilding, Proto>>();
        _englishFailed = false;

        ProtosDb protos = ResolveProtos();
        Step("ゲームの名前", ReadGameName);
        Step("ゲームの版", ReadGameVersion);
        Step("表示言語", ReadLanguage);
        ReadMachines(protos);
        Step("原子炉", () => ReadNuclearReactors(protos));
        Step("回転力で発電する建物", () => ReadElectricityGeneratorsFromMechPower(protos));
        Step("製品で発電する建物", () => ReadElectricityGeneratorsFromProduct(protos));
        Step("回転力を作る建物", () => ReadMechPowerGeneratorsFromProduct(protos));
        ReadFarming(protos);
        Step("建設コスト", ReadBuildCosts);
        ReadSettlement(protos);
        Step("入れなかった建物の一覧", () => NoteOtherBuildings(protos));
        Step("MOD の一覧", ReadMods);

        if (_absoluteRecipes.Count > 0)
        {
            _snapshot.Notes.Add("画面で 1 回ぶんの量を見せる印が付いたレシピ（量の計算には使っていない）: " + string.Join(", ", _absoluteRecipes));
        }

        _snapshot.Products.AddRange(_products.Values);
        return _snapshot;
    }

    private void Step(string what, Action read)
    {
        try
        {
            read();
        }
        catch (Exception ex)
        {
            _snapshot.Notes.Add(what + "を読めませんでした: " + ex.GetType().Name + ": " + ex.Message);
            LogFailure(ex, "FactoryPlannerExport: " + what + "を読めませんでした．この項目を欠いたまま書き出します．");
        }
    }

    // ゲームのログに書く．ログの呼び出しが例外を出しても，読み取りは止めない
    private static void LogFailure(Exception exception, string message)
    {
        try
        {
            Log.Exception(exception, message);
        }
        catch (Exception)
        {
            // ログに書けなくても，読み取りを続ける（何が読めなかったかは，Notes から報告に残る）
        }
    }

    // 例外ではない「取れなかった」を，ゲームのログに書く．ログの呼び出しが例外を出しても，読み取りは止めない
    private static void LogWarning(string message)
    {
        try
        {
            Log.Warning(message);
        }
        catch (Exception)
        {
            // ログに書けなくても，読み取りを続ける（Notes から報告に残る）
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private ProtosDb ResolveProtos() => _resolver.Resolve<ProtosDb>();

    // ゲームの名前．取れなければ null．取り込みの書き出し（SelectionTool）も同じ取り方をする（フォルダをずらさないため）
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static string? GameNameOf(DependencyResolver resolver)
    {
        Option<GameNameConfig> config = resolver.TryResolve<GameNameConfig>();
        return config.HasValue ? config.Value.GameName ?? "" : null;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void ReadGameName()
    {
        string? gameName = GameNameOf(_resolver);
        if (gameName != null)
        {
            _snapshot.GameName = gameName;
        }
        else
        {
            _snapshot.Notes.Add("ゲームの名前を取れませんでした（フォルダの名前は unknown になります）．");
            LogWarning("FactoryPlannerExport: ゲームの名前を取れませんでした．フォルダの名前は unknown になります．");
        }
    }

    // 版の文字列は定数．そのまま参照すると，ビルドしたときの値が焼き込まれるので，実行時に読む
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void ReadGameVersion() =>
        _snapshot.GameVersion = typeof(GameVersion).GetField("FULL_VERSION")?.GetValue(null) as string ?? "";

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void ReadLanguage() => _snapshot.Language = LocalizationManager.CurrentLangInfo.CultureInfoId ?? "";

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void ReadMachines(ProtosDb protos)
    {
        foreach (MachineProto proto in protos.All<MachineProto>())
        {
            if (!proto.IsAvailable)
            {
                continue;
            }

            RawBuilding building = NewBuilding(proto, proto.Costs.Workers, proto.IconPath);
            IIndexable<MachineRecipeBinding> bindings = proto.RecipeBindings;
            for (int i = 0; i < bindings.Count; i++)
            {
                if (bindings[i].Recipe.IsAvailable)
                {
                    building.Recipes.Add(ReadMachineRecipe(proto, bindings[i]));
                }
            }

            _snapshot.Buildings.Add(building);
        }
    }

    // 入れる入出力は，本体が画面に出す条件と同じにする（隠すものと，リサイクル品の出力を除く）．量には，その機械での倍率を掛ける
    [MethodImpl(MethodImplOptions.NoInlining)]
    private RawRecipe ReadMachineRecipe(MachineProto machine, MachineRecipeBinding binding)
    {
        RecipeProto recipe = binding.Recipe;
        string name = recipe.Strings.Name.TranslatedString ?? "";
        var raw = new RawRecipe
        {
            Id = recipe.Id.Value ?? "",
            Name = name,
            // ほとんどのレシピには名前が無い．名前の無いレシピには，英語の名前を取りに行かない
            EnglishName = name.Length == 0 ? null : English(recipe),
            IsUnlocked = recipe.IsUnlocked,
            DurationTicks = binding.Duration.Ticks,
            DestroyReason = recipe.ProductsDestroyReason.ToString(),
            ElectricityKw = machine.GetPowerRequired(recipe).Value,
        };

        foreach (RecipeInput input in recipe.AllInputs)
        {
            if (IsShownInput(input))
            {
                raw.Inputs.Add(Item(input.Product, (long)input.Quantity.Value * binding.Multiplier));
            }
        }

        ProductProto? recyclables = RecyclablesOf(recipe);
        foreach (RecipeOutput output in recipe.AllOutputs)
        {
            if (IsShownOutput(output, recyclables))
            {
                raw.Outputs.Add(Item(output.Product, (long)output.Quantity.Value * binding.Multiplier));
            }
        }

        return raw;
    }

    // データセットに入れる入出力の決まり．取り込みの書き出し（SelectionReader）も同じものを使う（アプリで ID が合うように）
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static bool IsShownInput(RecipeInput input) => !input.HideInUi;

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static ProductProto? RecyclablesOf(RecipeProto recipe) => recipe.RecyclablesOutput.ValueOrNull?.Product;

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static bool IsShownOutput(RecipeOutput output, ProductProto? recyclables) =>
        !output.HideInUi && output.Product != recyclables;

    // 発電まわりは，型ごとにメソッドを分ける．1 つのメソッドに型への参照が並ぶと，
    // 本体の更新で型が 1 つ無くなっただけで，JIT の時点でまとめて失敗するため
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void ReadNuclearReactors(ProtosDb protos)
    {
        foreach (NuclearReactorProto reactor in protos.All<NuclearReactorProto>())
        {
            IIndexable<IRecipeForUi> recipes = reactor.Recipes;
            var list = new List<IRecipeForUi>();
            for (int i = 0; i < recipes.Count; i++)
            {
                list.Add(recipes[i]);
            }

            AddUiBuilding(reactor, list);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void ReadElectricityGeneratorsFromMechPower(ProtosDb protos)
    {
        foreach (ElectricityGeneratorFromMechPowerProto generator in protos.All<ElectricityGeneratorFromMechPowerProto>())
        {
            AddUiBuilding(generator, new IRecipeForUi[] { generator.Recipe });
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void ReadElectricityGeneratorsFromProduct(ProtosDb protos)
    {
        foreach (ElectricityGeneratorFromProductProto generator in protos.All<ElectricityGeneratorFromProductProto>())
        {
            AddUiBuilding(generator, new IRecipeForUi[] { generator.Recipe });
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void ReadMechPowerGeneratorsFromProduct(ProtosDb protos)
    {
        foreach (MechPowerGeneratorFromProductProto turbine in protos.All<MechPowerGeneratorFromProductProto>())
        {
            AddUiBuilding(turbine, new IRecipeForUi[] { turbine.Recipe });
        }
    }

    // 機械以外の建物は，画面用のレシピから取る．解放済みかどうかは，建物と同じにする
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AddUiBuilding(Proto proto, IEnumerable<IRecipeForUi> recipes)
    {
        if (!proto.IsAvailable)
        {
            return;
        }

        int workers = proto is IEntityProto entity ? entity.Costs.Workers : 0;
        string? iconPath = proto is IProtoWithIcon withIcon ? withIcon.IconPath : null;
        int consumedKw = proto is IProtoWithPowerConsumption consumer ? consumer.ElectricityConsumed.Value : 0;
        RawBuilding building = NewBuilding(proto, workers, iconPath);

        foreach (IRecipeForUi recipe in recipes)
        {
            RecipeProto? source = recipe.SourceRecipe.ValueOrNull;
            string name = source == null ? "" : source.Strings.Name.TranslatedString ?? "";
            var raw = new RawRecipe
            {
                Id = recipe.Id.Value ?? "",
                Name = name,
                EnglishName = source == null || name.Length == 0 ? null : English(source),
                IsUnlocked = building.IsUnlocked,
                DurationTicks = recipe.Duration.Ticks,
                DestroyReason = source == null ? "" : source.ProductsDestroyReason.ToString(),
                ElectricityKw = consumedKw,
            };

            foreach (RecipeInput input in recipe.AllUserVisibleInputs)
            {
                raw.Inputs.Add(Item(input.Product, input.Quantity.Value));
            }

            foreach (RecipeOutput output in recipe.AllUserVisibleOutputs)
            {
                raw.Outputs.Add(Item(output.Product, output.Quantity.Value));
            }

            if (recipe.DoNotNormalize)
            {
                _absoluteRecipes.Add(building.Id + "/" + raw.Id);
            }

            building.Recipes.Add(raw);
        }

        _snapshot.Buildings.Add(building);
    }

    // 画面用のレシピを持つのに，読んでいない建物の型と数を，報告に残す
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void NoteOtherBuildings(ProtosDb protos)
    {
        var counts = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (Proto proto in protos.All<Proto>())
        {
            bool hasUiRecipes = proto is IProtoWithUiRecipes || proto is IProtoWithUiRecipe;
            bool isRead = proto is MachineProto || proto is NuclearReactorProto || proto is ElectricityGeneratorFromMechPowerProto
                || proto is ElectricityGeneratorFromProductProto || proto is MechPowerGeneratorFromProductProto
                || proto is FarmProto || proto is AnimalFarmProto || proto is SettlementModuleProto || proto is HospitalProto
                || proto is SettlementTransformerProto || proto is SettlementIspModuleProto;
            if (!hasUiRecipes || isRead || !proto.IsAvailable)
            {
                continue;
            }

            string name = proto.GetType().Name;
            counts.TryGetValue(name, out int count);
            counts[name] = count + 1;
        }

        if (counts.Count > 0)
        {
            _snapshot.Notes.Add("画面用のレシピを持つが，入れていない建物の型: " + string.Join(", ", counts.Select(pair => pair.Key + "×" + pair.Value)));
        }
    }

    // 有効な MOD の全部（本体と DLC を含む）．一覧を受け取れていなければ，読んだ建物と製品から集める
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void ReadMods()
    {
        if (_allMods.IsValid && _allMods.Length > 0)
        {
            foreach (IMod mod in _allMods)
            {
                AddMod(mod.Manifest);
            }

            return;
        }

        _snapshot.Notes.Add("MOD の一覧は，読んだ建物と製品から集めました（何も足していない MOD は出ません）．");
        foreach (ModManifest manifest in _modsSeen.Values.OrderBy(manifest => manifest.Id, StringComparer.Ordinal))
        {
            AddMod(manifest);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AddMod(ModManifest manifest) =>
        _snapshot.Mods.Add(new RawMod
        {
            Id = manifest.Id ?? "",
            DisplayName = manifest.DisplayName ?? "",
            Version = manifest.Version.ToString(),
            Kind = manifest.IsCoreMod ? DatasetFields.ModKindCore
                : manifest.IsDlcMod ? DatasetFields.ModKindDlc
                : manifest.IsThirdParty ? DatasetFields.ModKindThirdParty
                : "",
        });

    [MethodImpl(MethodImplOptions.NoInlining)]
    private RawBuilding NewBuilding(Proto proto, int workers, string? iconPath)
    {
        var building = new RawBuilding
        {
            Id = proto.Id.Value ?? "",
            ModId = ModIdOf(proto),
            IconPath = iconPath,
            IsUnlocked = proto.IsUnlockedAndAvailable,
            Workers = workers,
            Name = proto.Strings.Name.TranslatedString ?? "",
            EnglishName = English(proto),
        };
        _costTargets.Add(new KeyValuePair<RawBuilding, Proto>(building, proto));
        return building;
    }

    // 建設コストは，建物を読み終えてからまとめて読む．ここで失敗しても，建物とレシピは残る（コストは「不明」のまま）
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void ReadBuildCosts()
    {
        Percent multiplier = ReadConstructionCostMultiplier();
        int failed = 0;
        Exception? first = null;
        foreach (KeyValuePair<RawBuilding, Proto> target in _costTargets)
        {
            try
            {
                target.Key.BuildCost = ReadBuildCost(target.Value, multiplier);
            }
            catch (Exception ex)
            {
                target.Key.BuildCost = null;
                failed++;
                first ??= ex;
            }
        }

        // 本体の更新でメンバーが変わると，全部の建物で同じ例外が出る．原因を追えるように，最初の 1 件だけを残す
        if (first != null)
        {
            _snapshot.Notes.Add("建設コストを読めなかった建物: " + failed + " 件（コストは不明のまま書き出した）．最初の例外: "
                + first.GetType().Name + ": " + first.Message);
            LogFailure(first, "FactoryPlannerExport: 建設コストを読めなかった建物が " + failed + " 件あります．コストを欠いたまま書き出します．");
        }
    }

    // そのゲームの難易度の設定で決まる，建設コストの倍率．建設メニューに出る数字と合わせるために掛ける
    [MethodImpl(MethodImplOptions.NoInlining)]
    private Percent ReadConstructionCostMultiplier() =>
        _resolver.Resolve<IPropertiesDb>().GetProperty(IdsCore.PropertyIds.ConstructionCostsMultiplier).Value;

    // 建物でないもの（コストを持たないもの）は null（不明）．ただで建つなら空のリスト
    [MethodImpl(MethodImplOptions.NoInlining)]
    private List<RawItem>? ReadBuildCost(Proto proto, Percent multiplier)
    {
        if (!(proto is EntityProto entity))
        {
            return null;
        }

        AssetValue cost = entity.GetConstructionCost(multiplier);
        var items = new List<RawItem>();
        foreach (ProductQuantity quantity in cost.Products)
        {
            if (quantity.Quantity.Value > 0)
            {
                items.Add(Item(quantity.Product, quantity.Quantity.Value));
            }
        }

        return items;
    }

    // ----- 集落 -----

    // 集落のデータは，部分ごとに読む．どれかが読めなくても，ほかの部分と，建物・レシピは残る
    private void ReadSettlement(ProtosDb protos)
    {
        var settlement = new RawSettlement();
        _snapshot.Settlement = settlement;
        Step("集落の需要", () => ReadPopNeeds(protos, settlement));
        Step("食料", () => ReadFoods(protos, settlement));
        Step("集落の施設", () => ReadSettlementModules(protos, settlement));
        Step("集落の変電所", () => ReadSettlementTransformers(protos, settlement));
        Step("集落の計算力の施設", () => ReadSettlementIspModules(protos, settlement));
        Step("病院", () => ReadHospitals(protos, settlement));
        Step("住宅", () => ReadHousing(protos, settlement));
        Step("集落のごみ", () => ReadLandfill(settlement));
        Step("集落の今の人口", () => ReadCurrentPopulation(settlement));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void ReadPopNeeds(ProtosDb protos, RawSettlement settlement)
    {
        IPropertiesDb properties = _resolver.Resolve<IPropertiesDb>();
        foreach (PopNeedProto need in protos.All<PopNeedProto>())
        {
            settlement.Needs.Add(new RawPopNeed
            {
                Id = need.Id.Value ?? "",
                Name = need.Strings.Name.TranslatedString ?? "",
                EnglishName = English(need),
                Kind = need.IsFoodNeed ? "food" : need.IsHealthcareNeed ? "healthcare" : "other",
                Unity = ToDecimal(need.Unity.Value),
                ConsumptionMultiplier = MultiplierOf(properties, need.ConsumptionMultiplierProperty),
                UnityMultiplier = MultiplierOf(properties, need.UnityMultiplierProperty),
            });
        }
    }

    // 倍率の指定が無い需要は，等倍
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static decimal MultiplierOf(IPropertiesDb properties, PropertyId<Percent>? id) =>
        id.HasValue ? Ratio(properties.GetProperty(id.Value).Value) : 1m;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void ReadFoods(ProtosDb protos, RawSettlement settlement)
    {
        foreach (FoodCategoryProto category in protos.All<FoodCategoryProto>())
        {
            settlement.FoodCategories.Add(new RawFoodCategory
            {
                Id = category.Id.Value ?? "",
                Name = category.Strings.Name.TranslatedString ?? "",
                EnglishName = English(category),
                HasHealthBenefit = category.HasHealthBenefit,
            });
        }

        foreach (FoodProto food in protos.All<FoodProto>())
        {
            if (!food.Product.IsAvailable)
            {
                continue;
            }

            settlement.Foods.Add(new RawFood
            {
                ProductId = Item(food.Product, 0).ProductId,
                CategoryId = food.FoodCategory.Id.Value ?? "",

                // 100 人が 1 か月（30 日）に食べる量．倍率は掛けない
                PerHundredPopsPerMonth = ToDecimal(food.GetConsumedQuantityFromPopDays(100 * 30, Percent.Hundred).Value),
                Unity = ToDecimal(food.GetUnityProvided(Percent.Hundred).Value),
            });
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void ReadSettlementModules(ProtosDb protos, RawSettlement settlement)
    {
        foreach (SettlementModuleProto module in protos.All<SettlementModuleProto>())
        {
            if (!module.IsAvailable)
            {
                continue;
            }

            // 1 人あたりの量は小さいので，1 万人ぶんを求めて割る
            ProductProto input = module.InputProduct;
            var raw = new RawSettlementModule
            {
                Id = module.Id.Value ?? "",
                ModId = ModIdOf(module),
                IconPath = module.IconPath,
                IsUnlocked = module.IsUnlockedAndAvailable,
                Name = module.Strings.Name.TranslatedString ?? "",
                EnglishName = English(module),
                NeedId = module.PopsNeed.Id.Value ?? "",
                InputProductId = Item(input, 0).ProductId,
                InputIsElectricity = input.Id == IdsCore.Products.Electricity,
                InputPerPopPerMonth = PerPop(module.GetConsumedPerPopPerMonth(PopsForRates, Percent.Hundred)),
            };

            ProductProto? output = module.OutputProduct.ValueOrNull;
            if (output != null)
            {
                raw.OutputProductId = Item(output, 0).ProductId;
                raw.OutputPerPopPerMonth = PerPop(module.GetProducedPerPopPerMonth(PopsForRates, Percent.Hundred));
            }

            settlement.Modules.Add(raw);
        }
    }

    // 電力の需要を満たす施設．量は，1 人あたりの kW
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void ReadSettlementTransformers(ProtosDb protos, RawSettlement settlement)
    {
        foreach (SettlementTransformerProto transformer in protos.All<SettlementTransformerProto>())
        {
            if (!transformer.IsAvailable)
            {
                continue;
            }

            settlement.Modules.Add(new RawSettlementModule
            {
                Id = transformer.Id.Value ?? "",
                ModId = ModIdOf(transformer),
                IconPath = transformer.IconPath,
                IsUnlocked = transformer.IsUnlockedAndAvailable,
                Name = transformer.Strings.Name.TranslatedString ?? "",
                EnglishName = English(transformer),
                NeedId = transformer.PopsNeed.Id.Value ?? "",
                InputIsElectricity = true,
                InputPerPopPerMonth = PerPop(transformer.GetPowerRequired(PopsForRates, Percent.Hundred)),
            });
        }
    }

    // 計算力の需要を満たす施設．量は，1 人あたりの計算力
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void ReadSettlementIspModules(ProtosDb protos, RawSettlement settlement)
    {
        Option<ProductProto> computing = protos.Get<ProductProto>(IdsCore.Products.Computing);
        if (computing.IsNone)
        {
            return;
        }

        foreach (SettlementIspModuleProto module in protos.All<SettlementIspModuleProto>())
        {
            if (!module.IsAvailable)
            {
                continue;
            }

            settlement.Modules.Add(new RawSettlementModule
            {
                Id = module.Id.Value ?? "",
                ModId = ModIdOf(module),
                IconPath = module.IconPath,
                IsUnlocked = module.IsUnlockedAndAvailable,
                Name = module.Strings.Name.TranslatedString ?? "",
                EnglishName = English(module),
                NeedId = module.PopsNeed.Id.Value ?? "",
                InputProductId = Item(computing.Value, 0).ProductId,
                InputPerPopPerMonth = PerPop(module.GetComputingRequired(PopsForRates, Percent.Hundred)),
            });
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void ReadHospitals(ProtosDb protos, RawSettlement settlement)
    {
        foreach (HospitalProto hospital in protos.All<HospitalProto>())
        {
            if (!hospital.IsAvailable)
            {
                continue;
            }

            var raw = new RawHospital
            {
                Id = hospital.Id.Value ?? "",
                ModId = ModIdOf(hospital),
                IconPath = hospital.IconPath,
                IsUnlocked = hospital.IsUnlockedAndAvailable,
                Name = hospital.Strings.Name.TranslatedString ?? "",
                EnglishName = English(hospital),
                NeedId = hospital.PopsNeed.Id.Value ?? "",
                PerHundredPopsPerMonth = ToDecimal(hospital.GetSuppliesConsumedQuantityFromPopDays(100 * 30, Percent.Hundred).Value),
            };
            foreach (ProductProto supply in hospital.SupportedProducts)
            {
                raw.SupplyProductIds.Add(Item(supply, 0).ProductId);
            }

            settlement.Hospitals.Add(raw);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void ReadHousing(ProtosDb protos, RawSettlement settlement)
    {
        foreach (SettlementHousingModuleProto housing in protos.All<SettlementHousingModuleProto>())
        {
            if (!housing.IsAvailable)
            {
                continue;
            }

            var raw = new RawHousing
            {
                Id = housing.Id.Value ?? "",
                ModId = ModIdOf(housing),
                IconPath = housing.IconPath,
                IsUnlocked = housing.IsUnlockedAndAvailable,
                Name = housing.Strings.Name.TranslatedString ?? "",
                EnglishName = English(housing),
                Capacity = housing.Capacity,
            };
            foreach (KeyValuePair<PopNeedProto, Percent> increase in housing.NeedsIncreases)
            {
                raw.NeedsIncreases.Add(new RawNeedIncrease
                {
                    NeedId = increase.Key.Id.Value ?? "",
                    Percent = Ratio(increase.Value) * 100m,
                });
            }

            foreach (KeyValuePair<ImmutableArray<PopNeedProto>, Percent> increase in housing.UnityIncreases)
            {
                var unity = new RawUnityIncrease { Percent = Ratio(increase.Value) * 100m };
                foreach (PopNeedProto need in increase.Key)
                {
                    unity.NeedIds.Add(need.Id.Value ?? "");
                }

                raw.UnityIncreases.Add(unity);
            }

            settlement.Housing.Add(raw);
        }
    }

    // ごみの基本の量は，いまある集落から読む（難易度の設定を反映した値）．集落が無ければ，不明のまま
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void ReadLandfill(RawSettlement settlement)
    {
        Option<ProductProto> waste = _resolver.Resolve<ProtosDb>().Get<ProductProto>(IdsCore.Products.Waste);
        if (waste.HasValue)
        {
            settlement.LandfillProductId = Item(waste.Value, 0).ProductId;
        }

        foreach (Settlement live in _resolver.Resolve<SettlementsManager>().Settlements)
        {
            settlement.LandfillPerPopPerMonth = decimal.Round(ToDecimal(live.BaseLandfillPerPopPerDay.Value) * 30m, 6);
            return;
        }
    }

    // 書き出すときの，全集落の人口の合計
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void ReadCurrentPopulation(RawSettlement settlement) =>
        settlement.CurrentPopulation = _resolver.Resolve<SettlementsManager>().GetTotalPopulation();

    // ----- 農場・作物・畜産 -----

    // 建設コストの読み取りより前に呼ぶ（農場も，建設コストを読む対象に入れるため）
    private void ReadFarming(ProtosDb protos)
    {
        var farming = new RawFarming();
        _snapshot.Farming = farming;
        Step("作物", () => ReadCrops(protos, farming));
        Step("農場", () => ReadFarms(protos, farming));
        Step("肥料", () => ReadFertilizers(protos, farming));
        Step("畜産の建物", () => ReadAnimalFarms(protos, farming));
        Step("農場の定数と倍率", () => ReadFarmingConstants(farming));
        Step("設置済みの農場の見積もり", ReadLiveFarmEstimates);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void ReadCrops(ProtosDb protos, RawFarming farming)
    {
        foreach (CropProto crop in protos.All<CropProto>())
        {
            if (!crop.IsAvailable)
            {
                continue;
            }

            farming.Crops.Add(new RawCrop
            {
                Id = crop.Id.Value ?? "",
                ModId = ModIdOf(crop),
                IconPath = crop.IconPath,
                IsUnlocked = crop.IsUnlockedAndAvailable,
                Name = crop.Strings.Name.TranslatedString ?? "",
                EnglishName = English(crop),
                ProductId = HasNoProduct(crop) ? null : Item(crop.ProductProduced.Product, 0).ProductId,
                DaysToGrow = crop.DaysToGrow,
                MinFertilityPercent = Ratio(crop.MinFertilityToStartGrowth) * 100m,
                RequiresGreenhouse = crop.RequiresGreenhouse,
            });
        }
    }

    // 何もとれない作物か（休ませる枠と，肥沃度を戻すための作物）
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool HasNoProduct(CropProto crop) => crop.IsEmptyCrop || crop.ProductProduced.Product.IsPhantom;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void ReadFarms(ProtosDb protos, RawFarming farming)
    {
        foreach (FarmProto farm in protos.All<FarmProto>())
        {
            if (!farm.IsAvailable)
            {
                continue;
            }

            var raw = new RawFarm
            {
                Building = NewBuilding(farm, farm.Costs.Workers, farm.IconPath),
                IsGreenhouse = farm.IsGreenhouse,
                HasIrrigationAndFertilizer = farm.HasIrrigationAndFertilizerSupport,
                FertilityReplenishPercentPerDay = Ratio(farm.FertilityReplenishPerDay) * 100m,
                YieldMultiplierPercent = Ratio(farm.YieldMultiplier) * 100m,
                DemandsMultiplierPercent = Ratio(farm.DemandsMultiplier) * 100m,
                WaterProductId = Item(farm.WaterCollectedPerDay.Product, 0).ProductId,
                RainWaterPerDay = ToDecimal(farm.WaterCollectedPerDay.Quantity.Value),
                EvaporationPerDay = ToDecimal(farm.WaterEvaporationPerDay.Value),
            };
            foreach (CropProto crop in protos.All<CropProto>())
            {
                if (!crop.IsAvailable || (crop.RequiresGreenhouse && !farm.IsGreenhouse))
                {
                    continue;
                }

                raw.Crops.Add(new RawFarmCrop
                {
                    CropId = crop.Id.Value ?? "",
                    Yield = HasNoProduct(crop) ? 0m : ToDecimal(crop.GetProductProduced(farm).Quantity.Value),
                    WaterPerDay = ToDecimal(crop.GetConsumedWaterPerDay(farm).Value),
                    FertilityPercentPerDay = Ratio(crop.GetConsumedFertilityPerDay(farm)) * 100m,
                });
            }

            farming.Farms.Add(raw);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void ReadFertilizers(ProtosDb protos, RawFarming farming)
    {
        foreach (ProductProto product in protos.All<ProductProto>())
        {
            if (!product.IsAvailable || !product.TryGetParam(out FertilizerProductParam param))
            {
                continue;
            }

            farming.Fertilizers.Add(new RawFertilizer
            {
                ProductId = Item(product, 0).ProductId,
                FertilityPercentPerQuantity = Ratio(param.FertilityPerQuantity) * 100m,
                MaxFertilityPercent = Ratio(param.MaxFertility) * 100m,
            });
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void ReadAnimalFarms(ProtosDb protos, RawFarming farming)
    {
        foreach (AnimalFarmProto farm in protos.All<AnimalFarmProto>())
        {
            if (!farm.IsAvailable)
            {
                continue;
            }

            var raw = new RawAnimalFarm
            {
                Building = NewBuilding(farm, farm.Costs.Workers, farm.IconPath),
                Capacity = farm.AnimalsCapacity,
                FoodProductId = Item(farm.FoodPerAnimalPerMonth.Product, 0).ProductId,
                FoodPerAnimalPerMonth = ToDecimal(farm.FoodPerAnimalPerMonth.Quantity.Value),
                WaterProductId = Item(farm.WaterPerAnimalPerMonth.Product, 0).ProductId,
                WaterPerAnimalPerMonth = ToDecimal(farm.WaterPerAnimalPerMonth.Quantity.Value),
                CarcassProductId = Item(farm.CarcassProto, 0).ProductId,
                CarcassPerAnimal = ToDecimal(farm.CarcassMultiplier),
                BornPer100PerMonth = ToDecimal(farm.AnimalsBornPer100AnimalsPerMonth),
            };
            if (farm.ProducedPerAnimalPerMonth.HasValue)
            {
                PartialProductQuantity produced = farm.ProducedPerAnimalPerMonth.Value;
                raw.ProducedProductId = Item(produced.Product, 0).ProductId;
                raw.ProducedPerAnimalPerMonth = ToDecimal(produced.Quantity.Value);
            }

            farming.AnimalFarms.Add(raw);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void ReadFarmingConstants(RawFarming farming)
    {
        farming.SameCropFertilityPenaltyPercent = Ratio(Farm.FERTILITY_PENALTY_FOR_SAME_CROP) * 100m;
        farming.ReplenishAbove100Percent = Ratio(Farm.FERTILITY_REPLENISH_MULT_WHEN_ABOVE_100) * 100m;
        farming.CropDemandAbove100Percent = Ratio(Farm.CROP_FERTILITY_DEMAND_MULT_WHEN_FERTILITY_ABOVE_100) * 100m;
        farming.CropSlots = Farm.CROP_SLOTS_COUNT;

        IPropertiesDb properties = _resolver.Resolve<IPropertiesDb>();
        farming.YieldMultiplierPercent = Ratio(properties.GetProperty(IdsCore.PropertyIds.FarmYieldMultiplier).Value) * 100m;
        farming.WaterMultiplierPercent =
            Ratio(properties.GetProperty(IdsCore.PropertyIds.FarmWaterConsumptionMultiplier).Value) * 100m;
    }

    // 設置済みの農場について，ゲームが出している見積もりを，報告のファイルに書く（計算の式を確かめるため．データには入れない）
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void ReadLiveFarmEstimates()
    {
        int written = 0;
        foreach (Farm farm in _resolver.Resolve<IEntitiesManager>().GetAllEntitiesOfType<Farm>())
        {
            if (written >= MaxLiveFarmNotes)
            {
                break;
            }

            var crops = new List<string>();
            foreach (Option<CropProto> slot in farm.Schedule)
            {
                crops.Add(slot.HasValue ? slot.Value.Id.Value ?? "" : "-");
            }

            var yields = new List<string>();
            foreach (ProductQuantity yield in farm.AvgYieldPerYear)
            {
                yields.Add((yield.Product.Id.Value ?? "") + "=" + Number(yield.Quantity.Value));
            }

            _snapshot.Notes.Add("農場の見積もり: " + (farm.Prototype.Id.Value ?? "")
                + " 作付け=[" + string.Join(",", crops) + "]"
                + " 肥沃度=" + Number(Ratio(farm.Fertility) * 100m)
                + " 目標=" + Number(Ratio(farm.FertilityTargetValue) * 100m)
                + " 自然のつり合い=" + Number(Ratio(farm.NaturalFertilityEquilibrium) * 100m)
                + " 自然に戻る/日=" + Number(Ratio(farm.NaturalReplenishPerDay) * 100m)
                + " 肥料で要る/日=" + Number(Ratio(farm.FertilityNeededPerDay) * 100m)
                + " 肥料の上限=" + Number(Ratio(farm.MaxFertilityProvidedByFertilizer) * 100m)
                + " 水/月=" + Number(ToDecimal(farm.AvgWaterNeedPerMonth.Value))
                + " 一巡の日数=" + farm.TotalRotationDurationDays
                + " 収量/年=[" + string.Join(",", yields) + "]");
            written++;
        }
    }

    private const int MaxLiveFarmNotes = 40;

    private static string Number(decimal value) => value.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture);

    private const int PopsForRates = 10000;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static decimal PerPop(PartialQuantity forManyPops) =>
        decimal.Round(ToDecimal(forManyPops.Value) / PopsForRates, 6);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static decimal PerPop(Fix64 forManyPops) =>
        decimal.Round((decimal)forManyPops.RawValue / Fix64.One.RawValue / PopsForRates, 6);

    // 固定小数の値を，生の値の比で decimal に直す（丸めの決まりに頼らないため）
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static decimal ToDecimal(Fix32 value) => decimal.Round((decimal)value.RawValue / Fix32.One.RawValue, 6);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static decimal Ratio(Percent percent) => decimal.Round((decimal)percent.RawValue / Percent.Hundred.RawValue, 6);

    // 「月あたりに直さない」は，製品の印を見る．機械的な動力は，印が無くても直さない（単位が kW の値のため）
    [MethodImpl(MethodImplOptions.NoInlining)]
    private RawItem Item(ProductProto product, long quantity)
    {
        string id = product.Id.Value ?? "";
        if (!_products.ContainsKey(id))
        {
            _products.Add(id, new RawProduct
            {
                Id = id,
                Kind = KindOf(product),
                ModId = ModIdOf(product),
                IconPath = product.IconPath,
                Name = product.Strings.Name.TranslatedString ?? "",
                EnglishName = English(product),
                IsElectricity = product.Id == IdsCore.Products.Electricity,
            });
        }

        return new RawItem
        {
            ProductId = id,
            Quantity = quantity,
            IsRate = product.DoNotNormalize || product.Id == IdsCore.Products.MechanicalPower,
        };
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static string KindOf(ProductProto product) => product switch
    {
        CountableProductProto => DatasetFields.ProductKindCountable,
        LooseProductProto => DatasetFields.ProductKindLoose,
        MoltenProductProto => DatasetFields.ProductKindMolten,
        FluidProductProto => DatasetFields.ProductKindFluid,
        VirtualProductProto => DatasetFields.ProductKindVirtual,
        _ => "",
    };

    [MethodImpl(MethodImplOptions.NoInlining)]
    private string ModIdOf(Proto proto)
    {
        IMod mod = proto.Mod;
        if (mod == null)
        {
            return "";
        }

        ModManifest manifest = mod.Manifest;
        string id = manifest.Id ?? "";
        _modsSeen[id] = manifest;
        return id;
    }

    // 英語の原文．1 回でも失敗したら，以後は取らない（製品や建物の数だけ例外を出さないため）
    private string? English(Proto proto)
    {
        if (_englishFailed)
        {
            return null;
        }

        try
        {
            return EnglishCore(proto);
        }
        catch (Exception ex)
        {
            _englishFailed = true;
            _snapshot.Notes.Add("英語の名前を取れませんでした（以後は取りません）: " + ex.GetType().Name + ": " + ex.Message);
            LogFailure(ex, "FactoryPlannerExport: 英語の名前を取れませんでした．英語の名前を欠いたまま書き出します．");
            return null;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static string? EnglishCore(Proto proto) => LocalizationManager.GetUsEnStringFor(proto.Strings.Name);
}
