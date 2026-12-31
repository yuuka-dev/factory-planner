## Install / 入れ方

- **App / アプリ** — `FactoryPlanner-…-win-x64.zip`
  - Unzip it anywhere and run `FactoryPlanner.exe`. Requires the [.NET 11 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/11.0). The EXE is not code-signed, so Windows may show a warning the first time.
  - 好きな場所に展開して `FactoryPlanner.exe` を起動します．[.NET 11 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/11.0) が要ります．EXE には署名を付けていないので，はじめて起動するときに Windows の警告が出ることがあります．
- **Export mod / 書き出し MOD** — `FactoryPlannerExport-….zip`
  - Unzip it and put the `FactoryPlannerExport` folder into `%APPDATA%\Captain of Industry\Mods\`. Restart the game and enable "Factory Planner Export" when you load a save.
  - 展開して，中の `FactoryPlannerExport` フォルダを `%APPDATA%\Captain of Industry\Mods\` に置きます．ゲームを起動し直し，セーブを読み込むときに「Factory Planner Export」を有効にします．

## Updating / 更新するとき

- Replace both the app and the export mod with the same version, then load your save again (with the mod enabled) so the data is exported again. What changed is in the [CHANGELOG](https://github.com/yuuka-dev/factory-planner/blob/main/CHANGELOG.md).
- アプリと書き出し MOD の両方を，同じ版に入れ替えます．そのあと，MOD を有効にしてセーブを読み込み直すと，データが書き出し直されます．変わった点は [CHANGELOG](https://github.com/yuuka-dev/factory-planner/blob/main/CHANGELOG.md) にあります．
- Since 1.3.0, a plan file with two or more tabs, or with a renamed tab, cannot be opened by 1.2.2 or earlier (it says the file is from a newer version; nothing is damaged). A file with a single unnamed tab is written exactly as before.
- 1.3.0 から，タブが 2 つ以上ある計画と，タブに名前を付けた計画は，1.2.2 以前では開けません（「新しい版」と出ます．中身は壊れません）．タブが 1 つで名前を付けていなければ，これまでと同じ形で保存します．

This is an unofficial tool, not affiliated with MaFi Games. It makes no network connections. See the [README](https://github.com/yuuka-dev/factory-planner#readme) for details.

非公式の道具です（MaFi Games とは関係がありません）．外部へは通信しません．詳しくは [README](https://github.com/yuuka-dev/factory-planner#readme) を見てください．
