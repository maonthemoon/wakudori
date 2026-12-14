# Wakudori(枠撮り)

同じ範囲を, 何度でも撮れるWindows用スクリーンショットツール.

<a href="https://maonthemoon.github.io/wakudori/">
  <picture>
    <source media="(max-width: 767px) and (prefers-color-scheme: dark)" srcset="docs/images/demo-narrow-dark.webp">
    <source media="(max-width: 767px)" srcset="docs/images/demo-narrow-light.webp">
    <source media="(prefers-color-scheme: dark)" srcset="docs/images/demo-dark.webp">
    <img src="docs/images/demo-light.webp" alt="Wakudoriの動くデモ: 前回の範囲をそのまま撮る, 名前を付けて保存する, 呼び出す, 枠を合わせる, 編集の窓で書き込んで貼る, 一覧を整える">
  </picture>
</a>

[ダウンロード](https://github.com/maonthemoon/wakudori/releases/latest) | [紹介のページ](https://maonthemoon.github.io/wakudori/)(6つの場面を選んで見られます) | [マニュアル](https://maonthemoon.github.io/wakudori/manual.html)

ホットキーを押すと, 前に撮った範囲がそのまま出ます. あとは`Enter`で撮るだけ. よく撮る範囲は, 名前を付けて残せます.

## 強み

Windows標準のスクリーンショット(Snipping Toolなど)では, 撮るたびに範囲を選び直します. 手間がかかり, 前の画像と少しずつずれます. Wakudoriは, 一度決めた範囲を使い回します.

- **前と同じ範囲は, `Enter`だけ**: 前に撮った範囲に, はじめから枠が出ています. 準備は要らず, 2枚目からもうドラッグしません.
- **よく撮る範囲は, 名前で呼び出す**: `Ctrl+S`で名前を付けると, 撮る画面の上に並びます. 乗せれば下見, クリックか数字キー`1`〜`9`で呼び出しです.
- **いつ撮っても, 位置も大きさも同じ**: 一度だけ, 矢印キーで1pxずつ合わせておけば, 来週も同じ範囲です. 先週の画像と, そのまま見比べられます.
- **ファイル名で, 何の画像か分かる**: 保存した範囲で撮ると, `20261126_091500_KPI.png`のように日時の後ろに範囲の名前が付きます.

モニター全体の撮影(`F`)もできます. 撮った画像は, クリップボードとPNGの両方に出ます(`E`で撮ったときは, クリップボードだけ).

`E`で撮ると, 撮った画像を動かせる窓で開きます. 横に置いて見ながら作業でき, 文字, 四角, 丸, 三角, 線, 矢印, ペン, 黒塗りを書き込めます. 置いた文字や図形は, 窓を閉じるまで選び直して動かす・伸ばす・色を変えることができ, 消しゴムでこすって消すこともできます. `E`で撮った画像はクリップボードにだけ入り, `Ctrl+S`を押したときに保存します.

枠を置いたまま見張って, 中身が変わるたびに自動で撮ることもできます(`W`). 会議で共有された資料のページ送りを, 1枚ずつ撮り残すのに使えます. 撮影や保存が許されている資料に使ってください.

試すのも簡単です. 約220KBのexe 1つで動き, インストールも管理者権限も要らず, 通信もしません.

## 向いている作業, 向いていない作業

| 向いている | 向いていない |
|---|---|
| 毎週のレポートに, ダッシュボードの同じグラフを貼る | 動かしたウィンドウを追いかけて撮る(範囲は画面上の位置で覚えます) |
| 設定や修正の前後を, 同じ範囲で撮って見比べる | スクロールした先まで1枚に撮る, ウィンドウを選んで撮る |
| 手順書の画像を, 大きさをそろえて撮る | 矢印や文字を入れる, 文字を抽出する, 録画する |
| 1つの画面から, 決まった何か所かを続けて撮る | 2つのモニターにまたがる範囲を撮る |
| 会議で共有された資料を, ページごとに撮り残す(`W`で見張る) | 動画を撮る, 細かく動き続ける画面を撮る |

向いていない作業には, 標準のSnipping Toolなどを使い分けてください. ホットキーを分ければ, 一緒に使えます([違いの表](https://maonthemoon.github.io/wakudori/#compare)).

## インストール

動作環境はWindows(Windows 11とWindows 10 22H2で動作を確認)です. 必要な.NET Framework 4.8は, Windowsに標準で入っています.

1. [Releases](https://github.com/maonthemoon/wakudori/releases/latest)から`Wakudori-x.y.z.zip`をダウンロードし, 好きな場所(例: `ドキュメント\Wakudori`)に展開します.
2. 展開した中の`bin\Wakudori.exe`を起動します. 署名していないので, 「WindowsによってPCが保護されました」と出たら「詳細情報」→「実行」を押します.
3. ホットキーの登録画面が出たら, 使うキー(例: `Ctrl+Shift+S`)を押して「登録」を押します. Wakudoriはタスクトレイに常駐します.

PCの起動時に起動するかは, 初めて起動したときに聞かれます. あとからでも, トレイの「設定」で切り替えられます.

### gitを使う場合

cloneして, `bin\Wakudori.exe`を起動します(最新のリリースと同じexeです).

```sh
git clone https://github.com/maonthemoon/wakudori.git
```

新しい版にするときは, トレイのメニューで「終了」してから`git pull`し, もう一度起動します(起動している間はexeを上書きできないため).

### アンインストール

トレイの「設定」で「PC起動時に起動」をオフにしてから, トレイの「終了」を選びます. 展開した(またはcloneした)フォルダーと`%APPDATA%\Wakudori`を消します.

## 使い方

1. ホットキーを押し, 枠を合わせて`Enter`で撮ります.
2. 次からは, ホットキー → `Enter`で同じ範囲を撮れます.
3. よく撮る範囲は`Ctrl+S`で名前を付けます. 次からは, ホットキー → 数字キー → `Enter`です.

よく使う操作です. すべての操作は[マニュアル](https://maonthemoon.github.io/wakudori/manual.html#capture)にあります(トレイのメニューからも開けます).

| 操作 | 動き |
|---|---|
| `Enter`, `A` | 撮る(`A`は既定の撮影キー. 設定画面で変えられる) |
| `1`〜`9`, 名前をクリック | 保存した範囲を呼び出す(名前に乗せると下見) |
| `Ctrl+S` | 今の枠に名前を付けて保存する |
| 枠の外をドラッグ | 新しい枠を引く(離しても撮らない) |
| 辺・角をドラッグ, 内側をドラッグ | 大きさを変える, 枠全体を動かす |
| 辺・角をクリックして矢印キー | その辺を1px動かす(`Ctrl`+矢印キーは10px) |
| `E` | 撮って編集の窓で開く(クリップボードにだけ入れ, まだ保存しない) |
| `F` / `Shift+F` | カーソルのあるモニター全体を撮る / 撮って編集の窓で開く |
| `W` | 枠の範囲を見張り, 中身が変わるたびに自動で撮る(もう一度ホットキーで止める) |
| `Space` | 止めた画面と動いている画面を切り替える |
| `Esc` | 撮らずに閉じる(辺を選んでいれば選択を外す) |
| `Alt+S` / `Alt+M` | 選択画面を閉じて, 設定画面 / マニュアルを開く |

名前はダブルクリックで変え, ドラッグで並べ替え, 右端の×で削除します.

### 編集の窓(`E`)

撮ったモニターの中央に, 毎回同じ大きさで開きます. 縁をドラッグすると窓が動き, 縁のいちばん外側や角をドラッグすると大きさが変わるので, 作業の邪魔にならない所へ置いて見ながら作業できます. 右上のボタンで, よくある窓と同じく最小化と最大化もできます. 普通の窓なので, ほかの窓をクリックすると後ろに回ります.

| 操作 | 動き |
|---|---|
| ドラッグ | ペンで書く(開いたときはペンを選んでいる. カーソルはペンの絵) |
| 帯の道具を選んでドラッグ | 四角, 丸, 三角, 線, 矢印を置く(`Shift`で正方形・正円, 45度ごと) |
| 文字の道具でクリック | 文字を打つ(打っている間も確定後と同じ見た目で画像の上に出る. `Enter`で確定, `Shift+Enter`で改行. 日本語入力も使える) |
| 消しゴムの道具でこする | 書き込みを消す. ペンの線はこすった所だけ, 図形, 線, 矢印, 文字, 黒塗りは触れたら丸ごと消える(撮った画像は消えない). カーソルは届く広さの輪. 選んでいる消しゴムをもう一度押すと, 大きさ(小, 中, 大)を選べる |
| `Shift`+ドラッグ | 黒く塗った四角(隠す用)を置く |
| 部品をクリック, ドラッグ | 選ぶ, 動かす. つまみで伸ばす(`Shift`の角で縦横の比を保つ). 文字はダブルクリックで打ち直す |
| 選んでいる道具のボタンをもう一度押す | その道具の設定を出す. ペン, 線, 矢印は太さ, 四角, 丸, 三角は太さと塗り, 文字はサイズ(数字を打つか▲▼. 6〜200), 消しゴムは大きさ. 部品を選んでいるときは, その種類の道具のボタン(右下に印が付く)で, その部品の設定を変える. 太さは道具ごとに覚え, 塗りは次に置く1つだけ |
| 帯の色, `1`〜`7` | 選んだ部品の色を変える(選んでいなければ次に置く部品) |
| `Ctrl+Z` / `Ctrl+Y`, `Delete` | 元に戻す / やり直す, 選んだ部品を消す |
| ホイール, `Space`+ドラッグ | 拡大・縮小, 拡大した画像を動かす |
| `Ctrl+C` | 書き込みを含む画像全体をクリップボードに入れる |
| `Ctrl+S` | 保存フォルダーに保存する(2回目からは同じファイルに上書き) |
| `Esc` | 選択を外す. 選んでいなければ閉じる(保存かコピーの後に書き換えていれば確かめる) |
| `Alt+S` / `Alt+M` | 設定画面 / マニュアルを開く(編集の窓は開いたまま) |

### 見張って撮る

選択画面で`W`を押すと, 枠の範囲を見張ります. 枠の線と「見張り中 · 枚数 · 経過時間」の札だけが画面に残り, クリックは下のアプリに届きます. 1秒ごとに範囲を見比べ, 中身が変わって落ち着いたら(約2秒)PNGを保存します. マウスのポインタや入力のカーソルのような小さな変化では撮りません. 始めた直後の画面も1枚目として撮ります.

- 止めるときは, もう一度ホットキーを押すか, トレイのメニューの「見張りをやめる」を選びます. 右下に撮った枚数が出て, クリックすると保存先のフォルダーが開きます.
- 画像は保存先の`見張り_yyyyMMdd_HHmmss\`に`001.png`, `002.png`...の順で保存します. クリップボードには出しません.
- 2時間たつか500枚撮ると, 自動で止まります.
- 撮影や保存が許されている資料に使ってください.
- 会議アプリが保護して真っ黒に写る画面は撮りません.

### ほかのプログラムから撮る

VBAやPythonから, 保存した範囲を名前で指定して撮れます. 人が画面を操作しなくても撮れるので, 撮った画像をPowerPointなどにまとめる処理に組み込めます. 座標をプログラムに書かずに済みます.

```
Wakudori.exe --capture 測定結果 --out C:\work\result01.png
```

`--clipboard`でクリップボードにも入れられ, `--list`で範囲の名前と座標の一覧を出せます. トレイで動いているWakudoriにWindowsのメッセージで頼むと, 撮るたびに起動せずに速く撮れます(PythonとC#の例は[`tools/request`](tools/request)). 終了コードと例, 常駐しているWakudoriへの頼み方, 座標だけを受け取ってプログラムの中で撮る使い方は[マニュアル](https://maonthemoon.github.io/wakudori/manual.html#cli)にあります.

PowerPointで, パネルのボタンを押すと撮って選んだ図形の場所に貼るアドインの見本を[`tools/powerpoint`](tools/powerpoint)に置いています(ZIPにも`tools\powerpoint`として入っています). PowerPointを閉じてそのフォルダーの`build.cmd`を実行すると, アドインを作ってPowerPointに登録するまで済みます(使い方はそのフォルダーの`README.md`).

### トレイのメニューと設定

トレイアイコンを右クリックすると, 「撮影」「設定」「画像保存フォルダーを開く」「マニュアル」「終了」が並びます. 見張り中は先頭に「見張りをやめる」が出て, アイコンに赤い点が付きます.

「設定」では, ホットキー, 撮影キー, 画像の保存先, 古い画像の自動整理と日数, PC起動時の自動起動を変えられます. 変更はその場で反映されます. `settings.json`を手で編集するときは, 設定画面の下にある「設定フォルダーを開く」からファイルを探せます. ホットキーを手で編集した場合は, Wakudoriを起動し直すと反映されます.

### 保存されるもの

| 場所 | 中身 |
|---|---|
| `ピクチャ\Screenshots\` | 撮った画像. `yyyyMMdd_HHmmss_<範囲の名前>.png`(名前のない範囲は`yyyyMMdd_HHmmss.png`). 見張りで撮った画像は`見張り_yyyyMMdd_HHmmss\001.png`... |
| `%APPDATA%\Wakudori\settings.json` | ホットキー(`hotkey`), 画像の保存先(`saveDir`), 撮影キー(`captureKey`), 古い画像の自動整理(`autoDelete`), 日数(`autoDeleteDays`) |
| `%APPDATA%\Wakudori\error.log` | 想定外のエラーの記録. このPCに残すだけで, どこにも送らない(エラーが起きたときだけできる) |
| `%APPDATA%\Wakudori\regions.json` | 保存した範囲と前回の範囲. 手で編集してもよい(選択画面を開くたびに読み直す) |

「古い画像をごみ箱へ移す」(`autoDelete`)は初めはオフです. オンにすると, Wakudoriが撮って記録した画像だけを, 撮影から指定の日数(`autoDeleteDays`, 既定30日)がたったらごみ箱へ移します. 設定画面でオンにするときに対象の画像があれば, 移す枚数を表示して確認します. この版より前の画像や, 移した・名前を変えた・直した画像は消しません.

撮影の記録は, オン・オフにかかわらず, 指定の日数がたつと`captures.log`から外します. ごみ箱へ移せなかった画像の記録は次回のために残します. ネットワーク上や外付けのドライブなど, ごみ箱のない場所の画像は消しません.

見張りで撮った画像は, 1回の見張りのフォルダーごとに整理します. 中身が見張りで撮った連番のPNGだけならフォルダーごとごみ箱へ移し, ほかのファイルを入れていたら消さずに記録から外します.

## 困ったとき

[よくある質問](https://maonthemoon.github.io/wakudori/manual.html#faq)を見てください. 不具合や要望は[Issues](https://github.com/maonthemoon/wakudori/issues)で知らせてください. `error.log`を添えるときは, フォルダーの場所やユーザー名が入っていないか, 先に中身を確かめてください.

## 開発者向け

プルリクエストを送る前に, [Issues](https://github.com/maonthemoon/wakudori/issues)で相談してください.

### ビルド

SDKのインストールは不要です. Windows標準の`csc.exe`(.NET Framework 4.8)でビルドします.

1. このリポジトリをcloneするか, ZIPでダウンロードして展開します.
2. `build.cmd`をダブルクリックします.
3. `out\Wakudori.exe`ができます(`bin\Wakudori.exe`はリリースした版なので上書きしません).

C# 5の文法で書いています(`csc.exe`がC# 5までのため).

配る用のZIPは`powershell -ExecutionPolicy Bypass -File tools\package.ps1`で`dist\`に作ります. `v`で始まるタグをpushすると, [GitHub Actions](.github/workflows/build.yml)がビルドとテストを行ってReleasesに置き, `bin\Wakudori.exe`も差し替えます(手で更新しません). バージョンは[`src/AssemblyInfo.cs`](src/AssemblyInfo.cs)で決めます.

### テスト

WinFormsに依存しない部分(枠の計算, ファイル名, 出力とエラーの記録, 保存した画像の記録, ホットキーの文字列, `regions.json`の読み書き, 編集の窓の部品と見え方, 設定の更新と表示, 見張りの変化の判定)のテストです. .NET 8 SDKがあれば, Windows以外でも動きます.

```sh
dotnet run --project tests/SelectionTests
dotnet run --project tests/OutputTests
dotnet run --project tests/CaptureLogTests
dotnet run --project tests/CleanupTests
dotnet run --project tests/HotkeyTests
dotnet run --project tests/RegionTests
dotnet run --project tests/EditTests
dotnet run --project tests/SettingsTests
dotnet run --project tests/WatchTests
```

`tests/e2e.ps1`は, ビルドしたexeを実際に動かし, キーで撮れるかを確かめます. `%APPDATA%\Wakudori\settings.json`を書き換えるので, GitHub ActionsのWindows(`e2e`のjob)だけで動かします.

### 画像の作り直し

- アイコン: [`tools/make_icon.py`](tools/make_icon.py)で`app.ico`を作ります. トレイのアイコン([`src/Theme.cs`](src/Theme.cs)の`CreateAppIconHandle`)も同じ絵に直します.
- READMEの動く画像: [`tools/make-demo.py`](tools/make-demo.py)で, 紹介のページのデモを`docs/images/`に書き出します.
- `docs/`のHTMLは, 別に置いた元のファイルから[`tools/build-manual.sh`](tools/build-manual.sh)で作ります(元のファイルはこのリポジトリに入っていません).

## ライセンス

[MIT](LICENSE) © 2026 maonthemoon

マニュアルと紹介のページに埋め込んだ書体の表記は[`THIRD-PARTY-NOTICES.txt`](THIRD-PARTY-NOTICES.txt)にあります.
