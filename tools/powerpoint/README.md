# PowerPointのアドイン「Paste Region」(見本)

Wakudoriに保存した範囲を撮って, PowerPointの選んだ図形の場所に, その大きさに収まるように貼るアドインです. ホームタブの「Paste Region」でパネルを出し, 範囲ごとのボタンを押すと, 撮って貼るまで済みます.

- Wakudori v0.7.10以降が, トレイで動いている必要があります(動いていなければ, `Wakudori.exe`を起動して撮るので遅くなります).
- 64bit版のPowerPointで動かす前提で書いています.
- 範囲は, Wakudoriの選択画面で枠を合わせ, `Ctrl+S`で名前を付けて保存しておきます.

## ファイル

| ファイル | 中身 |
|---|---|
| `WakudoriMain.bas` | 本体(範囲の一覧, 撮って貼る, ボタンの一覧と前回の場所を覚える). 取り込み用(Shift_JIS) |
| `WakudoriEvents.cls` | PowerPointのイベントを受ける(プレゼンテーションを開いたらパネルを出す). 取り込み用 |
| `WakudoriButton.cls` | パネルの平らなボタン. 取り込み用 |
| `WakudoriPanel.txt` | パネル(ユーザーフォーム)のコード. メモ帳で開いて貼る |
| `WakudoriMessage.txt` | 注意書きの窓(ユーザーフォーム)のコード. メモ帳で開いて貼る |
| `customUI14.xml`, `add_ribbon.ps1` | ホームタブのボタンの定義と, それをアドインに入れるスクリプト(PowerShell) |
| `build.cmd`, `build.ps1` | 上のファイルからアドインを作り, PowerPointに登録するスクリプト |

## 入れ方

1. Wakudoriを展開したフォルダーの`tools\powerpoint`(Releasesの1.0.0以降のZIPに入っています)を使います. gitでcloneした場合は, このフォルダーのファイルをWindowsの好きな場所に置きます.
2. PowerPointを閉じ, `build.cmd`をダブルクリックします. アドインを作ってアドインのフォルダー(`%APPDATA%\Microsoft\AddIns\WakudoriMacro.ppam`)に置き, PowerPointに登録するまで済みます. このフォルダーの`out`には, コードを見たり直したりするための`WakudoriMacro.pptm`ができます. `out`とこのフォルダーは, 消してもアドインは動きます.
3. PowerPointを開きます. マクロを有効にするか聞かれたら有効にします. ホームタブの右端に「Paste Region」が出ます.

`build.cmd`は, スクリプトからVBAのコードを入れるため, 「VBA プロジェクト オブジェクト モデルへのアクセスを信頼する」を作業の間だけオンにし, 終わったら元に戻します. Microsoft Store版のOfficeではスクリプトからこの設定を変えられないので, 「VBAのプロジェクトに触れませんでした」と出たら, PowerPointの「ファイル」→「オプション」→「トラスト センター」→「トラスト センターの設定」→「マクロの設定」で, この設定にチェックを入れてから, もう一度実行します. 前に同じ名前(`WakudoriMacro`)のアドインを登録していたら, 登録から外してから新しいものを登録します. Microsoft Store版のOfficeで, 前に手で入れたアドイン(PowerPointが`%APPDATA%\Microsoft\AddIns`に保存したもの)が残っていると, そちらが先に読み込まれるので消します.

### 手で入れる

`build.cmd`が使えないときは, 次の手順で入れます.

1. PowerPointで新しいプレゼンテーションを開き, `Alt+F11`でVBAの画面を開きます.
2. 「挿入」→「ユーザーフォーム」を選びます. 左下のプロパティの「(オブジェクト名)」を`WakudoriPanel`に変えます. フォームには何も置きません.
3. できたフォームを右クリック→「コードの表示」を選び, 中身を消して, `WakudoriPanel.txt`(メモ帳で開いて`Ctrl+A`, `Ctrl+C`)を貼ります.
4. 2と3をもう一度行い, 2つ目のフォームを作ります. 名前は`WakudoriMessage`, 貼るのは`WakudoriMessage.txt`です(注意書きの窓).
5. 「ファイル」→「ファイルのインポート」で, `WakudoriMain.bas`, `WakudoriEvents.cls`, `WakudoriButton.cls`を1つずつ読み込みます.
6. 「デバッグ」→「VBAProjectのコンパイル」を選び, エラーが出ないことを確かめます.
7. PowerPointに戻り, 「名前を付けて保存」で, まず`WakudoriMacro.pptm`(PowerPoint マクロ有効プレゼンテーション)として保存します. アドインからはコードを見られないので, 直すときはこのファイルを使います.
8. 同じものを「PowerPoint アドイン(*.ppam)」の形式で`WakudoriMacro.ppam`として保存し, PowerPointを閉じます. 保存先は, 最初に出るアドインのフォルダー(`%APPDATA%\Microsoft\AddIns`)のままでかまいません.
9. ホームタブのボタンを入れます. PowerShellで次を実行します(1つ目のパスは, このフォルダーの場所に直す).
   ```powershell
   powershell -ExecutionPolicy Bypass -File "C:\どこか\add_ribbon.ps1" "$env:APPDATA\Microsoft\AddIns\WakudoriMacro.ppam"
   ```
   Microsoft Store版のOfficeは, `%APPDATA%`への保存を別の場所へ移すので, このパスにファイルが見つかりません. その場合は, 8でこのフォルダーなど`%APPDATA%`の外に保存し, そのパスを指定します.
10. PowerPointを開き, 「ファイル」→「オプション」→「アドイン」の下の「管理」で「PowerPoint アドイン」を選んで「設定」を押し, 「新規追加」で`WakudoriMacro.ppam`を選びます. マクロを有効にするか聞かれたら有効にします. ホームタブの右端に「Paste Region」が出ます.

ボタンを入れずに使うときは, 7の`.pptm`のまま, 「表示」→「マクロ」から`WakudoriPanelOpen`を実行するとパネルが出ます.

## 使い方

1. ホームタブの「Paste Region」でパネルを出します. パネルと注意書きの文字は英語です. パネルは題の帯をドラッグして動かし, 右上の×で閉じます. 注意書きはパネルと同じ見た目の小さな窓で出て, OK, ×, `Enter`, `Esc`で閉じます.
2. 「Add a region」で範囲を選び, 「Add」を押すと, 下の「Paste buttons」にその範囲のボタンが並びます. ▲▼で並べ替え, ×で外します.
3. 貼る場所の図形(四角など)を選んで, 範囲のボタンを押します. 図形が, 撮った画像に置き換わります. 画像は縦横の比を保って, 図形の枠に収まる最大の大きさで真ん中に置きます. 置き換えた図形は`Ctrl+Z`で戻せます.
4. 貼った画像を選んだまま同じボタンを押すと, 同じ枠で撮り直します.

何も選ばずに押したときは, 次の順に貼る場所を決めます.
1. 今のスライドで, その範囲を前に貼った画像の枠.
2. その範囲を前に貼った場所(スライドの大きさに対する割合で覚えている).
3. スライドの真ん中に, スライドの8割に収まる大きさ.

撮る間は, パネルと, 撮る範囲に重なるPowerPointの窓を一瞬消します(撮る範囲がPowerPointの後ろにあっても撮れるように). 重ならなければ消しません.

## 覚えておくもの

| 場所 | 中身 |
|---|---|
| `%APPDATA%\WakudoriMacro\buttons.txt` | 並べた貼るボタン(1行に1つの範囲の名前) |
| `%APPDATA%\WakudoriMacro\boxes.txt` | 範囲ごとの前回の場所 |
| レジストリ`HKCU\Software\VB and VBA Program Settings\WakudoriMacro` | `Wakudori.exe`の場所, パネルの位置, 開いたらパネルを出すか |

Microsoft Store版のOfficeでは, `%APPDATA%`とレジストリへの保存が別の場所(`%LOCALAPPDATA%\Packages\Microsoft.Office.Desktop_8wekyb3d8bbwe`の下など)に移されます. アドインからは上の場所に見えます.

`Wakudori.exe`の場所は, 動いているWakudoriから調べます. Wakudoriが動いておらず, 覚えた場所にもなければ, パネルを出したときや範囲のボタンを押したときに選ぶ画面が出ます.
