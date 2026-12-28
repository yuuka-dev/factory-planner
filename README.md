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
- **Machine counts**: set the number of machines per node. Each port shows its surplus or shortage.
- **Suggestions**: click a port to see the recipes that make or use that product, and add a node with the required machine count.
- **Product and building lists**: the "Products" and "Buildings" tabs on the left show, per product, how many recipes make it and use it, and per building, how many recipes it has. Click a row to narrow the recipe list to that product or building.
- **Manual nodes**: place nodes with a fixed amount, such as "brought in from outside" or "sent elsewhere".
- **Balance**: the panel on the right shows, for the whole plan, shortages, required imports, surpluses and discarded amounts, plus total machines, workers and electricity.
- **Saving**: save a plan to a file (`*.fplan`) and open it later. Undo and redo are supported.
- **Switching datasets**: choose the dataset of each save. Machines that are missing from the current dataset stay in the plan.
- **Japanese and English**: switch the UI text and the product and building names at any time.

Amounts are per month.

### Tech stack

| Category | Technology |
|---|---|
| Language | C# |
| App | .NET 11, WPF, Nodify 7.3.0 (node editor) |
| Export mod | .NET Framework 4.8 (required by the game's mod system) |
| Tests | xUnit v3 (Microsoft Testing Platform), coverlet |
| Development | Visual Studio 2026 Insiders, .NET SDK 11 |
| Scripts | PowerShell 7 |

### Architecture

```
Game (with mods)
 └ Export mod (FactoryPlannerExport. C#, net48)
      writes after a save is loaded and when research changes
            │ writes
            ▼
 %LOCALAPPDATA%\FactoryPlanner\datasets\<game name>\
   ├ dataset.json        buildings, recipes, products, names, mod list
   └ icons\*.png         product and building icons
            ▲
            │ reads only
 App (FactoryPlanner.exe. C#, .NET 11)
   ├ Core   dataset loading, plans, calculation, plan files (no UI dependency)
   └ App    UI (WPF + Nodify)

 Plan files (*.fplan) ... saved wherever you choose
```

The mod and the app are connected only through files. Neither assumes the other is running.

See the [design document](docs/superpowers/specs/2026-12-27-factory-planner-foundation-design.md) for details (in Japanese).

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

#### Tests / coverage

```powershell
dotnet test --solution FactoryPlanner.slnx
```

Coverage (Core, which handles calculation and saving):

```powershell
dotnet test --project tests/YuukaDev.FactoryPlanner.Core.Tests --coverlet --coverlet-include "[YuukaDev.FactoryPlanner.Core]*"
```

The coverage result is written to `TestResults\coverage.cobertura.*.xml`.

The tests use only a hand-made, fictional sample dataset (`tests/data/sample`). The game is not required.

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
7. Save the plan from "File".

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
- **台数**: 箱ごとに台数を指定できます．入口・出口ごとに，余りと不足が出ます．
- **候補**: 丸を押すと，その製品を作るレシピ・使うレシピの候補が出て，必要な台数つきで箱を足せます．
- **素材と建物の一覧**: 左の欄の「素材」「建物」のタブで，素材ごとの「作るレシピの数・使うレシピの数」と，建物ごとのレシピの数を見られます．行を押すと，その素材を作る・使うレシピ（その建物のレシピ）だけに絞れます．
- **手入力の箱**: 「外から持ってくる」「ほかへ出す」のように，量を手で決める箱を置けます．
- **収支**: 右の欄に，計画全体の不足・外から要る量・余る量・捨てる量と，機械の台数・労働者・電力の合計が出ます．
- **保存**: 計画をファイル（`*.fplan`）に保存して，あとで開けます．元に戻す・やり直しができます．
- **データの切り替え**: セーブごとのデータを選べます．計画の中に，いまのデータに無い機械があっても，計画からは消えません．
- **日本語と英語**: 画面の文字と，製品・建物の名前を，その場で切り替えられます．

量の単位は，月あたりです．

### 技術スタック

| カテゴリ | 技術 |
|---|---|
| 言語 | C# |
| アプリ | .NET 11，WPF，Nodify 7.3.0（箱と線の編集面） |
| 書き出し MOD | .NET Framework 4.8（ゲームの MOD の仕組みに合わせる） |
| テスト | xUnit v3（Microsoft Testing Platform），coverlet |
| 開発環境 | Visual Studio 2026 Insiders，.NET SDK 11 |
| スクリプト | PowerShell 7 |

### アーキテクチャ

```
ゲーム（MOD 入り）
 └ 書き出し MOD（FactoryPlannerExport．C#，net48）
      セーブを読み込んだあとと，解放が変わったときに書く
            │ 書く
            ▼
 %LOCALAPPDATA%\FactoryPlanner\datasets\<ゲーム名>\
   ├ dataset.json        建物・レシピ・製品・名前・MOD の一覧
   └ icons\*.png         製品と建物のアイコン
            ▲
            │ 読むだけ
 アプリ（FactoryPlanner.exe．C#，.NET 11）
   ├ Core   データの読み込み，計画，計算，計画ファイル（画面に依存しない）
   └ App    画面（WPF + Nodify）

 計画ファイル（*.fplan）… 自分で選んだ場所に保存
```

MOD とアプリは，ファイルだけでつながります．どちらも，相手が動いていることを前提にしません．

詳細は [設計書](docs/superpowers/specs/2026-12-27-factory-planner-foundation-design.md) を参照．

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

#### テスト/カバレッジ

```powershell
dotnet test --solution FactoryPlanner.slnx
```

カバレッジ（計算と保存を受け持つ Core）:

```powershell
dotnet test --project tests/YuukaDev.FactoryPlanner.Core.Tests --coverlet --coverlet-include "[YuukaDev.FactoryPlanner.Core]*"
```

カバレッジの結果は，`TestResults\coverage.cobertura.*.xml` に出ます．

テストは，手で作った架空の見本のデータ（`tests/data/sample`）だけを使います．ゲームは要りません．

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
7. 「ファイル」から，計画を保存します．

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
