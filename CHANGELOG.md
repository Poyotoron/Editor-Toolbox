# Changelog

このプロジェクトの変更履歴。バージョニングは [Semantic Versioning](https://semver.org/lang/ja/) に従う。

## [0.4.0] - 2026-11-30

複数の unitypackage を順番にインポートするウィンドウを追加した。うまく動いていなかった Prefab Variant の名前の機能を削除した。

### Added
- **unitypackage の連続インポート**: `Tools > Poyo's Editor Toolbox > Import Packages…` のウィンドウに unitypackage を並べ、上から順にインポートできる。ほかの機能と違って ON / OFF の項目は無く、このウィンドウで始めたときだけ動く。
  - インポートするファイルを前もって選べる。Unity のインポート画面と同じく、プロジェクトに無いファイルに NEW、中身が違うファイルに更新のマークを付け、中身が同じファイルは灰色にしてインポートしない。
  - Irodori Colorizer がオンなら、フォルダに付ける色ラベルを前もって選べる。インポートしたあとに付く。同じフォルダが複数の unitypackage に入っていても、ラベルは 1 つにそろう。前から付いているラベルは灰色で表示する。
  - スクリプトを含む unitypackage のあとは、コンパイルが終わってから次へ進む。途中で失敗したら止め、原因を直せば失敗した行から続けられる。
  - 完了通知は、unitypackage ごとではなく、全部終わったときに 1 回だけ出す。

### Removed
- **Prefab Variant の名前の機能**（`Prefab Variant の名前に「Variant」を付けない`）を削除した。Variant の名前は Unity の標準どおり「〇〇 Variant」になる。

## [0.3.0] - 2026-11-05

名前を「Marshmallow Jar」から「Poyo's Editor Toolbox」に変えた。lilToon と Poiyomi の距離クリッピングキャンセラーをまとめて切り替えるページを追加した。

### Added
- **距離クリッピングキャンセラー**: `Project Settings > Poyo's Editor Toolbox > Clipping Canceller` で、lilToon（プロジェクトのすべてのマテリアルで共通の設定）と Poiyomi（`Assets` にあるマテリアルをまとめて）の距離クリッピングキャンセラーを切り替えられる。ほかの機能と違って ON / OFF の項目は無く、このページで切り替えたときだけ書き換える。
  - lilToon は 2.0.0 以上が要る。lilToon の「シェーダー設定」にある距離クリッピングキャンセラーと同じ設定を切り替え、シェーダーを作り直す。
  - Poiyomi は除外リストに入れたマテリアルを変えず、行ごとに切り替えられる。親の値に従う Variant は変えない。ロック中のマテリアルは、ThryEditor 2.74.3 以上が入っていればロックを解除してから変える。Undo では戻せない。

### Changed
- **名前を変えた。** 表示名は「Poyo's Editor Toolbox」、パッケージ ID は `net.maaaaa.editor-toolbox`、メニューは `Tools > Poyo's Editor Toolbox`、設定のページは Preferences と Project Settings の `Poyo's Editor Toolbox` になった。リポジトリは [Poyotoron/Editor-Toolbox](https://github.com/Poyotoron/Editor-Toolbox)、ドキュメントは [https://ghp.maaaaa.net/Editor-Toolbox/](https://ghp.maaaaa.net/Editor-Toolbox/) に移った。
- **旧版は自動で外れる。** `package.json` の `legacyPackages` に旧 ID を書いたので、VCC / ALCOM で新版を入れると旧版が削除される。旧版と同じプロジェクトに入っている間は、二重に動かないよう機能を止め、設定のページと Console で旧版の削除を案内する。
- **設定を引き継ぐ。** `ProjectSettings/MarshmallowJar.asset`・`ProjectSettings/MarshmallowJar.IrodoriColorizer.asset`・`UserSettings/MarshmallowJar.asset` を `EditorToolbox` の名前の新しいファイルに、全体設定を新しいキーに写す。旧いファイルとキーは残す（ほかのプロジェクトで旧版を使っているかもしれないため）。Webhook で送る内容を変えていなければ、送信者名の既定は「Poyo's Editor Toolbox」になる。
- 画面の文言をいくつか直した（「オーバーライド」を「上書き」に、など）。

## [0.2.1] - 2026-10-15

Continuous Avatar Uploader の連続アップロードの通知が、完了ダイアログを閉じるまで届かなかった不具合を直した。
Webhook で送る内容を欄ごとに編集できるようにし、アセットのコピーを好きな場所に保存するボタンを追加した。

### Added
- **コピーを保存**: アセットの Inspector に `コピーを保存…` ボタンを出し、保存先と名前を選んでコピーを作れるようにした（`Inspector に「コピーを保存…」ボタンを出す`。最初はオフ）。`Packages/` の中のアセットも `Assets/` にコピーできる。同じ名前のファイルがあるときは上書きしない。
- **Webhook のかんたん編集**: 送る内容を、送信者名・アイコンの URL・メッセージ・タイトル・本文・フッターの欄ごとに編集できる。JSON の直接編集とはタブで切り替えられ、どちらで変えても同じ内容に反映される。JSON で書き足したほかの項目は、かんたん編集で欄を変えても残る。
- **差し込みボタン**: `{title}` `{message}` `{result}` `{project}` `{time}` をボタンで入れられる。マウスを乗せると、何に置き換わるかを表示する。

### Fixed
- **連続アップロードの通知**: Continuous Avatar Uploader の連続アップロードが終わったとき、完了ダイアログの OK を押すまで通知が届かなかった。最後のアップロードが終わった時点で、ダイアログより前に知らせるようにした。失敗で打ち切られたときも同じ。

## [0.2.0] - 2026-10-15

機能のオン・オフを全プロジェクト共通の全体設定で決め、プロジェクトごとに上書きできるようにした。他の拡張とぶつからないよう、最初はすべての機能をオフにした。
時間のかかる処理が終わったら音と Webhook で知らせる、完了通知を追加した。

### Added
- **全体設定**: `Tools > Marshmallow Jar > Preferences…`（Preferences の `Marshmallow Jar` ページ）で、各機能のオン・オフを全プロジェクト共通で決められる。
- **プロジェクトごとの上書き**: Project Settings の `Marshmallow Jar` ページで切り替えた項目は、そのプロジェクトだけの上書きになる。上書きした項目は両方のページで青（値は全体設定と同じ）またはオレンジ（値が違う）で表示し、「全体設定に戻す」で外せる。
- **完了通知**: VRChat へのアップロード（アバター・ワールド）、Continuous Avatar Uploader の連続アップロード、もちふぃった～ の衣装変換、Play モードへの切り替え、パッケージのインポートとスクリプトのコンパイルが終わったら、音と Webhook で知らせる。イベントごとに音・Webhook をオン・オフでき、Discord 向けのテンプレートを同梱した。
  - マルチプラットフォームのアップロードと連続アップロードは、すべて終わってから 1 回だけ知らせる。
  - Play モードとインポート・コンパイルは、設定した時間（既定 30 秒）より短く終わったときは知らせない。
  - 音・Webhook URL・本文のテンプレート・時間は、プロジェクトごとに上書きできる。上書きは共有されない `UserSettings/` に保存する。
- **メニュー**: Project / Hierarchy の右クリック `Marshmallow Jar` に `Preferences…` を追加した。

### Changed
- **最初はすべての機能がオフ**: 導入した時点では、どの機能も動かない。使う機能を全体設定でオンにする。
- **0.1.0 からの更新**: 0.1.0 でプロジェクトごとに保存していたオン・オフは引き継がず、全体設定に従う。全体設定がまだ無い PC では、すべてオフで作る。Hierarchy の位置、確認しないシーン、スライダーの範囲、Irodori Colorizer のラベルはそのまま残る。
- **Irodori Colorizer のオン・オフ**: Irodori Colorizer のページの「有効」をなくし、`Marshmallow Jar` のページの「Irodori Colorizer を使う」（全体設定と上書き）に移した。オフの間はラベルの右クリックメニューも無効になる。付けた色は消えない。
- **メニュー名**: `Settings…` を `Project Settings…` に改名した（`Tools` と右クリックの両方）。

## [0.1.0] - 2026-10-10

最初のリリース。Unity エディタの細かい手間を減らす機能と、単体で配布していた Irodori Colorizer をまとめた。
各機能は Project Settings の `Marshmallow Jar` ページで個別にオン・オフできる。

### Added
- **設定画面**: `Tools > Marshmallow Jar > Settings…`、または Project / Hierarchy の右クリック `Marshmallow Jar > Settings…` から開く。
- **Hierarchy のチェックボックス**: 行の右端で表示（Active）と EditorOnly タグを切り替えられる。複数選択でまとめて切り替えられ、元に戻すにも対応する。独自のタグが付いた行では EditorOnly を切り替えない。他の拡張のボタンと重ならないよう、右端からの距離を調整できる。
- **Prefab Variant の名前**: Variant を作ったとき、末尾の「Variant」を外した名前で保存する。同じフォルダに同じ名前の Prefab があるときは付けたままにする。
- **シーンのライティング**: 新しいシーンを、アバターの色味を確かめやすいライティング（無彩色の環境光、白い Directional Light）と視野角 40 の Scene ビューで作る。既存のシーンは、開いたときに確認ウィンドウを出してから変換する。確認は `Tools > Marshmallow Jar > Scene Lighting` からも選べる。
- **VRChat SDK への自動入力**: 初めてアップロードするアバターの名前とサムネイルが空なら、アバターの名前と Scene ビューの画像を入れる。VRChat SDK - Avatars 3.10.0 以降が必要。
- **Inspector を別ウィンドウで開く**: Inspector のヘッダーのボタンから、選んでいるオブジェクトを固定したウィンドウを開く。
- **ブレンドシェイプのスライダー**: 下限と上限を決めたスライダーでブレンドシェイプを動かすウィンドウ。検索と「0 以外」の絞り込みに対応し、元に戻す、Prefab の override、Animation の記録に乗る。
- **Irodori Colorizer**: Project / Hierarchy の行に色付きのラベルを付ける機能を収録した。右クリックメニューは `Marshmallow Jar` の下に移り、設定は `Project Settings > Marshmallow Jar > Irodori Colorizer` に移った。
- **Irodori Colorizer の色で絞り込む**: 選んだ色のラベルが付いたアセットと、そのフォルダの中身・親フォルダ以外の行を、Project ウィンドウで暗く表示する。

### Changed
- **単体版の Irodori Colorizer からの移行**: 単体版の設定を自動で引き継ぐ。単体版が入っている間は、二重に色が付かないよう Marshmallow Jar 側の色付けを止め、Console と設定画面で単体版の削除を案内する。

### Fixed
- **Irodori Colorizer**: Packages 内のパッケージのフォルダに色を付けると、選択していないときにパッケージの表示名ではなくフォルダ名が表示されていたのを直した。
