# Changelog / 変更履歴

## Unreleased

Both the app and the export mod changed. Install the new mod and load your save again to get the population into the data and the export button into the game.

- Import from the game: the mod adds an "Export to Factory Planner" button at the bottom left of the game screen. Drag over a factory, and the app opens it as a new plan tab, with one node per building and recipe and lines that follow the belts and pipes. Truck transport does not become a line, buildings other than machines do not become nodes, and a machine with several recipes is divided among them.
- Settlement page: the population now starts at the population your game had at export time (the total of all settlements). It is only a default: opening the page does not change the plan, and it is stored in the plan when you change any settlement input.
- Languages: the app and the export mod's in-game text now cover the 22 languages of the game. The first start follows the Windows display language (English if there is no match), you can switch in the top bar, and product names follow the UI language when the data has them (English otherwise). Fonts switch with the language. Translations other than English and Japanese are machine translations.
- Up and down buttons: on the machine count of each node (1 per press) and on the settlement population (to the next multiple of 10). Hold to repeat. Each press is one undo step.

---

アプリと書き出し MOD の両方が変わりました．新しい MOD を入れてセーブを読み込み直すと，人口がデータに入り，ゲームに書き出しのボタンが出ます．

- ゲームからの取り込み: MOD が，ゲームの画面の左下に「Factory Planner へ書き出す」ボタンを足します．工場をドラッグして囲むと，アプリが新しい計画のタブにします（建物とレシピごとの箱と，コンベア・パイプをたどった線）．トラックで運ぶ分は線にならず，機械のほかの建物は箱にならず，複数レシピの機械は割って数えます．
- 「集落」のページ: 人口の欄のはじめの値が，書き出したときのゲームの人口（全集落の合計）になりました．既定の値なので，ページを開いただけでは計画は変わりません．集落の入力を何か変えたときに，人口も計画に入ります．
- 言語: アプリと，書き出し MOD のゲーム内の文言が，ゲームの 22 言語になりました．はじめての起動は Windows の表示言語（合うものが無ければ英語）で，上の帯で切り替えられます．製品の名前は，データに画面の言語があればその言語，無ければ英語で出ます．フォントも言語に合わせて替わります．英語と日本語のほかの訳は，機械翻訳です．
- 上下のボタン: 箱の台数の欄（1 ずつ）と，集落の人口の欄（次の 10 の倍数へ）に付けました．押し続けると続けて動きます．1 回押すごとに，元に戻すの 1 回分です．

## 1.3.0

App only. The export mod is unchanged.

- Plan tabs: one file can now hold several independent plans as tabs (under the top bar). Each tab has its own nodes and lines, Line and Settlement inputs, balance and view. Add with `+`, rename by double-clicking, delete with `×`, switch with a click or Ctrl+Tab.
- Arrange: the "Arrange" button in the top bar lines up the nodes of the selected tab along the lines (makers on the left, users on the right). Only positions change, and it is a single undo step.
- Undo and redo keep one history per file. Deleting a tab can be undone, and undoing an edit made in another tab switches to that tab.
- File format: a file with two or more tabs, or with a renamed tab, is saved as format version 3 and cannot be opened by 1.2.2 or earlier (it says the file is from a newer version; nothing is damaged). A file with a single unnamed tab is written exactly as before.

---

アプリだけの更新です．書き出し MOD は変わりません．

- 計画のタブ: 1 つのファイルの中に，独立した計画をタブでいくつも持てるようになりました（上の帯のすぐ下）．タブごとに，箱と線・ラインと集落の入力・収支・見え方が別々です．`+` で足し，ダブルクリックで名前を変え，`×` で消し，押すか Ctrl+Tab で切り替えます．
- 整列: 上の帯の「整列」で，選んでいるタブの箱を，線の向きに沿って並べ直せます（作る箱が左，使う箱が右）．変わるのは位置だけで，元に戻すの 1 回で戻ります．
- 元に戻す・やり直しは，ファイルに 1 本です．消したタブも戻せます．別のタブの編集を元に戻すと，そのタブへ切り替わります．
- 保存形式: タブが 2 つ以上ある計画と，タブに名前を付けた計画は，形式の版 3 で保存し，1.2.2 以前では開けません（「新しい版」と出ます．中身は壊れません）．タブが 1 つで名前を付けていなければ，これまでと同じ形で保存します．

## 1.2.2

App only. The export mod is unchanged.

- Fixed: on the Line page, clicking an item in a "choose a process" box showed "Unexpected error" (since 1.2.0).

---

アプリだけの更新です．書き出し MOD は変わりません．

- 修正: 「ライン」のページで，工程を選ぶ欄の項目をマウスで押すと「予期しないエラー」になっていました（1.2.0 から）．

## 1.2.1

App only. The export mod is unchanged (1.2.0 data works as is).

- Themes: choose Dark, White, Menhera Pink or Jirai under Settings → Theme. The choice is remembered.
- Plan page: a node grows wider when its amounts get long, so product names are no longer cut to "…" (up to a limit). In the balance panel, the breakdown wraps to a second line instead of cutting the name.
- Readability: secondary (gray) text is brighter in the dark theme, and the smallest text is slightly larger.

---

アプリだけの更新です．書き出し MOD は変わりません（1.2.0 で書き出したデータを，そのまま使えます）．

- テーマ: 「設定」→「テーマ」で，ダーク・ホワイト・メンヘラピンク・地雷系を選べます．選んだテーマは覚えます．
- 計画のページ: 量の桁が増えたら箱の幅が広がり，製品の名前が「…」で切れにくくなりました（上限あり）．右の収支は，名前を切らずに，内訳を下の行へ折り返します．
- 読みやすさ: ダークテーマの控えめな色の文字を明るくし，いちばん小さい文字を少し大きくしました．

## 1.2.0

Update the export mod and export again to use the new pages.

- "Line" page: build a production line from a target product and amount. Pick "make" or "bring in" per product, switch recipes, and add the result to the plan.
- "Settlement" page: per-month needs of a settlement (food, water, power, goods, medical supplies), what it gives back, an estimate of Unity, and the line that supplies it.
- Farms and animal farms: yield, water and fertilizer per field, as part of the line, with a suggested crop rotation.
- Plan files: a plan that uses the "Line" or "Settlement" page is saved in a newer format, and version 1.1.0 or older refuses to open it. Plans that use neither page still open in older versions.
- Notes: machine counts are rounded up per step, so the plan balance may show a small surplus or shortage after "Add to plan". Field counts assume the same crop is not grown twice in a row. Computing is shown as a required input; machines that make or use it are not exported yet.

---

新しいページを使うには，書き出し MOD を新しくして，書き出し直す必要があります．

- 「ライン」のページ: 目標の製品と量から，生産ラインを自動で組む．製品ごとに「作る／外から」を選び，レシピを替え，結果を計画に入れられる．
- 「集落」のページ: 集落が月あたりに要る量（食料・水・電力・日用品・医療品など），出てくる物，Unity の目安，それをまかなうライン．
- 農場と畜産: 1 面あたりの収量・水・肥料をラインに入れ，作付け（輪作）の一例を出す．
- 計画ファイル: 「ライン」か「集落」のページを使った計画は，新しい形式で保存され，1.1.0 以前では「開けない」と出ます．どちらも使わない計画は，古い版でも開けます．
- 注意: 台数は工程ごとに切り上げるので，「計画に入れる」の後，計画の収支に小さな余りや不足が出ることがあります．畑の面数は，同じ作物を続けない前提の目安です．計算力は「外から要る物」として出ます（計算力を作る・使う機械は，まだ書き出していません）．

## 1.1.0

- Show construction cost: the plan total in the right panel and the cost per building in the building list. Update the export mod and export again to see it.
- 建設コストを表示: 右の欄に計画の合計，建物の一覧に 1 台あたり．出すには，書き出し MOD を新しくして書き出し直す必要があります．

## 1.0.0

First release. / 最初のリリース．

- App (`FactoryPlanner.exe`): lay out machines as nodes, connect them with lines, and see surpluses and shortages. Machine counts, suggestions from a port, manual nodes, balance panel, saving to `*.fplan`, undo and redo, product and building lists, Japanese and English.
- Export mod (`FactoryPlannerExport`): exports the buildings, recipes, products, names and icons of the current save, including the mods enabled in it.
- Target game version: Captain of Industry v0.8.9 (Update 4).

---

- アプリ（`FactoryPlanner.exe`）: 機械を箱として並べ，線でつないで，過不足を見る．台数，丸からの候補，手入力の箱，収支，`*.fplan` への保存，元に戻す・やり直し，素材と建物の一覧，日本語と英語．
- 書き出し MOD（`FactoryPlannerExport`）: いまのセーブの建物・レシピ・製品・名前・アイコンを，そのセーブで有効な MOD の分も含めて書き出す．
- 対象のゲーム: Captain of Industry v0.8.9（Update 4）．
