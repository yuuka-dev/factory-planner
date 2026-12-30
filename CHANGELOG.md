# Changelog / 変更履歴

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
