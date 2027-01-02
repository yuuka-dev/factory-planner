# Factory Planner

[![CI](https://github.com/yuuka-dev/factory-planner/actions/workflows/ci.yml/badge.svg)](https://github.com/yuuka-dev/factory-planner/actions/workflows/ci.yml)
[![License: GPL v3](https://img.shields.io/badge/License-GPLv3-blue.svg)](https://www.gnu.org/licenses/gpl-3.0)
[![.NET](https://img.shields.io/badge/.NET-11-512BD4.svg)](https://dotnet.microsoft.com/)

**[English](#english)** | **[日本語](#日本語)**

![Main screen / 中心の画面](./SampleImage/main.png)

---

## English

> **In one line**: A Windows app for laying out Captain of Industry production lines on a canvas and checking surpluses and shortages, without the game running. It plans with the recipes of your own save, including the mods enabled in it.

### Overview

Factory Planner lets you place machines as nodes, connect them with lines, and see where a production line has too much or too little. It has two parts.

- **Export mod** (`FactoryPlannerExport`): runs inside the game and writes the buildings, recipes and products available in the current save, with their names and icons, to files.
- **App** (`FactoryPlanner.exe`): reads those files and lets you build plans. It works while the game is closed.

Target game version: Captain of Industry v0.8.9 (Update 4).

### Features

- **Nodes and lines**: pick a recipe from the list on the left to place a machine node. Drag from an output port to an input port to connect them; each line shows its flow.
- **Machine counts**: set the number of machines per node (type it, or use the up and down buttons; 1 per press). Each port shows its surplus or shortage.
- **Suggestions**: click a port to see the recipes that make or use that product, and add a node with the required machine count.
- **Product and building lists**: the "Products" and "Buildings" tabs on the left show, per product, how many recipes make it and use it, and per building, how many recipes it has. Click a row to narrow the recipe list to that product or building.
- **Construction cost**: the panel on the right totals the materials needed to build the machines in the plan, and the "Buildings" tab shows the cost per building. This needs data exported by the updated mod.
- **Build a line from a target**: on the "Line" page, enter a product and an amount per month, and the app works out the machines needed back to raw materials. Choose per product whether to make it or bring it in, switch between alternative recipes, and send the result to the plan as nodes.
- **Settlement needs**: on the "Settlement" page, enter the population (it starts at the population your game had at export time; the up and down buttons move it in steps of 10), housing, foods and services, and see what the settlement uses per month, what it gives back (waste water, waste), an estimate of Unity, and the production line that supplies it.
- **Farms and crops**: farms and animal farms are part of the line, with yield, water and fertilizer per field. The app also suggests a crop rotation for the fields.
- **Manual nodes**: place nodes with a fixed amount, such as "brought in from outside" or "sent elsewhere".
- **Import from the game**: drag a rectangle over a factory in the game, and its machines and their belt and pipe connections appear in the app as a new plan tab.
- **Plan tabs**: keep several independent plans in one file, as tabs under the top bar (for example iron, food, building materials). Each tab has its own nodes and lines, Line and Settlement inputs, balance and view. Add a tab with `+`, rename it by double-clicking, delete it with `×`, and switch with a click or Ctrl+Tab.
- **Arrange**: click "Arrange" at the top to line up the nodes of the selected tab along the lines (makers on the left, users on the right). Only positions change, and one Ctrl+Z puts every node back.
- **Balance**: the panel on the right shows, for the plan in the selected tab, shortages, required imports, surpluses and discarded amounts, plus total machines, workers and electricity.
- **Saving**: save the plans to a file (`*.fplan`) and open it later. One save writes every tab. Undo and redo are supported, with one history per file: deleting a tab can be undone, and undoing an edit made in another tab switches to that tab. A file with two or more tabs, or with a renamed tab, cannot be opened by version 1.2.2 or earlier (it says the file is from a newer version; nothing is damaged). A file with a single unnamed tab is written exactly as before.
- **Switching datasets**: choose the dataset of each save. Machines that are missing from the current dataset stay in the plan.
- **22 languages**: the same languages as the game. Switch at any time from the top bar. See [Languages](#languages).
- **Themes**: Dark, White, Menhera Pink and Jirai, under Settings → Theme.

Amounts are per month.

### Languages

English, English (UK), Català, Čeština, Deutsch, Español, Eesti, Français, Magyar, Italiano, 日本語, 한국어, Norsk bokmål, Nederlands, Polski, Português (Brasil), Русский, Svenska, Türkçe, Українська, 简体中文, 繁體中文.

- On the first start the app picks your Windows display language, and uses English if there is no match. You can change it in the top bar at any time, and the choice is remembered.
- Product, recipe and building names come from your exported data, which holds them in the language the game was using at export time and in English. If the data has no names for the UI language, the English names are shown. To see them in another language, change the game's language and export again.
- The export mod's button and messages in the game follow the game's language.
- **Translations other than English and Japanese are machine translations.** Fixes are welcome: edit `src/YuukaDev.FactoryPlanner.App/Localization/Strings/<code>.json` (for example `de.json`; `en.json` is the source, and placeholders such as `{0}` must stay) and send a pull request, or open an [issue](https://github.com/yuuka-dev/factory-planner/issues). The mod's in-game text is in `src/YuukaDev.FactoryPlanner.Export/ModTexts.cs`.

### Getting started

#### Requirements

- Windows 11
- To run the app: [.NET 11 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/11.0)
- To use the data of your own save: the game (v0.8.9) and the export mod. Without the game, you can still try the app with the built-in sample data.
- To build from source: .NET SDK 11 and PowerShell 7 (`pwsh`)

#### Install from a release

1. Download `FactoryPlanner-vX.Y.Z-win-x64.zip` from [Releases](https://github.com/yuuka-dev/factory-planner/releases), unzip it anywhere, and run `FactoryPlanner.exe`. The EXE is not code-signed, so Windows may show a warning the first time you run it.
2. To use the data of your own save, download `FactoryPlannerExport-vX.Y.Z.zip`, unzip it, and put the `FactoryPlannerExport` folder into `%APPDATA%\Captain of Industry\Mods\`. Restart the game and enable "Factory Planner Export" in the mod list when you load a save.

To remove the mod, delete that folder. The exported data stays in `%LOCALAPPDATA%\FactoryPlanner\datasets`; delete it if you no longer need it.

#### Build from source

1. Build the app. Run this at the repository root.

   ```powershell
   pwsh -NoProfile -File tools\publish.ps1
   ```

   This creates `artifacts\FactoryPlanner\FactoryPlanner.exe`.

2. Install the export mod (to use the data of your own save).

   Copy `mod\FactoryPlannerExport\Local.props.example` to `Local.props` in the same folder and change the path in it to where the game is on your PC. Then run:

   ```powershell
   pwsh -NoProfile -File tools\install.ps1
   ```

   The mod is placed in `%APPDATA%\Captain of Industry\Mods\FactoryPlannerExport\`. Restart the game and enable "Factory Planner Export" in the mod list when you load a save.

   To remove it, use `tools\uninstall.ps1` (it does not delete the exported data).

The scripts print their messages in Japanese.

### Demo

There is no live demo (this is a Windows desktop app).

| Feature | Screenshot |
|---|---|
| Main screen (nodes and lines, the recipe list on the left narrowed to one product, the balance on the right) | ![Main screen](./SampleImage/main.png) |
| Product list (how many recipes make and use each product) | ![Product list](./SampleImage/products.png) |
| Building list (how many recipes each building has) | ![Building list](./SampleImage/buildings.png) |

#### How to use

1. In the game, load a save with the mod enabled. The mod exports the data of that save.
2. Start `FactoryPlanner.exe` (the game can be closed). Choose the dataset of the save under "Data" at the top.
3. Click a recipe in the list on the left to add a node. Use the search box to narrow the list.
4. To find recipes by product or building, use the "Products" and "Buildings" tabs on the left. Click a row and the "Recipes" tab shows only the recipes of that product or building. Click `×` on the chip to clear the filter.
5. Drag from an output port to an input port to connect them. Click a port to see suggestions for the other side.
6. Change the machine count of a node and the flows, surpluses, shortages and the balance on the right are updated.
   When the nodes get cluttered, click "Arrange" at the top to line them up.
7. To start another plan in the same file, click `+` next to the tabs under the top bar. Double-click a tab to rename it.
8. Save the plans from "File".

#### Import a factory from the game

1. With the export mod installed and enabled, load your save.
2. Click the "Export to Factory Planner" button in the tool buttons at the bottom left of the game screen.
3. Drag over the factory and release the mouse button. The selected area is exported. To cancel, right-click or press Esc.
4. In the app, with the dataset of that save selected, a new tab ("Import" and the date and time) appears with the machines and lines, already arranged. Your other tabs are not changed. If the app is closed, the file waits and is imported the next time that dataset is open.

What is imported:

- Machines with at least one recipe assigned. Machines with the same building and recipe are merged into one node. A machine that touches the rectangle counts as inside it.
- A machine with several recipes is divided evenly among them (two recipes count as 0.5 each), and each node is rounded up.
- Lines follow belts and pipes only, including splitters, sorters, lifts and storages, even where they run outside the rectangle. **Truck transport does not become a line**; connect those by hand after importing.
- Buildings other than machines (power generators, reactors, farms, settlement buildings and so on) do not become nodes. Only those with belt or pipe ports are counted and reported; buildings without ports are not counted. Belts, pipes, splitters, storages and the like are only used to follow the lines and are not counted either.

Without the game or any data, click "Try the sample data" in the guide shown after startup to try the app with a small fictional dataset.

### About this project

- **This is an unofficial tool.** It is not affiliated with MaFi Games, the developer of Captain of Industry.
- **It makes no network connections.** Neither the mod nor the app uses the network.
- **No game files or game data are in this repository or in the release files.** The data used for planning is exported from your own game, by the mod, onto your own PC. The only exception is the screenshots in `SampleImage`, which show the app with data exported from the author's own game.
- The mod does not change the game state and saves nothing into your save.

### License

[GPL-3.0-only](LICENSE)

- The license covers the code and documents in this repository that were written by the author.
- Captain of Industry, its DLLs, images, text and data belong to MaFi Games. They are not included in this repository or in the release files, and they are not covered by this license. The same applies to the data exported by the mod: it is game data, so please do not redistribute it. The screenshots in `SampleImage` show game icons and names; those remain the property of MaFi Games.
- The app bundles Nodify (MIT). See [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
- The export mod is distributed free of charge under the [MaFi Games Modding Policy](https://coigame.com/modding-policy).

---

## 日本語

> **一言で説明**: Captain of Industry の生産ラインを，ゲームを起動せずに画面の上で組み，過不足を確かめる Windows アプリです．MOD を入れたセーブのレシピで計画できます．

### 概要

機械を箱として並べ，線でつないで，生産ラインの過不足を見るための道具です．2 つの部品でできています．

- **書き出し MOD**（`FactoryPlannerExport`）: ゲームの中で動き，いまのセーブで使える建物・レシピ・製品と，その名前・アイコンを，ファイルに書き出します．
- **アプリ**（`FactoryPlanner.exe`）: 書き出されたファイルを読んで，計画を組みます．ゲームが起動していなくても動きます．

対象のゲームは Captain of Industry v0.8.9（Update 4）です．

#### なぜ作ったのか

- MOD を入れて遊んでいるので，MOD のレシピにも対応した生産プランナーが欲しかった．
- ゲームを起動していなくても，単体のアプリとして使いたかった．
- 計画した工場を，保存しておきたかった．
- セーブによって，有効にしている MOD が違う．そのセーブで無効な MOD のレシピが混ざらないようにしたかった．

### 主な機能

- **箱と線**: 左の一覧からレシピを選ぶと，機械の箱が置かれます．出口の丸から入口の丸へ引くと線になり，線ごとに流量が出ます．
- **台数**: 箱ごとに台数を指定できます（打ち込むか，上下のボタンで 1 ずつ）．入口・出口ごとに，余りと不足が出ます．
- **候補**: 丸を押すと，その製品を作るレシピ・使うレシピの候補が出て，必要な台数つきで箱を足せます．
- **素材と建物の一覧**: 左の欄の「素材」「建物」のタブで，素材ごとの「作るレシピの数・使うレシピの数」と，建物ごとのレシピの数を見られます．行を押すと，その素材を作る・使うレシピ（その建物のレシピ）だけに絞れます．
- **建設コスト**: 右の欄に，計画の機械を建てるのに要る資材の合計が出ます．「建物」のタブには 1 台あたりが出ます．新しい MOD で書き出したデータが要ります．
- **目標から自動で組む**: 「ライン」のページで，製品と月あたりの量を入れると，原料までさかのぼって，要る機械と台数を出します．製品ごとに「作る／外から持ってくる」を選び，別のレシピに替え，結果を計画に箱として入れられます．
- **集落の必要量**: 「集落」のページで，人口（はじめは，書き出したときのゲームの人口．上下のボタンで 10 単位）・住宅・食料・施設を入れると，集落が月あたりに使う量，出てくる物（下水・ごみ），Unity の目安，それをまかなう生産ラインが出ます．
- **農場と作物**: 農場と畜産もラインに入ります（1 面あたりの収量・水・肥料）．畑の作付け（輪作）の一例も出します．
- **手入力の箱**: 「外から持ってくる」「ほかへ出す」のように，量を手で決める箱を置けます．
- **ゲームからの取り込み**: ゲームの中で工場をドラッグして囲むと，機械と，コンベア・パイプのつながりが，アプリの新しい計画のタブになります．
- **計画のタブ**: 1 つのファイルの中に，独立した計画をタブでいくつも持てます（鉄，食料，建材のように）．タブは上の帯のすぐ下に並び，タブごとに，箱と線・ラインと集落の入力・収支・見え方が別々です．`+` で足し，ダブルクリックで名前を変え，`×` で消し，押すか Ctrl+Tab で切り替えます．
- **整列**: 上の「整列」を押すと，選んでいるタブの箱を，線の向きに沿って並べ直します（作る箱が左，使う箱が右）．変わるのは位置だけで，Ctrl+Z の 1 回で全部の箱が元の位置に戻ります．
- **収支**: 右の欄に，選んでいるタブの計画の不足・外から要る量・余る量・捨てる量と，機械の台数・労働者・電力の合計が出ます．
- **保存**: 計画をファイル（`*.fplan`）に保存して，あとで開けます．1 回の保存で，全部のタブを書きます．元に戻す・やり直しは，ファイルに 1 本です（消したタブも戻せます．別のタブの編集を元に戻すと，そのタブへ切り替わります）．タブが 2 つ以上ある計画と，タブに名前を付けた計画は，1.2.2 以前では開けません（「新しい版」と出ます．中身は壊れません）．タブが 1 つで名前を付けていなければ，これまでと同じ形で保存します．
- **データの切り替え**: セーブごとのデータを選べます．計画の中に，いまのデータに無い機械があっても，計画からは消えません．
- **22 の言語**: ゲームと同じ言語に対応します．上の帯で，その場で切り替えられます（[対応する言語](#対応する言語)）．
- **テーマ**: ダーク・ホワイト・メンヘラピンク・地雷系を，「設定」→「テーマ」で選べます．

量の単位は，月あたりです．

### 対応する言語

English, English (UK), Català, Čeština, Deutsch, Español, Eesti, Français, Magyar, Italiano, 日本語, 한국어, Norsk bokmål, Nederlands, Polski, Português (Brasil), Русский, Svenska, Türkçe, Українська, 简体中文, 繁體中文．

- はじめて起動するときは，Windows の表示言語に合う言語を選びます．合うものが無ければ英語です．上の帯でいつでも変えられ，選んだ言語は覚えます．
- 製品・レシピ・建物の名前は，書き出したデータのものです．データには，書き出したときのゲームの言語と，英語の名前が入っています．画面の言語の名前がデータに無ければ，英語の名前を出します．ほかの言語で見たいときは，ゲームの言語を変えて書き出し直してください．
- 書き出し MOD のゲーム内のボタンと知らせは，ゲームの言語で出ます．
- **英語と日本語のほかの訳は，機械翻訳です．** 直しは歓迎します．`src/YuukaDev.FactoryPlanner.App/Localization/Strings/<コード>.json`（例: `de.json`．元は `en.json` で，`{0}` などの差し込みは残してください）を直してプルリクエストを送るか，[issue](https://github.com/yuuka-dev/factory-planner/issues) で知らせてください．MOD のゲーム内の文言は `src/YuukaDev.FactoryPlanner.Export/ModTexts.cs` にあります．

### はじめ方

#### 前提条件

- Windows 11
- アプリを動かす: [.NET 11 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/11.0)
- 自分のセーブのデータを使う: ゲーム本体（v0.8.9）と，書き出し MOD（ゲームが無くても，アプリに入っている見本のデータで試せます）
- ソースからビルドする: .NET SDK 11，PowerShell 7（`pwsh`）

#### 配布物から入れる

1. [Releases](https://github.com/yuuka-dev/factory-planner/releases) から `FactoryPlanner-vX.Y.Z-win-x64.zip` を取り，好きな場所に展開して，`FactoryPlanner.exe` を起動します．EXE には署名を付けていないので，はじめて起動するときに Windows の警告が出ることがあります．
2. 自分のセーブのデータを使うときは，`FactoryPlannerExport-vX.Y.Z.zip` を取って展開し，中の `FactoryPlannerExport` フォルダを `%APPDATA%\Captain of Industry\Mods\` に置きます．ゲームを起動し直し，セーブを読み込むときに，MOD の一覧で「Factory Planner Export」を有効にします．

MOD を外すときは，そのフォルダを消します．書き出したデータは `%LOCALAPPDATA%\FactoryPlanner\datasets` に残ります．要らなければ消してください．

#### ソースからビルドする

1. アプリを作ります．リポジトリの直下で実行します．

   ```powershell
   pwsh -NoProfile -File tools\publish.ps1
   ```

   `artifacts\FactoryPlanner\FactoryPlanner.exe` ができます．

2. 書き出し MOD を入れます（自分のセーブのデータを使うとき）．

   `mod\FactoryPlannerExport\Local.props.example` を，同じフォルダに `Local.props` という名前で写し，中のパスを，その PC のゲームの場所に直します．そのあと，次を実行します．

   ```powershell
   pwsh -NoProfile -File tools\install.ps1
   ```

   MOD は `%APPDATA%\Captain of Industry\Mods\FactoryPlannerExport\` に置かれます．ゲームを起動し直し，セーブを読み込むときに，MOD の一覧で「Factory Planner Export」を有効にします．

   外すときは `tools\uninstall.ps1` を使います（書き出したデータは消しません）．

### デモ

ライブデモはありません（Windows のデスクトップアプリです）．

| 機能 | スクリーンショット |
|---|---|
| 中心の画面（箱と線，1 つの素材に絞った左のレシピの一覧，右の収支） | ![中心の画面](./SampleImage/main.png) |
| 素材の一覧（素材ごとの，作るレシピの数と使うレシピの数） | ![素材の一覧](./SampleImage/products.png) |
| 建物の一覧（建物ごとのレシピの数） | ![建物の一覧](./SampleImage/buildings.png) |

画像は，英語の画面で撮ったものです．

#### 使い方

1. ゲームで，MOD を有効にしたセーブを読み込みます．MOD が，そのセーブのデータを書き出します．
2. `FactoryPlanner.exe` を起動します（ゲームは終了していてかまいません）．上の「データ」で，使うセーブのデータを選びます．
3. 左の一覧からレシピを押して，箱を足します．検索の欄で絞り込めます．
4. 素材や建物からレシピを探すときは，左の欄の「素材」「建物」のタブを使います．行を押すと，「レシピ」のタブがその素材（建物）のレシピだけになります．札の `×` で，絞り込みをやめます．
5. 出口の丸から入口の丸へ引いて，線でつなぎます．丸を押すと，つなぐ相手の候補が出ます．
6. 箱の台数を変えると，流量と過不足，右の収支が変わります．
   箱が散らかってきたら，上の「整列」を押すと，並べ直せます．
7. 同じファイルの中に別の計画を立てるときは，上の帯のすぐ下のタブの並びにある `+` を押します．タブをダブルクリックすると，名前を変えられます．
8. 「ファイル」から，計画を保存します．

#### ゲームの工場を取り込む

1. 書き出し MOD を入れて有効にした状態で，セーブを読み込みます．
2. ゲームの画面の左下の道具の並びにある，「Factory Planner へ書き出す」ボタンを押します．
3. 工場をドラッグして囲み，左ボタンを離すと，その範囲を書き出します．やめるときは，右クリックか Esc です．
4. そのセーブのデータを開いているアプリに，新しいタブ（「取り込み」と日時）ができ，機械の箱と線が，整列した状態で置かれます．ほかのタブは変わりません．アプリを閉じているときは，ファイルが残り，次にそのデータを開いたときに取り込みます．

取り込まれるもの:

- レシピを 1 つ以上割り当てた機械．建物とレシピが同じ機械は，1 つの箱にまとめます．四角に少しでも掛かっていれば，中とみなします．
- 複数のレシピを割り当てた機械は，1 台をレシピの数で割って数え（2 つなら 0.5 台ずつ），箱ごとに切り上げます．
- 線になるのは，コンベアとパイプのつながりだけです（分岐，ソーター，リフト，倉庫をはさむ道と，四角の外を回る道もたどります）．**トラックで運ぶ分は線になりません**．取り込んだあと，手でつないでください．
- 機械のほかの建物（発電機，原子炉，農場，集落の建物など）は，箱になりません．数を知らせるのは，コンベアやパイプの口がある建物だけです（口が無い建物は数えません）．コンベア，パイプ，分岐，倉庫などは，線をたどるのに使うだけで，これも数えません．

ゲームやデータが無いときは，起動したあとの案内にある「見本のデータで試す」を押すと，架空の小さなデータで試せます．

### このプロジェクトについて

- **非公式の道具です．** Captain of Industry の開発元（MaFi Games）とは関係がありません．
- **外部へ通信しません．** MOD もアプリも，ネットワークを使いません．
- **ゲームのファイルとデータは，このリポジトリにも配布物にも入っていません．** 計画に使うデータは，自分のゲームから，MOD が自分の PC の中に書き出します．例外は `SampleImage` の画像だけです（作者のゲームから書き出したデータで動かした画面を撮ったもの）．
- MOD は，ゲームの状態を変えません．セーブにも何も保存しません．

### ライセンス

[GPL-3.0-only](LICENSE)

- 対象は，このリポジトリにある，作者が書いたコードと文書です．
- Captain of Industry の本体・DLL・画像・文章・データは，MaFi Games のものです．このリポジトリにも配布物にも入っておらず，このライセンスの対象ではありません．MOD が書き出したデータも同じです（ゲームのデータなので，ほかの人に配らないでください）．`SampleImage` の画像に写っているゲームのアイコンと名前も，MaFi Games のものです．
- アプリには Nodify（MIT）を同梱しています．[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) を参照．
- 書き出し MOD は，[MaFi Games の MOD ポリシー](https://coigame.com/modding-policy) に従って，無料で配ります．
