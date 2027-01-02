namespace YuukaDev.FactoryPlanner.App.Localization;

/// <summary>
/// 画面の文言の表（鍵ごとに，日本語と英語）．画面の文言は，ここだけに置く．
/// <c>{0}</c> などは <c>string.Format</c> の差し込み．
/// </summary>
internal static class Texts
{
    private static readonly Dictionary<string, (string Japanese, string English)> Table = new(StringComparer.Ordinal)
    {
        ["app.title"] = ("Factory Planner", "Factory Planner"),
        ["file.untitled"] = ("無題", "Untitled"),
        ["file.filter"] = (
            "計画ファイル (*.fplan)|*.fplan|すべてのファイル (*.*)|*.*",
            "Plan files (*.fplan)|*.fplan|All files (*.*)|*.*"),

        ["menu.file"] = ("ファイル", "File"),
        ["menu.new"] = ("新規", "New"),
        ["menu.open"] = ("開く…", "Open…"),
        ["menu.save"] = ("保存", "Save"),
        ["menu.saveAs"] = ("名前を付けて保存…", "Save As…"),
        ["menu.recent"] = ("最近開いたファイル", "Recent files"),

        ["bar.undo"] = ("元に戻す", "Undo"),
        ["bar.redo"] = ("やり直し", "Redo"),
        ["bar.arrange"] = ("整列", "Arrange"),
        ["bar.arrange.tip"] = ("箱を，線の向きに沿って並べ直す", "Arrange the nodes along the lines"),
        ["bar.dataset"] = ("データ", "Data"),
        ["bar.reload"] = ("データを読み直す", "Reload data"),
        ["bar.language"] = ("言語", "Language"),
        ["menu.settings"] = ("設定", "Settings"),
        ["menu.theme"] = ("テーマ", "Theme"),
        ["theme.dark"] = ("ダーク", "Dark"),
        ["theme.white"] = ("ホワイト", "White"),
        ["theme.menheraPink"] = ("メンヘラピンク", "Menhera Pink"),
        ["theme.jirai"] = ("地雷系", "Jirai"),
        ["bar.unit"] = ("単位", "Unit"),
        ["bar.perMonth"] = ("月あたり", "per month"),

        ["dataset.label"] = ("{0}（MOD {1}・{2} 書き出し）", "{0} (mods: {1}, exported {2})"),
        ["dataset.label.noTime"] = ("{0}（MOD {1}）", "{0} (mods: {1})"),
        ["dataset.sample"] = ("{0}［見本］", "{0} [sample]"),
        ["dataset.tooOld"] = ("{0}（形式が古い．ゲームで読み込み直す）", "{0} (old format: load the save in the game again)"),
        ["dataset.tooNew"] = ("{0}（形式が新しい．アプリが古い）", "{0} (newer format: this app is too old)"),
        ["dataset.broken"] = ("{0}（読めない）", "{0} (unreadable)"),

        ["left.search"] = ("検索", "Search"),
        ["left.unlockedOnly"] = ("解放済みだけ", "Unlocked only"),
        ["left.addManual"] = ("＋ 手入力の箱", "+ Manual box"),
        ["left.empty"] = ("当てはまるレシピがありません．", "No matching recipes."),
        ["left.hint"] = ("押すと，箱が 1 つ足される．量は 1 台・月あたり．", "Click to add one box. Amounts are per machine, per month."),
        ["left.locked"] = ("未解放", "locked"),
        ["left.tab.recipes"] = ("レシピ", "Recipes"),
        ["left.tab.products"] = ("素材", "Products"),
        ["left.tab.buildings"] = ("建物", "Buildings"),
        ["left.product.counts"] = ("作る {0}・使う {1}", "Made by {0} · Used by {1}"),
        ["left.building.recipes"] = ("レシピ {0}", "Recipes: {0}"),
        ["left.empty.products"] = ("当てはまる素材がありません．", "No matching products."),
        ["left.empty.buildings"] = ("当てはまる建物がありません．", "No matching buildings."),
        ["left.hint.products"] = ("押すと，その素材を作る・使うレシピを出す．", "Click to list the recipes that make or use it."),
        ["left.hint.buildings"] = ("押すと，その建物のレシピを出す．", "Click to list its recipes."),
        ["left.focus.clear"] = ("絞り込みをやめる", "Clear filter"),

        ["tab.defaultName"] = ("計画 {0}", "Plan {0}"),
        ["tab.add"] = ("計画を足す", "Add a plan"),
        ["tab.rename"] = ("名前を変える", "Rename"),
        ["tab.close"] = ("消す", "Delete"),

        ["import.tab"] = ("取り込み {0}", "Import {0}"),

        ["editor.empty"] = ("左の一覧から選ぶと，ここに箱が足されます．", "Pick a recipe on the left to add a box here."),

        ["node.missing"] = ("このデータに無い", "Not in this data"),
        ["node.manual.subtitle"] = ("製品と量を手で入れる箱", "Products and amounts entered by hand"),
        ["node.manual.defaultTitle"] = ("手入力", "Manual"),
        ["node.manual.edit"] = ("中身を変える", "Edit"),
        ["node.disposal"] = ("{0}（捨てる）", "{0} (disposal)"),
        ["node.power"] = ("電力", "power"),
        ["node.count"] = ("台数", "Machines"),
        ["spin.up"] = ("増やす", "Increase"),
        ["spin.down"] = ("減らす", "Decrease"),

        ["badge.shortage"] = ("不足 −{0}", "short −{0}"),
        ["badge.external"] = ("外から", "external"),
        ["badge.headroom"] = ("余力 {0}", "spare {0}"),
        ["badge.surplus"] = ("余り +{0}", "surplus +{0}"),

        ["hint.moreMachines"] = ("{0}をあと {1} 台で足りる", "{1} more {0} would cover this"),

        ["cand.producers"] = ("{0} を作るレシピ", "Recipes that make {0}"),
        ["cand.consumers"] = ("{0} を使うレシピ", "Recipes that use {0}"),
        ["cand.perMachine"] = ("1 台で {0} {1}", "{1} {0} per machine"),
        ["cand.count"] = ("× {0}", "× {0}"),
        ["cand.manual"] = ("手入力の箱で入れる", "Supply from a manual box"),
        ["cand.manual.amount"] = ("{0} {1}", "{1} {0}"),
        ["cand.hidden"] = ("未解放の {0} 件は隠している．", "{0} locked recipes are hidden."),
        ["cand.none"] = ("当てはまるレシピがありません．", "No matching recipes."),
        ["cand.hint"] = ("選ぶと箱が足され，線がつながる．", "Pick one to add a box and connect it."),

        ["right.title"] = ("収支", "Balance"),
        ["right.subtitle"] = ("月あたり・全台フル稼働の前提", "per month, all machines at full rate"),
        ["right.shortage"] = ("不足", "Short"),
        ["right.external"] = ("外から要る", "Needed from outside"),
        ["right.surplus"] = ("余る・できる", "Surplus / produced"),
        ["right.disposal"] = ("捨てる", "Disposed"),
        ["right.shortage.note"] = ("作る {0}・使う {1}", "made {0}, used {1}"),
        ["right.external.manual"] = ("手入力の箱から", "from manual boxes"),
        ["right.external.partManual"] = ("うち手入力の箱から {0}", "{0} from manual boxes"),
        ["right.disposal.note"] = ("余力 {0}", "spare {0}"),
        ["right.machines"] = ("機械", "Machines"),
        ["right.machines.value"] = ("{0} 台", "{0}"),
        ["right.workers"] = ("労働者", "Workers"),
        ["right.workers.value"] = ("{0} 人", "{0}"),
        ["right.power.consumed"] = ("電力（消費）", "Power used"),
        ["right.power.generated"] = ("電力（発電）", "Power generated"),
        ["right.kw"] = ("{0} kW", "{0} kW"),
        ["right.buildcost"] = ("建設コスト", "Construction cost"),
        ["right.buildcost.unknown"] = (
            "{0} 台はコストが不明です（MOD を新しくして書き出し直すと出ます）",
            "Cost unknown for {0} machine(s). Update the mod and export again."),
        ["right.empty"] = ("箱を足すと，ここに収支が出ます．", "Add boxes to see the balance here."),

        ["settlement.tab.plan"] = ("計画", "Plan"),
        ["settlement.tab.settlement"] = ("集落", "Settlement"),
        ["settlement.noData"] = (
            "このデータには集落の情報がありません．MOD を新しくして書き出し直してください．",
            "This data has no settlement information. Update the mod and export again."),
        ["settlement.input"] = ("入力", "Inputs"),
        ["settlement.result"] = ("月あたりに要る量", "Needed per month"),
        ["settlement.result.empty"] = (
            "人口と供給する物を入れると，ここに量が出ます．",
            "Enter the population and what you supply to see the amounts here."),
        ["settlement.result.supply"] = ("水・電力など", "Water, power, etc."),
        ["settlement.result.output"] = ("出てくる物", "Produced"),
        ["settlement.population"] = ("人口", "Population"),
        ["settlement.housing"] = ("住宅", "Housing"),
        ["settlement.food"] = ("食料", "Food"),
        ["settlement.needs"] = ("需要", "Needs"),
        ["settlement.medical"] = ("医療", "Healthcare"),
        ["settlement.hospital"] = ("病院", "Hospital"),
        ["settlement.medicine"] = ("医療品", "Medical supply"),
        ["settlement.power"] = ("電力", "Power"),
        ["settlement.none"] = ("なし", "None"),
        ["settlement.estimate"] = ("{0}（目安）", "{0} (estimate)"),
        ["settlement.unknown"] = ("不明: {0}", "Unknown: {0}"),
        ["settlement.locked.choice"] = ("{0}（未解放）", "{0} (locked)"),

        ["settlement.unity"] = ("Unity（目安）", "Unity (estimate)"),
        ["settlement.unity.note"] = ("全員が満たされているときの目安．", "Estimate for when everyone is supplied."),
        ["settlement.unity.bonus"] = ("住宅の増加率", "Housing bonus"),
        ["settlement.unity.percent"] = ("+{0}%", "+{0}%"),
        ["settlement.unity.variety"] = ("食料の種類", "Food variety"),
        ["settlement.unity.total"] = ("合計", "Total"),
        ["settlement.chain"] = ("ライン", "Production lines"),
        ["settlement.chain.empty"] = (
            "人口と供給する物を入れると，ここにラインが出ます．",
            "Enter the population and what you supply to see the production lines here."),
        ["settlement.farm"] = ("農場", "Farm"),
        ["settlement.fertilizer"] = ("肥料", "Fertilizer"),
        ["settlement.farm.keep"] = ("そのまま", "Keep"),
        ["settlement.fertilizer.none"] = ("肥料なし", "No fertilizer"),
        ["settlement.farm.replace"] = ("替える", "Replace"),
        ["settlement.farm.left"] = (
            "{0} つの作物は，選んだ農場・肥料では育てられないので，そのままです．",
            "{0} crop(s) cannot be grown with the chosen farm and fertilizer, so they were left as they are."),

        ["chain.tab"] = ("ライン", "Lines"),
        ["chain.noData"] = ("データを選ぶと，ここでラインを組めます．", "Select data to build production lines here."),
        ["chain.targets"] = ("目標", "Targets"),
        ["chain.search"] = ("製品を探す…", "Search products…"),
        ["chain.open"] = ("製品の一覧", "Product list"),
        ["chain.add"] = ("足す", "Add"),
        ["chain.picker.none"] = ("当てはまる製品がありません．", "No matching products."),
        ["chain.perMonth"] = ("/月", "/month"),
        ["chain.remove"] = ("目標を消す", "Remove target"),
        ["chain.empty"] = (
            "目標の製品と量を足すと，ここにラインが出ます．",
            "Add a target product and amount to see the production line here."),
        ["chain.makeAll"] = ("全部作る", "Make everything"),
        ["chain.externalAll"] = ("全部外から", "All from outside"),
        ["chain.append"] = ("計画に入れる", "Add to plan"),
        ["chain.append.note"] = (
            "台数は工程ごとに切り上げるので，計画の収支に不足や余りが出ることがあります．",
            "Machine counts are rounded up per step, so the plan may show shortages or surplus."),
        ["chain.make"] = ("作る", "Make"),
        ["chain.choice.external"] = ("外から入れる", "Supply from outside"),
        ["chain.choice.surplus"] = ("そのまま余らせる", "Leave as surplus"),
        ["chain.choice.default"] = ("既定", "Default"),
        ["chain.farm.name"] = ("{0}・{1}", "{0} · {1}"),
        ["chain.farm.fertilized"] = ("{0}・{1} + {2}", "{0} · {1} + {2}"),
        ["chain.locked.choice"] = ("{0}（未解放）", "{0} (locked)"),
        ["chain.processing"] = ("処理", "processing"),
        ["chain.inputs"] = ("入力", "Inputs"),
        ["chain.byproducts"] = ("副産物", "By-products"),
        ["chain.machines"] = ("{0} 台 → {1} 台", "{0} → {1} machines"),
        ["chain.fields"] = ("{0} 面 → {1} 面", "{0} → {1} fields"),
        ["chain.barns"] = ("{0} 棟 → {1} 棟", "{0} → {1} buildings"),
        ["chain.step.workers"] = ("労働者 {0}", "Workers {0}"),
        ["chain.step.power"] = ("電力 {0}", "Power {0}"),
        ["chain.step.generated"] = ("発電 {0}", "Generates {0}"),
        ["chain.step.idle"] = ("副産物で足りています", "Covered by by-products"),
        ["chain.external"] = ("外から要る物", "Needed from outside"),
        ["chain.surplus"] = ("余る物", "Surplus"),
        ["chain.totals"] = ("合計", "Totals"),
        ["chain.built"] = ("建物", "Buildings"),
        ["chain.rotation"] = ("作付け", "Crop rotation"),
        ["chain.rotation.note"] = (
            "面数は，同じ作物を続けない前提の目安．作付けは自動で決めた一例．",
            "Field counts assume no crop follows itself. The rotation is one automatically chosen example."),
        ["chain.rotation.group"] = ("{0}（肥料: {1}）", "{0} (fertilizer: {1})"),
        ["chain.rotation.group.none"] = ("{0}（肥料なし）", "{0} (no fertilizer)"),
        ["chain.rotation.field"] = ("面 {0}", "Field {0}"),
        ["chain.rotation.crop"] = ("作物", "Crop"),
        ["chain.rotation.needed"] = ("必要な面数", "Fields needed"),
        ["chain.rotation.actual"] = ("実際の面数", "Fields used"),
        ["chain.rotation.demand"] = ("需要", "Demand"),
        ["chain.rotation.output"] = ("できる量", "Output"),
        ["chain.rotation.fertilizer"] = ("肥料 {0}/月", "Fertilizer {0}/month"),
        ["chain.rotation.water"] = ("水 {0}/月", "Water {0}/month"),
        ["chain.rotation.short"] = ("足りない作物があります．", "Some crops fall short."),
        ["chain.power"] = ("電力", "Power"),
        ["chain.unknown"] = ("不明: {0}", "Unknown: {0}"),
        ["chain.issue.noProducer"] = ("{0} を作るレシピがありません．", "No recipe makes {0}."),
        ["chain.issue.unknownChoice"] = ("{0} の選択（{1}）が使えません．", "The choice for {0} ({1}) cannot be used."),
        ["chain.issue.unsolvable"] = (
            "この組み合わせは計算できません．元に戻すか，「全部外から」を押してください．",
            "This combination cannot be calculated. Undo, or press “All from outside”."),
        ["chain.issue.remove"] = ("外す", "Remove"),

        ["manual.window"] = ("手入力の箱", "Manual box"),
        ["manual.title"] = ("題", "Title"),
        ["manual.inputs"] = ("入口（使う量）", "Inputs (used)"),
        ["manual.outputs"] = ("出口（出す量）", "Outputs (supplied)"),
        ["manual.perMonth"] = ("月あたり", "per month"),
        ["manual.remove"] = ("消す", "Remove"),
        ["manual.search"] = ("製品を検索", "Search products"),
        ["manual.addInput"] = ("入口に足す", "Add as input"),
        ["manual.addOutput"] = ("出口に足す", "Add as output"),
        ["manual.noRows"] = ("（行なし）", "(no rows)"),
        ["manual.noProducts"] = ("当てはまる製品がありません．", "No matching products."),
        ["manual.invalid"] = ("量は，0 以上の数で入れてください．", "Amounts must be numbers of 0 or more."),
        ["manual.ok"] = ("決定", "OK"),
        ["manual.cancel"] = ("取消", "Cancel"),

        ["empty.title"] = ("データがありません", "No data yet"),
        ["empty.body"] = (
            "1. tools\\install.ps1 で，書き出し MOD（FactoryPlannerExport）を入れる．\n2. ゲームを起動して，セーブを読み込む．\n3. この画面に戻って「データを読み直す」を押す．",
            "1. Install the export mod (FactoryPlannerExport) with tools\\install.ps1.\n2. Start the game and load a save.\n3. Come back here and press “Reload data”."),
        ["empty.sample"] = ("見本のデータで試す", "Try the sample data"),

        ["notice.saved"] = ("保存しました: {0}", "Saved: {0}"),
        ["notice.reloaded"] = ("データを読み直しました．", "Data reloaded."),
        ["notice.dataset.fallback"] = (
            "計画のデータ「{0}」が無いので，「{1}」で開きました．",
            "Data “{0}” for this plan was not found; opened with “{1}”."),
        ["notice.dataset.missing"] = ("計画のデータ「{0}」がありません．", "Data “{0}” for this plan was not found."),
        ["notice.dataset.unusable"] = ("このデータは使えません: {0}", "This data cannot be used: {0}"),
        ["notice.link.direction"] = ("出口から入口へつないでください．", "Connect an output to an input."),
        ["notice.link.product"] = ("製品が違うので，つなげません．", "Different products cannot be connected."),
        ["notice.link.sameNode"] = ("同じ箱の口どうしは，つなげません．", "Ports of the same box cannot be connected."),
        ["notice.link.unknown"] = ("量が決まっていない口には，つなげません．", "A port with an unknown amount cannot be connected."),
        ["notice.link.exists"] = ("もうつながっています．", "Already connected."),
        ["notice.link.noPort"] = ("この口には，つなげません．", "This port cannot be connected."),
        ["notice.import.done"] = ("ゲームから取り込みました（箱 {0}・線 {1}）", "Imported from the game ({0} boxes, {1} links)"),
        ["notice.import.dropped"] = (
            "データに無い箱 {0} 個と線 {1} 本は，除きました",
            "{0} boxes and {1} links not in the dataset were left out"),
        ["notice.import.report"] = (
            "箱にしなかったもの: レシピなしの機械 {0}，ほかの建物 {1}．複数レシピの機械 {2} 台は，割って数えました",
            "Not imported: {0} machines without a recipe, {1} other buildings. {2} multi-recipe machines were split"),
        ["notice.import.truncated"] = (
            "建物が多すぎたので，途中までを取り込みました", "Too many buildings; only part was imported"),
        ["notice.import.empty"] = (
            "取り込める箱がありませんでした．MOD で書き出し直してください",
            "Nothing could be imported. Export again from the mod"),
        ["notice.import.bad"] = ("取り込みのファイルを読めませんでした: {0}", "Could not read the import file: {0}"),
        ["notice.import.locked"] = (
            "取り込みのファイルを開けませんでした（ほかのプログラムが使用中）: {0}",
            "Could not open the import file (in use by another program): {0}"),
        ["notice.import.other"] = (
            "{0} の取り込みが届いています．データセットを切り替えると取り込みます",
            "An import for {0} has arrived. Switch the dataset to import it"),

        ["error.open.broken"] = (
            "計画ファイルを読めません（中身が壊れています）．\n{0}",
            "Cannot read the plan file (it is damaged).\n{0}"),
        ["error.open.newer"] = (
            "この計画ファイルは，新しい版のアプリで作られています．アプリを新しくしてください．\n{0}",
            "This plan file was made by a newer version of the app. Please update the app.\n{0}"),
        ["error.open.invalid"] = (
            "計画ファイルの中身がおかしいので，開けません．\n{0}",
            "The plan file has invalid content and cannot be opened.\n{0}"),
        ["error.open.io"] = ("ファイルを開けません．\n{0}\n{1}", "Cannot open the file.\n{0}\n{1}"),
        ["error.save.io"] = ("保存できません．\n{0}\n{1}", "Cannot save.\n{0}\n{1}"),
        ["error.sample"] = ("見本のデータを取り出せません．ログを見てください．", "Cannot extract the sample data. See the log."),
        ["error.fatal"] = (
            "予期しないエラーが起きたので，終了します．\nログ: {0}",
            "An unexpected error occurred. The app will close.\nLog: {0}"),

        ["confirm.save"] = ("「{0}」の変更を保存しますか？", "Save changes to “{0}”?"),
    };

    /// <summary>表にある鍵の全部．</summary>
    public static IReadOnlyCollection<string> Keys => Table.Keys;

    /// <summary>鍵の文言を返す．無い鍵は，鍵そのものを返す（画面を止めない）．</summary>
    /// <param name="language">言語．</param>
    /// <param name="key">鍵（<c>menu.file</c> など）．</param>
    public static string Get(UiLanguage language, string key) =>
        Table.TryGetValue(key, out var text)
            ? language == UiLanguage.English ? text.English : text.Japanese
            : key;
}
