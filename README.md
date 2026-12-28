# Factory Planner

[![License: GPL v3](https://img.shields.io/badge/License-GPLv3-blue.svg)](https://www.gnu.org/licenses/gpl-3.0)
[![.NET](https://img.shields.io/badge/.NET-11-512BD4.svg)](https://dotnet.microsoft.com/)

> **一言で説明**: Captain of Industry の生産ラインを，ゲームを起動せずに画面の上で組み，過不足を確かめる Windows アプリです．MOD を入れたセーブのレシピで計画できます．

![中心の画面](./SampleImage/main.png)

（画面の画像は，作者があとで撮って置きます．それまでは表示されません．）

## 概要

機械を箱として並べ，線でつないで，生産ラインの過不足を見るための道具です．2 つの部品でできています．

- **書き出し MOD**（`FactoryPlannerExport`）: ゲームの中で動き，いまのセーブで使える建物・レシピ・製品と，その名前・アイコンを，ファイルに書き出します．
- **アプリ**（`FactoryPlanner.exe`）: 書き出されたファイルを読んで，計画を組みます．ゲームが起動していなくても動きます．

対象のゲームは Captain of Industry v0.8.9（Update 4）です．

### なぜ作ったのか

- MOD を入れて遊んでいるので，MOD のレシピにも対応した生産プランナーが欲しかった．
- ゲームを起動していなくても，単体のアプリとして使いたかった．
- 計画した工場を，保存しておきたかった．
- セーブによって，有効にしている MOD が違う．そのセーブで無効な MOD のレシピが混ざらないようにしたかった．

## 主な機能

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

## 技術スタック

| カテゴリ | 技術 |
|---|---|
| 言語 | C# |
| アプリ | .NET 11，WPF，Nodify 7.3.0（箱と線の編集面） |
| 書き出し MOD | .NET Framework 4.8（ゲームの MOD の仕組みに合わせる） |
| テスト | xUnit v3（Microsoft Testing Platform），coverlet |
| 開発環境 | Visual Studio 2026 Insiders，.NET SDK 11 |
| スクリプト | PowerShell 7 |

## アーキテクチャ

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

## はじめ方

### 前提条件

- Windows 11
- アプリを動かす: .NET 11 Desktop Runtime
- ビルドする: .NET SDK 11，PowerShell 7（`pwsh`）
- 自分のセーブのデータを使う: ゲーム本体（v0.8.9）と，このリポジトリの書き出し MOD（ゲームが無くても，アプリに入っている見本のデータで試せます）

### セットアップ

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

### テスト/カバレッジ

```powershell
dotnet test --solution FactoryPlanner.slnx
```

カバレッジ（計算と保存を受け持つ Core）:

```powershell
dotnet test --project tests/YuukaDev.FactoryPlanner.Core.Tests --coverlet --coverlet-include "[YuukaDev.FactoryPlanner.Core]*"
```

カバレッジの結果は，`TestResults\coverage.cobertura.*.xml` に出ます．

テストは，手で作った架空の見本のデータ（`tests/data/sample`）だけを使います．ゲームは要りません．

## デモ

ライブデモはありません（Windows のデスクトップアプリです）．

| 機能 | スクリーンショット |
|---|---|
| 中心の画面（箱と線，左の一覧，右の収支） | ![中心の画面](./SampleImage/main.png) |

### 使い方

1. ゲームで，MOD を有効にしたセーブを読み込みます．MOD が，そのセーブのデータを書き出します．
2. `FactoryPlanner.exe` を起動します（ゲームは終了していてかまいません）．上の「データ」で，使うセーブのデータを選びます．
3. 左の一覧からレシピを押して，箱を足します．検索の欄で絞り込めます．
4. 素材や建物からレシピを探すときは，左の欄の「素材」「建物」のタブを使います．行を押すと，「レシピ」のタブがその素材（建物）のレシピだけになります．札の `×` で，絞り込みをやめます．
5. 出口の丸から入口の丸へ引いて，線でつなぎます．丸を押すと，つなぐ相手の候補が出ます．
6. 箱の台数を変えると，流量と過不足，右の収支が変わります．
7. 「ファイル」から，計画を保存します．

ゲームやデータが無いときは，起動したあとの案内にある「見本のデータで試す」を押すと，架空の小さなデータで試せます．

## このプロジェクトについて

- **非公式の道具です．** Captain of Industry の開発元（MaFi Games）とは関係がありません．
- **外部へ通信しません．** MOD もアプリも，ネットワークを使いません．
- **ゲームのファイル・画像・数字は，このリポジトリに入っていません．** 計画に使うデータは，自分のゲームから，MOD が自分の PC の中に書き出します．
- MOD は，ゲームの状態を変えません．セーブにも何も保存しません．

## ライセンス

[GPL-3.0-only](LICENSE)
