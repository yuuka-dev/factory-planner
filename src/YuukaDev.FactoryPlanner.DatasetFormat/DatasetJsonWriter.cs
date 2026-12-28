using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace YuukaDev.FactoryPlanner.DatasetFormat;

/// <summary>入れ物（<see cref="DatasetDto"/>）を，<c>dataset.json</c> の文字列にする．</summary>
public static class DatasetJsonWriter
{
    /// <summary>
    /// JSON の文字列にする．字下げは 2 文字，改行は <c>\n</c>（最後の行のあとには付けない）．
    /// 項目の順は設計書の例のとおり．PC の文化には依存せず，同じ中身なら同じ文字列になる．
    /// </summary>
    public static string Write(DatasetDto dataset)
    {
        var json = new JsonText();
        json.BeginObject();
        json.Property(DatasetFields.FormatVersion, dataset.FormatVersion);
        json.Property(DatasetFields.ExportedAtUtc, dataset.ExportedAtUtc);

        json.BeginObject(DatasetFields.Game);
        json.Property(DatasetFields.Name, dataset.GameName);
        json.Property(DatasetFields.Version, dataset.GameVersion);
        json.EndObject();

        WriteArray(json, DatasetFields.Languages, dataset.Languages, static (j, language) => j.Item(language));
        WriteArray(json, DatasetFields.Mods, dataset.Mods, WriteMod);
        WriteArray(json, DatasetFields.Products, dataset.Products, WriteProduct);
        WriteArray(json, DatasetFields.Buildings, dataset.Buildings, WriteBuilding);

        json.EndObject();
        return json.ToString();
    }

    private static void WriteMod(JsonText json, ModDto mod)
    {
        json.BeginObject();
        json.Property(DatasetFields.Id, mod.Id);
        json.Property(DatasetFields.DisplayName, mod.DisplayName);
        json.Property(DatasetFields.Version, mod.Version);
        json.Property(DatasetFields.Kind, mod.Kind);
        json.EndObject();
    }

    private static void WriteProduct(JsonText json, ProductDto product)
    {
        json.BeginObject();
        json.Property(DatasetFields.Id, product.Id);
        WriteNames(json, product.Names);
        json.Property(DatasetFields.Kind, product.Kind);
        json.Property(DatasetFields.Mod, product.Mod);
        json.Property(DatasetFields.Icon, product.Icon);
        json.EndObject();
    }

    private static void WriteBuilding(JsonText json, BuildingDto building)
    {
        json.BeginObject();
        json.Property(DatasetFields.Id, building.Id);
        WriteNames(json, building.Names);
        json.Property(DatasetFields.Mod, building.Mod);
        json.Property(DatasetFields.Icon, building.Icon);
        json.Property(DatasetFields.IsUnlocked, building.IsUnlocked);
        json.Property(DatasetFields.Workers, building.Workers);
        if (building.BuildCost is { } buildCost)
        {
            WriteArray(json, DatasetFields.BuildCost, buildCost, WriteBuildCostItem);
        }

        WriteArray(json, DatasetFields.Recipes, building.Recipes, WriteRecipe);
        json.EndObject();
    }

    private static void WriteBuildCostItem(JsonText json, BuildCostItemDto item)
    {
        json.BeginObject();
        json.Property(DatasetFields.Product, item.Product);
        json.Property(DatasetFields.Quantity, item.Quantity);
        json.EndObject();
    }

    private static void WriteRecipe(JsonText json, RecipeDto recipe)
    {
        json.BeginObject();
        json.Property(DatasetFields.Id, recipe.Id);
        if (recipe.Names.Count > 0)
        {
            WriteNames(json, recipe.Names);
        }

        json.Property(DatasetFields.IsUnlocked, recipe.IsUnlocked);
        json.Property(DatasetFields.DurationTicks, recipe.DurationTicks);
        json.Property(DatasetFields.DestroyReason, recipe.DestroyReason);
        json.Property(DatasetFields.ElectricityKw, recipe.ElectricityKw);
        json.Property(DatasetFields.GeneratedKw, recipe.GeneratedKw);
        WriteArray(json, DatasetFields.Inputs, recipe.Inputs, WriteRecipeItem);
        WriteArray(json, DatasetFields.Outputs, recipe.Outputs, WriteRecipeItem);
        json.EndObject();
    }

    private static void WriteRecipeItem(JsonText json, RecipeItemDto item)
    {
        json.BeginObject();
        json.Property(DatasetFields.Product, item.Product);
        json.Property(DatasetFields.Quantity, item.Quantity);
        if (item.IsRate)
        {
            json.Property(DatasetFields.IsRate, true);
        }

        json.EndObject();
    }

    private static void WriteNames(JsonText json, SortedDictionary<string, string> names)
    {
        json.BeginObject(DatasetFields.Names);

        // net48 と netstandard2.0 では KeyValuePair を分解できないので，pair のまま扱う
        foreach (var pair in names)
        {
            json.Property(pair.Key, pair.Value);
        }

        json.EndObject();
    }

    private static void WriteArray<T>(JsonText json, string name, List<T> items, Action<JsonText, T> writeItem)
    {
        json.BeginArray(name);
        foreach (var item in items)
        {
            writeItem(json, item);
        }

        json.EndArray();
    }

    /// <summary>
    /// この書き手だけが使う，小さな JSON の組み立て役．字下げと区切りのカンマを受け持つ．
    /// （書き出し MOD は <c>net48</c> なので，<c>System.Text.Json</c> は使えない．）
    /// </summary>
    private sealed class JsonText
    {
        // 指数を使わず，末尾の余分な 0 を付けない書き方（decimal の小数は，多くても 28 桁）
        private const string DecimalFormat = "0.############################";

        private readonly StringBuilder _text = new();
        private int _depth;
        private bool _isFirst = true;   // いまの { } や [ ] の中に，まだ何も書いていない

        public void BeginObject(string? name = null) => Begin(name, '{');

        public void EndObject() => End('}');

        public void BeginArray(string? name = null) => Begin(name, '[');

        public void EndArray() => End(']');

        public void Property(string name, string? value)
        {
            StartValue(name);
            if (value is null)
            {
                _text.Append("null");
            }
            else
            {
                AppendString(value);
            }
        }

        public void Property(string name, bool value)
        {
            StartValue(name);
            _text.Append(value ? "true" : "false");
        }

        public void Property(string name, int value)
        {
            StartValue(name);
            _text.Append(value.ToString(CultureInfo.InvariantCulture));
        }

        public void Property(string name, decimal? value)
        {
            StartValue(name);
            _text.Append(value?.ToString(DecimalFormat, CultureInfo.InvariantCulture) ?? "null");
        }

        /// <summary>配列の中の文字列を 1 つ書く．</summary>
        public void Item(string value)
        {
            StartValue(null);
            AppendString(value);
        }

        public override string ToString() => _text.ToString();

        private void Begin(string? name, char open)
        {
            StartValue(name);
            _text.Append(open);
            _depth++;
            _isFirst = true;
        }

        private void End(char close)
        {
            _depth--;
            if (!_isFirst)
            {
                NewLine();   // 中身が空なら，改行せずに閉じる（[] や {}）
            }

            _text.Append(close);
            _isFirst = false;
        }

        // 値の前に書くもの: 前の値との区切り，改行と字下げ，項目の名前
        private void StartValue(string? name)
        {
            if (_depth > 0)
            {
                if (!_isFirst)
                {
                    _text.Append(',');
                }

                NewLine();
            }

            _isFirst = false;
            if (name is not null)
            {
                AppendString(name);
                _text.Append(": ");
            }
        }

        private void NewLine() => _text.Append('\n').Append(' ', _depth * 2);

        // 逃がすのは「"」「\」と U+0020 より前の制御文字だけ．日本語などは，そのまま書く
        private void AppendString(string value)
        {
            _text.Append('"');
            foreach (var c in value)
            {
                switch (c)
                {
                    case '"':
                        _text.Append("\\\"");
                        break;
                    case '\\':
                        _text.Append("\\\\");
                        break;
                    case '\b':
                        _text.Append("\\b");
                        break;
                    case '\f':
                        _text.Append("\\f");
                        break;
                    case '\n':
                        _text.Append("\\n");
                        break;
                    case '\r':
                        _text.Append("\\r");
                        break;
                    case '\t':
                        _text.Append("\\t");
                        break;
                    case < ' ':
                        _text.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        break;
                    default:
                        _text.Append(c);
                        break;
                }
            }

            _text.Append('"');
        }
    }
}
