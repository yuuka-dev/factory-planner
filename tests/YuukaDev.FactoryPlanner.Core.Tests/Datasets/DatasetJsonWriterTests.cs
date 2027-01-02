namespace YuukaDev.FactoryPlanner.Core.Tests;

public class DatasetJsonWriterTests
{
    private static DatasetDto Minimal()
    {
        var dto = new DatasetDto { ExportedAtUtc = "2026-01-01T00:00:00Z", GameName = "見本", GameVersion = "0.0.0" };
        dto.Languages.Add("ja-JP");
        return dto;
    }

    private static JsonElement Root(DatasetDto dto) => JsonDocument.Parse(DatasetJsonWriter.Write(dto)).RootElement.Clone();

    private static DatasetDto WithOneRecipe(out RecipeDto recipe)
    {
        var dto = Minimal();
        var building = new BuildingDto { Id = "B", Mod = "m", Icon = null, IsUnlocked = true, Workers = 3 };
        recipe = new RecipeDto { Id = "R", IsUnlocked = true, DurationTicks = 200, DestroyReason = "General", ElectricityKw = 40m, GeneratedKw = 0m };
        building.Recipes.Add(recipe);
        dto.Buildings.Add(building);
        return dto;
    }

    // 版・書き出した時刻・ゲームの名前と版が入る．既定の版は 1
    [Fact]
    public void Write_Minimal_HasHeader()
    {
        var root = Root(Minimal());
        Assert.Equal(1, root.GetProperty("formatVersion").GetInt32());
        Assert.Equal("2026-01-01T00:00:00Z", root.GetProperty("exportedAtUtc").GetString());
        Assert.Equal("見本", root.GetProperty("game").GetProperty("name").GetString());
        Assert.Equal("0.0.0", root.GetProperty("game").GetProperty("version").GetString());
        Assert.Equal("ja-JP", root.GetProperty("languages")[0].GetString());
        Assert.Equal(0, root.GetProperty("mods").GetArrayLength());
        Assert.Equal(0, root.GetProperty("products").GetArrayLength());
        Assert.Equal(0, root.GetProperty("buildings").GetArrayLength());
    }

    // 文字列は JSON の決まりどおりに逃がす（読み戻すと，元の文字列になる）
    [Theory]
    [InlineData("He said \"hi\"")]
    [InlineData("a\\b")]
    [InlineData("line1\nline2\r\n\ttab")]
    [InlineData("\u0001\u001f")]
    [InlineData("日本語と絵文字🙂")]
    public void Write_EscapesStrings(string name)
    {
        var dto = Minimal();
        dto.GameName = name;
        Assert.Equal(name, Root(dto).GetProperty("game").GetProperty("name").GetString());
    }

    // 日本語は \u にせず，そのまま書く
    [Fact]
    public void Write_KeepsNonAsciiAsIs() => Assert.Contains("見本", DatasetJsonWriter.Write(Minimal()));

    // 量: 整数は整数，端数には余分な 0 を付けない．不明は null．isRate は真のときだけ書く．名前が空のレシピには names を書かない
    [Fact]
    public void Write_RecipeItems()
    {
        var dto = WithOneRecipe(out var recipe);
        recipe.Inputs.Add(new RecipeItemDto { Product = "P1", Quantity = 10m });
        recipe.Inputs.Add(new RecipeItemDto { Product = "P2", Quantity = 2.50m });
        recipe.Outputs.Add(new RecipeItemDto { Product = "P3", Quantity = null });
        recipe.Outputs.Add(new RecipeItemDto { Product = "P4", Quantity = 500m, IsRate = true });

        var r = Root(dto).GetProperty("buildings")[0].GetProperty("recipes")[0];
        Assert.Equal("10", r.GetProperty("inputs")[0].GetProperty("quantity").GetRawText());
        Assert.Equal("2.5", r.GetProperty("inputs")[1].GetProperty("quantity").GetRawText());
        Assert.False(r.GetProperty("inputs")[0].TryGetProperty("isRate", out _));
        Assert.Equal(JsonValueKind.Null, r.GetProperty("outputs")[0].GetProperty("quantity").ValueKind);
        Assert.True(r.GetProperty("outputs")[1].GetProperty("isRate").GetBoolean());
        Assert.Equal("40", r.GetProperty("electricityKw").GetRawText());
        Assert.Equal("0", r.GetProperty("generatedKw").GetRawText());
        Assert.Equal(200, r.GetProperty("durationTicks").GetInt32());
        Assert.Equal("General", r.GetProperty("destroyReason").GetString());
        Assert.False(r.TryGetProperty("names", out _));
    }

    // 名前のあるレシピには names を書く
    [Fact]
    public void Write_RecipeWithNames_WritesNames()
    {
        var dto = WithOneRecipe(out var recipe);
        recipe.Names["ja-JP"] = "レシピ";
        Assert.Equal("レシピ", Root(dto).GetProperty("buildings")[0].GetProperty("recipes")[0].GetProperty("names").GetProperty("ja-JP").GetString());
    }

    // アイコン無しは null．建物の項目も入る
    [Fact]
    public void Write_NullIcon_IsJsonNull()
    {
        var building = Root(WithOneRecipe(out _)).GetProperty("buildings")[0];
        Assert.Equal(JsonValueKind.Null, building.GetProperty("icon").ValueKind);
        Assert.True(building.GetProperty("isUnlocked").GetBoolean());
        Assert.Equal(3, building.GetProperty("workers").GetInt32());
        Assert.Equal("m", building.GetProperty("mod").GetString());
    }

    // 建設コストが不明（null）なら，buildCost を書かない
    [Fact]
    public void Write_UnknownBuildCost_IsOmitted() =>
        Assert.False(Root(WithOneRecipe(out _)).GetProperty("buildings")[0].TryGetProperty("buildCost", out _));

    // ただで建つ建物は，空の配列を書く
    [Fact]
    public void Write_EmptyBuildCost_IsEmptyArray()
    {
        var dto = WithOneRecipe(out _);
        dto.Buildings[0].BuildCost = [];

        Assert.Contains("\"buildCost\": []", DatasetJsonWriter.Write(dto));
    }

    // 建設コストは workers の次，recipes の前に，渡した順で書く
    [Fact]
    public void Write_BuildCost()
    {
        var dto = WithOneRecipe(out _);
        dto.Buildings[0].BuildCost = [new() { Product = "P1", Quantity = 40 }, new() { Product = "P2", Quantity = 3_000_000_000 }];

        var building = Root(dto).GetProperty("buildings")[0];

        Assert.Equal(new[] { "id", "names", "mod", "icon", "isUnlocked", "workers", "buildCost", "recipes" },
            building.EnumerateObject().Select(property => property.Name));
        var cost = building.GetProperty("buildCost");
        Assert.Equal(2, cost.GetArrayLength());
        Assert.Equal(new[] { "product", "quantity" }, cost[0].EnumerateObject().Select(property => property.Name));
        Assert.Equal("P1", cost[0].GetProperty("product").GetString());
        Assert.Equal("40", cost[0].GetProperty("quantity").GetRawText());
        Assert.Equal("P2", cost[1].GetProperty("product").GetString());
        Assert.Equal("3000000000", cost[1].GetProperty("quantity").GetRawText());
    }

    // 数字の書き方は，PC の文化に依存しない
    [Fact]
    public void Write_IgnoresCurrentCulture()
    {
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            var dto = WithOneRecipe(out var recipe);
            recipe.Inputs.Add(new RecipeItemDto { Product = "P", Quantity = 2.5m });
            Assert.Equal("2.5", Root(dto).GetProperty("buildings")[0].GetProperty("recipes")[0].GetProperty("inputs")[0].GetProperty("quantity").GetRawText());
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }

    // 全文: 項目の順，字下げ 2 文字，指数を使わず余分な 0 の無い数，製品と建物の names は空でも書く（レシピの空の names は書かない）
    [Fact]
    public void Write_WholeDocument()
    {
        var dto = Minimal();
        dto.Mods.Add(new ModDto { Id = "m", DisplayName = "M", Version = "1.0", Kind = "thirdParty" });
        dto.Products.Add(new ProductDto { Id = "P", Kind = "loose", Mod = "m", Icon = null });
        var building = new BuildingDto { Id = "B", Mod = "m", Icon = "B.png", IsUnlocked = true, Workers = 3 };
        var recipe = new RecipeDto { Id = "R", IsUnlocked = false, DurationTicks = 200, DestroyReason = "General", ElectricityKw = 2.50m, GeneratedKw = 10.0m };
        recipe.Inputs.Add(new RecipeItemDto { Product = "P", Quantity = 0.00001m });
        recipe.Outputs.Add(new RecipeItemDto { Product = "P", Quantity = null });
        building.Recipes.Add(recipe);
        dto.Buildings.Add(building);

        // 書き手の改行は \n．このファイルの改行コード（チェックアウトで変わる）に左右されないように，期待値もそろえる
        var expected = """
            {
              "formatVersion": 1,
              "exportedAtUtc": "2026-01-01T00:00:00Z",
              "game": {
                "name": "見本",
                "version": "0.0.0"
              },
              "languages": [
                "ja-JP"
              ],
              "mods": [
                {
                  "id": "m",
                  "displayName": "M",
                  "version": "1.0",
                  "kind": "thirdParty"
                }
              ],
              "products": [
                {
                  "id": "P",
                  "names": {},
                  "kind": "loose",
                  "mod": "m",
                  "icon": null
                }
              ],
              "buildings": [
                {
                  "id": "B",
                  "names": {},
                  "mod": "m",
                  "icon": "B.png",
                  "isUnlocked": true,
                  "workers": 3,
                  "recipes": [
                    {
                      "id": "R",
                      "isUnlocked": false,
                      "durationTicks": 200,
                      "destroyReason": "General",
                      "electricityKw": 2.5,
                      "generatedKw": 10,
                      "inputs": [
                        {
                          "product": "P",
                          "quantity": 0.00001
                        }
                      ],
                      "outputs": [
                        {
                          "product": "P",
                          "quantity": null
                        }
                      ]
                    }
                  ]
                }
              ]
            }
            """.ReplaceLineEndings("\n");

        Assert.Equal(expected, DatasetJsonWriter.Write(dto));
    }

    // 同じ入力なら同じ文字列．名前は，足した順ではなく，言語コードの順に並ぶ
    [Fact]
    public void Write_IsDeterministic()
    {
        DatasetDto Make()
        {
            var dto = Minimal();
            var product = new ProductDto { Id = "P", Kind = "loose", Mod = "m", Icon = "P.png" };
            product.Names["ja-JP"] = "製品";
            product.Names["en-US"] = "Product";
            dto.Products.Add(product);
            dto.Mods.Add(new ModDto { Id = "m", DisplayName = "M", Version = "1.0", Kind = "thirdParty" });
            return dto;
        }

        var json = DatasetJsonWriter.Write(Make());
        Assert.Equal(json, DatasetJsonWriter.Write(Make()));
        Assert.True(json.IndexOf("\"Product\"", StringComparison.Ordinal) < json.IndexOf("\"製品\"", StringComparison.Ordinal));   // en-US の名前が先
        Assert.DoesNotContain("\r", json);
    }

    // 集落の情報が無ければ，settlement を書かない
    [Fact]
    public void Write_NoSettlement_IsOmitted() => Assert.False(Root(Minimal()).TryGetProperty("settlement", out _));

    // 集落の全部の項目: 設計書の JSON の形と並びのとおりに，buildings の後ろに書く
    [Fact]
    public void Write_Settlement_WholeShape()
    {
        var settlement = new SettlementDto
        {
            LandfillProduct = "Sample_Trash", LandfillPerPopPerMonth = 0.030m, CurrentPopulation = 1234,
        };
        var need = new PopNeedDto { Id = "N", Kind = "food", Unity = 1.50m, ConsumptionMultiplier = 1.2m, UnityMultiplier = 1.0m };
        need.Names["ja-JP"] = "需要";
        settlement.Needs.Add(need);
        settlement.FoodCategories.Add(new FoodCategoryDto { Id = "C", HasHealthBenefit = true });
        settlement.Foods.Add(new FoodDto { Product = "Sample_Food", Category = "C", PerHundredPopsPerMonth = 4.2m, Unity = 0.5m });
        settlement.Modules.Add(new SettlementModuleDto
        {
            Id = "M",
            Icon = "M.png",
            Mod = "m",
            IsUnlocked = true,
            Need = "N",
            Input = new SettlementFlowDto { Product = "Sample_Water", PerPopPerMonth = 0.0576m },
            Output = new SettlementFlowDto { Product = "Sample_Waste", PerPopPerMonth = 0.048m },
            ElectricityKwPerPop = 0.25m,
        });
        var hospital = new HospitalDto { Id = "H", Icon = "H.png", Mod = "m", IsUnlocked = false, Need = "N", PerHundredPopsPerMonth = 0.5m };
        hospital.Supplies.Add("Sample_Medicine");
        settlement.Hospitals.Add(hospital);
        var housing = new HousingDto { Id = "U", Icon = "U.png", Mod = "m", IsUnlocked = true, Capacity = 80 };
        housing.NeedsIncreases.Add(new NeedIncreaseDto { Need = "N", Percent = 10m });
        var unity = new UnityIncreaseDto { Percent = -25m };
        unity.Needs.Add("N");
        housing.UnityIncreases.Add(unity);
        settlement.Housing.Add(housing);
        var dto = Minimal();
        dto.Settlement = settlement;

        var expected = """
              "buildings": [],
              "settlement": {
                "needs": [
                  {
                    "id": "N",
                    "names": {
                      "ja-JP": "需要"
                    },
                    "kind": "food",
                    "unity": 1.5,
                    "consumptionMultiplier": 1.2,
                    "unityMultiplier": 1
                  }
                ],
                "foodCategories": [
                  {
                    "id": "C",
                    "names": {},
                    "hasHealthBenefit": true
                  }
                ],
                "foods": [
                  {
                    "product": "Sample_Food",
                    "category": "C",
                    "perHundredPopsPerMonth": 4.2,
                    "unity": 0.5
                  }
                ],
                "modules": [
                  {
                    "id": "M",
                    "names": {},
                    "icon": "M.png",
                    "mod": "m",
                    "isUnlocked": true,
                    "need": "N",
                    "input": {
                      "product": "Sample_Water",
                      "perPopPerMonth": 0.0576
                    },
                    "output": {
                      "product": "Sample_Waste",
                      "perPopPerMonth": 0.048
                    },
                    "electricityKwPerPop": 0.25
                  }
                ],
                "hospitals": [
                  {
                    "id": "H",
                    "names": {},
                    "icon": "H.png",
                    "mod": "m",
                    "isUnlocked": false,
                    "need": "N",
                    "supplies": [
                      "Sample_Medicine"
                    ],
                    "perHundredPopsPerMonth": 0.5
                  }
                ],
                "housing": [
                  {
                    "id": "U",
                    "names": {},
                    "icon": "U.png",
                    "mod": "m",
                    "isUnlocked": true,
                    "capacity": 80,
                    "needsIncreases": [
                      {
                        "need": "N",
                        "percent": 10
                      }
                    ],
                    "unityIncreases": [
                      {
                        "needs": [
                          "N"
                        ],
                        "percent": -25
                      }
                    ]
                  }
                ],
                "landfillProduct": "Sample_Trash",
                "landfillPerPopPerMonth": 0.03,
                "currentPopulation": 1234
              }
            }
            """.ReplaceLineEndings("\n");

        Assert.EndsWith(expected, DatasetJsonWriter.Write(dto));
    }

    // 省く項目: 無いアイコン・入れる量・出す量，0 の電力，分からないごみ．配列は空でも書く
    [Fact]
    public void Write_Settlement_OmitsMissingItems()
    {
        var settlement = new SettlementDto();
        settlement.Modules.Add(new SettlementModuleDto { Id = "M", Need = "N" });
        settlement.Hospitals.Add(new HospitalDto { Id = "H", Need = "N" });
        settlement.Housing.Add(new HousingDto { Id = "U" });
        var dto = Minimal();
        dto.Settlement = settlement;

        var root = Root(dto).GetProperty("settlement");

        Assert.Equal(new[] { "needs", "foodCategories", "foods", "modules", "hospitals", "housing" },
            root.EnumerateObject().Select(property => property.Name));
        Assert.Equal(new[] { "id", "names", "mod", "isUnlocked", "need" },
            root.GetProperty("modules")[0].EnumerateObject().Select(property => property.Name));
        Assert.Equal(new[] { "id", "names", "mod", "isUnlocked", "need", "supplies", "perHundredPopsPerMonth" },
            root.GetProperty("hospitals")[0].EnumerateObject().Select(property => property.Name));
        Assert.Equal(new[] { "id", "names", "mod", "isUnlocked", "capacity", "needsIncreases", "unityIncreases" },
            root.GetProperty("housing")[0].EnumerateObject().Select(property => property.Name));
    }

    // 農場の情報が無ければ，farming を書かない
    [Fact]
    public void Write_NoFarming_IsOmitted() => Assert.False(Root(Minimal()).TryGetProperty("farming", out _));

    // 農場の全部の項目: 設計書の JSON の形と並びのとおりに，settlement の後ろに書く
    [Fact]
    public void Write_Farming_WholeShape()
    {
        var farming = new FarmingDto
        {
            SameCropFertilityPenaltyPercent = 50m,
            ReplenishAbove100Percent = 200m,
            CropSlots = 4,
            YieldMultiplierPercent = 110m,
            WaterMultiplierPercent = 90m,
        };
        farming.Crops.Add(new CropDto
        {
            Id = "C", Icon = "C.png", Mod = "m", IsUnlocked = true, Product = "P", DaysToGrow = 60,
            MinFertilityPercent = 20m, RequiresGreenhouse = false,
        });
        var farm = new FarmDto
        {
            Id = "F", Icon = "F.png", Mod = "m", IsUnlocked = true, Workers = 12, BuildCost = [new() { Product = "P", Quantity = 40 }],
            IsGreenhouse = false, HasIrrigationAndFertilizer = true, FertilityReplenishPercentPerDay = 1.0m,
            YieldMultiplierPercent = 125m, DemandsMultiplierPercent = 100m, WaterProduct = "W",
            RainWaterPerDay = 0.5m, EvaporationPerDay = 0.2m,
        };
        farm.Crops.Add(new FarmCropDto { Crop = "C", Yield = 12.5m, WaterPerDay = 1.2m, FertilityPercentPerDay = 0.4m });
        farming.Farms.Add(farm);
        farming.Fertilizers.Add(new FertilizerDto { Product = "P", FertilityPercentPerQuantity = 2.5m, MaxFertilityPercent = 140m });
        farming.AnimalFarms.Add(new AnimalFarmDto
        {
            Id = "A", Icon = "A.png", Mod = "m", IsUnlocked = false, Workers = 8, BuildCost = [], Capacity = 500,
            Food = new AnimalFlowDto { Product = "P", PerAnimalPerMonth = 0.03m },
            Water = new AnimalFlowDto { Product = "W", PerAnimalPerMonth = 0.04m },
            Produced = new AnimalFlowDto { Product = "P", PerAnimalPerMonth = 0.02m },
            Carcass = new CarcassDto { Product = "P", PerAnimal = 1.0m },
            BornPer100PerMonth = 2.0m,
        });
        var dto = Minimal();
        dto.Settlement = new SettlementDto();
        dto.Farming = farming;

        var expected = """
              "farming": {
                "crops": [
                  {
                    "id": "C",
                    "names": {},
                    "icon": "C.png",
                    "mod": "m",
                    "isUnlocked": true,
                    "product": "P",
                    "daysToGrow": 60,
                    "minFertilityPercent": 20,
                    "requiresGreenhouse": false
                  }
                ],
                "farms": [
                  {
                    "id": "F",
                    "names": {},
                    "icon": "F.png",
                    "mod": "m",
                    "isUnlocked": true,
                    "workers": 12,
                    "buildCost": [
                      {
                        "product": "P",
                        "quantity": 40
                      }
                    ],
                    "isGreenhouse": false,
                    "hasIrrigationAndFertilizer": true,
                    "fertilityReplenishPercentPerDay": 1,
                    "yieldMultiplierPercent": 125,
                    "demandsMultiplierPercent": 100,
                    "waterProduct": "W",
                    "rainWaterPerDay": 0.5,
                    "evaporationPerDay": 0.2,
                    "crops": [
                      {
                        "crop": "C",
                        "yield": 12.5,
                        "waterPerDay": 1.2,
                        "fertilityPercentPerDay": 0.4
                      }
                    ]
                  }
                ],
                "fertilizers": [
                  {
                    "product": "P",
                    "fertilityPercentPerQuantity": 2.5,
                    "maxFertilityPercent": 140
                  }
                ],
                "animalFarms": [
                  {
                    "id": "A",
                    "names": {},
                    "icon": "A.png",
                    "mod": "m",
                    "isUnlocked": false,
                    "workers": 8,
                    "buildCost": [],
                    "capacity": 500,
                    "food": {
                      "product": "P",
                      "perAnimalPerMonth": 0.03
                    },
                    "water": {
                      "product": "W",
                      "perAnimalPerMonth": 0.04
                    },
                    "produced": {
                      "product": "P",
                      "perAnimalPerMonth": 0.02
                    },
                    "carcass": {
                      "product": "P",
                      "perAnimal": 1
                    },
                    "bornPer100PerMonth": 2
                  }
                ],
                "sameCropFertilityPenaltyPercent": 50,
                "replenishAbove100Percent": 200,
                "cropSlots": 4,
                "yieldMultiplierPercent": 110,
                "waterMultiplierPercent": 90
              }
            }
            """.ReplaceLineEndings("\n");

        var json = DatasetJsonWriter.Write(dto);

        Assert.EndsWith(expected, json);
        Assert.True(json.IndexOf("\"settlement\"", StringComparison.Ordinal) < json.IndexOf("\"farming\"", StringComparison.Ordinal));
    }

    // 省く項目: 分からない定数・休ませる枠の product・不明の建設コスト・水の製品・とれる製品．倍率はいつも書き，
    // 農場と畜産の icon は，建物と同じく null を書く
    [Fact]
    public void Write_Farming_OmitsMissingItems()
    {
        var farming = new FarmingDto();
        farming.Crops.Add(new CropDto { Id = "C" });
        farming.Farms.Add(new FarmDto { Id = "F" });
        farming.AnimalFarms.Add(new AnimalFarmDto { Id = "A" });
        var dto = Minimal();
        dto.Farming = farming;

        var root = Root(dto).GetProperty("farming");

        Assert.Equal(new[] { "crops", "farms", "fertilizers", "animalFarms", "yieldMultiplierPercent", "waterMultiplierPercent" },
            root.EnumerateObject().Select(property => property.Name));
        Assert.Equal("100", root.GetProperty("yieldMultiplierPercent").GetRawText());
        Assert.Equal("100", root.GetProperty("waterMultiplierPercent").GetRawText());
        Assert.Equal(new[] { "id", "names", "mod", "isUnlocked", "daysToGrow", "minFertilityPercent", "requiresGreenhouse" },
            root.GetProperty("crops")[0].EnumerateObject().Select(property => property.Name));
        var farm = root.GetProperty("farms")[0];
        Assert.Equal(
            new[]
            {
                "id", "names", "icon", "mod", "isUnlocked", "workers", "isGreenhouse", "hasIrrigationAndFertilizer",
                "fertilityReplenishPercentPerDay", "yieldMultiplierPercent", "demandsMultiplierPercent", "rainWaterPerDay",
                "evaporationPerDay", "crops",
            },
            farm.EnumerateObject().Select(property => property.Name));
        Assert.Equal(JsonValueKind.Null, farm.GetProperty("icon").ValueKind);
        Assert.Equal(new[] { "id", "names", "icon", "mod", "isUnlocked", "workers", "capacity", "food", "water", "carcass", "bornPer100PerMonth" },
            root.GetProperty("animalFarms")[0].EnumerateObject().Select(property => property.Name));
    }
}
