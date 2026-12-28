# リリースの手順（作者向け）

タグを push すると，GitHub Actions（`.github/workflows/release.yml`）がアプリの zip を作り，下書きのリリースに付ける．
書き出し MOD の zip だけは，手元で作って足す（ビルドに本体の DLL が要り，本体の DLL は配れないので，GitHub の上では作れない）．

版は 2 か所にあり，同じ値にする．違っていると，`tools\release.ps1` が何も作らずに止まる．

- `Directory.Build.props` の `Version`
- `mod\FactoryPlannerExport\manifest.json` の `version`

## 手順

1. `dev` から `release/vX.Y.Z` を切る．
2. 版を上げる（上の 2 か所）．コミットする．
3. 手元で，配るものを作って確かめる．

   ```powershell
   pwsh -NoProfile -File tools\release.ps1 -Version vX.Y.Z
   ```

   `artifacts\release` に zip が 2 つできる．展開して，EXE が起動することと，MOD がゲームで読み込まれることを見る．
4. `main` への PR を出して，マージする．
5. `main` にタグを打って，push する．ここで GitHub Actions が動く（ビルド，テスト，版の確認，アプリの zip，下書きのリリース）．

   ```powershell
   git switch main
   git pull
   git tag vX.Y.Z
   git push origin vX.Y.Z
   ```

6. 同じコミットで MOD の zip を作り，下書きに足す．

   ```powershell
   pwsh -NoProfile -File tools\release.ps1 -Version vX.Y.Z -Target Mod
   gh release upload vX.Y.Z artifacts\release\FactoryPlannerExport-vX.Y.Z.zip
   ```

7. 下書きの文面（`docs\release-notes.md` と，自動で付く変更の一覧）を読み，zip が 2 つ付いていることを見てから，公開する．

   ```powershell
   gh release edit vX.Y.Z --draft=false
   ```

   「release not found」と出たら（v1.0.0 のときに出た．下書きは，タグの名前で引けないことがある），番号で指定する．

   ```powershell
   gh api repos/yuuka-dev/factory-planner/releases --jq '.[] | "\(.id) \(.tag_name) draft=\(.draft)"'
   gh api -X PATCH repos/yuuka-dev/factory-planner/releases/<番号> -F draft=false -f make_latest=true
   ```

8. `release/vX.Y.Z` を `dev` に取り込む（版を上げたコミットを `dev` に戻す）．

試しの版を出すときは，`release/vX.Y.Z` の上で `vX.Y.Z-rc1` のようなタグを打つ．下書きはプレリリースになる．

## 配るものの決まり

- 無料で配る．本体のファイル（DLL，画像，文章，データ）は入れない．実機から書き出したデータセットも入れない．
- zip に入れるファイルは，`tools\release.ps1` が名前を決め打ちしている．足すときは，スクリプトの一覧も直す．
- MOD の名前と ID に「COI」「Captain of Industry」を入れない．

## 公開にあたって決めたこと

- 開発元（MaFi Games）へは，先には確認しない（作者の決定 2026-12-29）．言われたら，その内容に合わせて直す（MOD ポリシーでは，開発元は変更や削除を求めることができる）．連絡先は <https://coigame.com/Contact>．
- ライセンスは GPL-3.0-only のまま．本体と組み合わせて使うことを認める追加の許可（GPL 3 の 7 節）は付けない（作者の決定 2026-12-29）．
- MOD ポリシー 4.3 の表示（本体のコードを参照していることの 2 文）は，今は載せない．開発元から言われたら足す（文面はポリシーのページから写す）．
- `tools\compare-with-dashboard.ps1` は残す（作者の決定 2026-12-29）．書き出し MOD の出力を，別の MOD（非公開の factory-dashboard）が返すレシピの一覧と突き合わせる検算で，その MOD を入れている PC でしか使えない．
- README の画像（`SampleImage`）は，本物のデータで撮ってある（作者の決定）．ゲームのアイコンと名前が写っている．開発元から言われたら，見本のデータ（架空の名前と色つきの四角）で撮り直す．
- 2026-12-29 に，リポジトリを公開し，v1.0.0 を出した．CI とリリースの流れは，GitHub の上で確かめてある（試しのタグ `v1.0.0-rc1` で下書きを作って確かめ，下書きとタグは消した）．
