<p align="center">
  <a href="../../README.md">English</a> |
  <a href="README.de.md">Deutsch</a> |
  <a href="README.es.md">Español</a> |
  <a href="README.fr.md">Français</a> |
  <a href="README.it.md">Italiano</a> |
  <a href="README.nl.md">Nederlands</a> |
  <a href="README.pl.md">Polski</a> |
  <a href="README.pt.md">Português (Brasil)</a> |
  <a href="README.sv.md">Svenska</a> |
  <a href="README.cs.md">Čeština</a> |
  <a href="README.tr.md">Türkçe</a> |
  <a href="README.ru.md">Русский</a> |
  <a href="README.uk.md">Українська</a> |
  <a href="README.zh.md">简体中文</a> |
  <strong>日本語</strong> |
  <a href="README.ko.md">한국어</a> |
  <a href="README.vi.md">Tiếng Việt</a> |
  <a href="README.id.md">Bahasa Indonesia</a> |
  <a href="README.ms.md">Bahasa Melayu</a> |
  <a href="README.th.md">ไทย</a> |
  <a href="README.hi.md">हिन्दी</a> |
  <a href="README.bn.md">বাংলা</a> |
  <a href="README.ar.md">العربية</a> |
  <a href="README.fa.md">فارسی</a> |
  <a href="README.ur.md">اردو</a>
</p>

<p align="center"><sub>このページは<a href="../../README.md">英語版 README</a> の翻訳です。<a href="https://github.com/zitahdev/SpaceTide/issues">誤りを見つけたらお知らせください</a>。</sub></p>

<div align="center">

<img src="../../src/Spacetide/Assets/app.png" width="96" alt="" />

# SpaceTide

### ドライブがいっぱい？ 原因は数秒でわかります。

Windows PC のドライブのための、速くて美しいアプリ。何が容量を食っているのかがひと目でわかり、どんなファイルも約 1 ミリ秒で見つかります。いらないものの片付けも、ファイルのコピー、名前の変更、復元も、これひとつ。

<a href="https://www.spacetide.app/ja/get"><img src="images/ja/button-free.svg" width="250" alt="無料ダウンロード" /></a>
<a href="https://www.spacetide.app/ja/get"><img src="images/ja/button-full.svg" width="250" alt="フル版を入手、$10 の買い切り" /></a>

[ウェブサイト](https://www.spacetide.app/ja/) &nbsp;·&nbsp; [できること](#tour) &nbsp;·&nbsp; [どれだけ速いか](#speed) &nbsp;·&nbsp; [無料版とフル版](#free) &nbsp;·&nbsp; [自分でビルドする](#build) &nbsp;·&nbsp; [ユーザーガイド](../user-guide.md)

<sub>Windows 7 SP1 から 11、64 ビット &nbsp;·&nbsp; [FSL-1.1-MIT ライセンス](../../LICENSE.md) &nbsp;·&nbsp; [PayPal で寄付](https://www.paypal.com/donate/?business=support%40zitah.dev&item_name=SpaceTide&currency_code=USD)</sub>

</div>

![SpaceTide がいっぱいのドライブをマップで表示し、いちばん大きなフォルダを開いて、マップをほかのチャートに切り替える様子](../screenshots/tour.webp)

<p align="center"><strong>広告なし。アカウント不要。スキャン結果はあなたの PC に残ります。</strong></p>

<a id="speed"></a>

## 速い。しかも、計測済み

<img src="images/ja/speed-small-files.svg" alt="小さなファイル 10,000 個をコピー: SpaceTide 0.57 s、Robocopy 1.07 s、FastCopy 1.85 s、TeraCopy 2.79 s、Windows 11.17 s" width="100%" />

<img src="images/ja/speed-large-file.svg" alt="5 GB のファイル 1 個をコピー: SpaceTide 1.31 s、FastCopy 1.46 s、Robocopy 1.51 s、Windows 2.21 s、TeraCopy 3.43 s" width="100%" />

<img src="images/ja/speed-scan.svg" alt="3.3 TB のドライブをスキャン: SpaceTide 1.41 s、WizTree 6.56 s、WinDirStat 7.29 s、TreeSize Free 23.72 s" width="100%" />

**どんなファイルも約 1 ミリ秒で。** 1 文字打つたびに、SpaceTide は 300 万個のファイル名を 1.7 ms で調べ上げます。

**コピーテスト 12 項目のうち 10 項目で最速。** 相手は Windows、Robocopy、TeraCopy、FastCopy です。名前の変更も、20,000 個のファイルを 0.43 s で終わらせます。

数値は 1 台の PC で計測した中央値です。環境は Windows 11、Ryzen 9 9950X3D、SSD は Samsung 990 PRO と Crucial T705。スキャンの時間は SpaceTide Free 1.4.0 で計測しました。コピーは、すべてのファイルがドライブに書き込まれるまでの時間です。「Windows」はエクスプローラー自体のコピーをウィンドウなしで実行したもの、Robocopy は 4 つの設定のうち最も速いもので実行しています。お使いのドライブやファイルによって、時間は変わります。

[コピーの全結果、勝てなかったものも](../copy-benchmarks.md) &nbsp;·&nbsp; [スキャンの全結果](../benchmarks.md) &nbsp;·&nbsp; [ウェブサイトのチャート](https://www.spacetide.app/ja/benchmarks)

<a id="uses"></a>

## あなたなら、どう使いますか？

- **今夜の新作ゲームに 80 GB 必要。** **大きなファイル** を開けば、忘れていた録画や古いインストーラーが大きい順に並びます。**アプリとゲーム** なら、各ゲームが本当に使っている容量がわかり、遊び終えたものはその場でアンインストールできます。
- **「このドライブ、先月は半分空いていたのに。」** **変更履歴** は 2 つのスキャンを比べて、どのフォルダがどれだけ大きくなったかを見せてくれます。
- **400 GB を新しい SSD に移したい。** エクスプローラーで貼り付ければ、あとは SpaceTide が引き継ぎます。フルスピードで、一時停止も再開も自由。元のファイルを消す前に、すべてのファイルを読み戻して確かめます。
- **200 万個の中から、1 つのファイルを探したい。** `*.mp4 size:>1gb` と入力すれば、打ち終わる前にもう出ています。
- **IMG_0001 のような名前の旅行写真が 4,000 枚。** **名前の変更** で、日付、場所、番号を付けられます。新しい名前は先に全部確認でき、あとからまとめて元に戻せます。
- **同じ写真のバックアップが 3 つ。** **重複ファイル** は名前だけでなくファイルの中身を比べて、どれだけ空きを取り戻せるかを教えてくれます。
- **間違ったフォルダを削除してしまった。** **復元** がそのフォルダを探し、どのファイルがまだ無事かを教えてくれます。
- **この SSD、そろそろ寿命？** **ドライブの状態** がわかりやすい言葉で答え、30 秒足らずで速度もテストします。

<a id="tour"></a>

## 機能ツアー

### ドライブの見方は 15 通り

ブロックが大きいほど、容量を使っています。カーソルを合わせて、スクロールで近づいて、クリックで開く。チャートは 1 つだけでも、4 つ同時でも。どれも、いま見ているフォルダに合わせて動きます。

![同じドライブを、ツリーマップ、サンバースト、バブル、フロー、3D 円グラフ、アイシクルで順に表示した様子](../screenshots/charts.webp)

### どんなファイルも約 1 ミリ秒で見つかる

スキャン済みのドライブなら、名前を数文字打つだけ。指がキーを離れる前に、もう一覧が出ています。サイズ、日付、種類も加えて絞り込んだら、見つけたファイルをそのまま「名前の変更」「コピー / 移動」「削除」へ。

![1 文字打つごとに検索結果が絞られ、マップ上でその場所が光る様子](../screenshots/search-typing.webp)

### いらないものを片付けて、空きが戻るのを眺めよう

**クリーンアップ** は、キャッシュ、古い更新ファイル、不要な残りファイルを見つけて、それぞれが何なのかを説明します。削除するのは、あなたが選んだものだけです。

![クリーンアップがキャッシュを 1 つずつ削除し、ドライブの空き領域が増えていく様子](../screenshots/cleaning.webp)

### 数千のファイル名を一度に変更

日付、番号、写真の情報、曲のタグのルールを重ねて使えます。新しい名前は実行前にすべて画面で確認でき、あとから全部元に戻すこともできます。

![ルールを入力するそばから、カメラが付けた名前が日付と番号入りの名前に変わる様子](../screenshots/renaming.webp)

### コピーや移動をフルスピードで

アプリの中でも、エクスプローラーの Ctrl+V でも。好きなだけキューに入れて、どれでも一時停止でき、すべてのコピーを検証できます。

![「コピー / 移動」ページ: 何を送るか、どれだけ容量を使うか、もう一方のドライブにどれだけ残るか](../screenshots/copying.webp)

### そのほかのことにも、ちゃんとツールがあります

<table>
<tr>
  <td width="50%" valign="top">
    <img src="../screenshots/largest-files.png" alt="ドライブ上の大きなファイルを古い動画だけに絞り込んだ一覧と、その場所" width="100%"><br>
    <strong>大きなファイル。</strong>ドライブの中でも特に大きなファイルを、種類、古さ、名前で。ひと目見れば、消してよいものがわかります。
  </td>
  <td width="50%" valign="top">
    <img src="../screenshots/changes.png" alt="8 週間分の使用量と、大きくなったフォルダ" width="100%"><br>
    <strong>変更履歴。</strong>どのフォルダが、いつ大きくなったかがわかります。スケジュールスキャンを使えば、ドライブがいっぱいになる前に警告が届きます。
  </td>
</tr>
<tr>
  <td width="50%" valign="top">
    <img src="../screenshots/duplicates.png" alt="2 台のドライブにコピーがあるファイルと、そのコピーの場所" width="100%"><br>
    <strong>重複ファイル。</strong>2 つ持っているファイルや、中身がよく似たフォルダも丸ごと見つけます。どれも必ず 1 つは残ります。
  </td>
  <td width="50%" valign="top">
    <img src="../screenshots/apps-and-games.png" alt="使っている容量順に並んだアプリとゲーム。それぞれにアンインストールボタン付き" width="100%"><br>
    <strong>アプリとゲーム。</strong>Steam、Epic、Battle.net のゲームとすべてのアプリの本当のサイズがわかり、アンインストールするボタンも付いています。
  </td>
</tr>
<tr>
  <td width="50%" valign="top">
    <img src="../screenshots/recover.png" alt="ドライブで見つかった削除済みファイルと、それぞれの状態" width="100%"><br>
    <strong>復元。</strong>ごみ箱、ドライブそのもの、Windows の復元ポイントから、削除したファイルを探します。どのファイルも、先に状態を検査します。
  </td>
  <td width="50%" valign="top">
    <img src="../screenshots/drive-health.png" alt="3 台のドライブの温度、消耗度、速度と、それぞれの診断結果" width="100%"><br>
    <strong>ドライブの状態。</strong>温度、消耗度、速度。それが何を意味し、どうすればよいかまで。
  </td>
</tr>
</table>

### 28 のテーマ。自作もできます

ダークもライトも、派手なのも落ち着いたのも。チャートの色、フォント、アイコン、進捗バーを選び、ページを好きに並べて、25 の言語で使えます。

![同じウィンドウを 11 のテーマで順に表示した様子](../screenshots/themes.webp)

<details>
<summary><strong>アプリのその他の機能</strong></summary>

- **削除**: ごみ箱への移動、完全な削除、上書きしてからの削除ができます。Windows 本体には手を付けません。
- **ピン留めしたフォルダ**: クリックひとつ、または Ctrl+1 から Ctrl+9 で開けます。
- **タスク**: 実行中と待機中のものをすべて表示。一時停止も停止も、順番の入れ替えもできます。
- **操作ログ**: コピー、移動、名前の変更、削除をすべて記録し、元に戻せる操作は元に戻せます。**スキャン履歴**: これまでのスキャンを保存します。
- **圧縮**: ゲームやフォルダを圧縮して、何も消さずに空きを取り戻せます。
- **権限**: ファイル 1 つでもフォルダ全体でも確認でき、CSV、Excel、HTML、テキストに書き出せます。
- **すべてキーボードで**: ファンクションキー、チャートの中を動ける矢印キー、3 種類のショートカットセット。F1 で全部見られます。
- **Linux (WSL)**、**exFAT**、**FAT** のドライブと、ネットワークフォルダ。
- **エクスポート**: スキャン、検索結果、チャートを CSV と PNG に書き出せます。
- **色覚に配慮した配色**、ハイコントラストのテーマ、大きめの文字。アラビア語、ペルシア語、ウルドゥー語は右から左に表示します。
- **コマンドライン**: スクリプト用です。

```powershell
SpaceTide.exe --find "*.mp4 size:>1gb" D:\ --top 20 --csv videos.csv
SpaceTide.exe --largest C:\Users --top 20
SpaceTide.exe --drives
```

[ユーザーガイド](../user-guide.md)では、すべてのページを例とともに紹介しています。おかしな訳を見つけましたか？ [お知らせください](https://github.com/zitahdev/SpaceTide/issues)。

</details>

<a id="suite"></a>

## ドライブに必要なアプリは、これひとつ

| やりたいこと | 多くの人が入れるもの | SpaceTide なら |
| --- | --- | --- |
| ドライブを何が埋めているかを見る | WinDirStat、WizTree または TreeSize | **探索**、1 回のスキャンから 15 種類のチャート |
| コピーや移動をフルスピードで | TeraCopy または FastCopy | **コピー / 移動**、エクスプローラーの Ctrl+V でも |
| 入力するそばからファイルを見つける | Everything | **探索** の検索ボックス |
| 数千のファイルの名前を変更する | Bulk Rename Utility | **名前の変更**、プレビューと元に戻す機能付き |
| 削除したファイルを取り戻す | Recuva | **復元** |
| ドライブの健康状態を確認する | CrystalDiskInfo | **ドライブの状態** |

これ全部が、6.4 MB のダウンロードひとつに入っています。

<a id="free"></a>

## まずは無料で。全部使うなら買い切りで。

| | SpaceTide Free | SpaceTide |
| --- | :---: | :---: |
| すべてのドライブのスキャン、全 15 種類のチャート、全 28 のテーマ | ✅ | ✅ |
| 検索、大きなファイル、重複ファイル、変更履歴、ドライブの状態 | ✅ | ✅ |
| 名前の変更と復元 | 1 回に 100 ファイルまで | ✅ 制限なし |
| コピーと移動 | 1 回に 100 ファイル、10 GB まで | ✅ 制限なし |
| クリーンアップ、圧縮、重複ファイルの削除 | 1 回に 10 GB まで | ✅ 制限なし |
| 削除、アンインストール、元に戻す | ✅ | ✅ |
| エクスプローラーでのコピー、移動、貼り付け | | ✅ |
| スケジュールスキャン、エクスポート、コマンドライン | | ✅ |
| 価格 | $0 | $10 の買い切り、アップデート無料 |

<div align="center">

<a href="https://www.spacetide.app/ja/get"><img src="images/ja/button-free.svg" width="250" alt="無料ダウンロード" /></a>
<a href="https://www.spacetide.app/ja/get"><img src="images/ja/button-full.svg" width="250" alt="フル版を入手、$10 の買い切り" /></a>

</div>

自分の PC なら、何台でも使えます。合わなければ、30 日以内に返金を受けられます。ソースは公開されているので、無料で[フル版を自分でビルド](#build)することもできます。

## ファイルは、ていねいに扱います

- **スキャン結果はあなたの PC に残ります。** アカウントも広告もありません。新しいバージョンが出ていないか、アプリが spacetide.app に問い合わせますが、これはオフにできます。[問い合わせのときに送る内容](https://www.spacetide.app/ja/privacy)
- **実行する前に、目で確かめられます。** 削除、名前の変更、クリーンアップでは、何が対象になるかを必ず表示します。削除したファイルは、別の方法を選ばない限り、ごみ箱に入ります。「クリーンアップ」は、承認した項目を完全に削除します。
- **元のファイルを消すのは、いちばん最後。** 別のドライブへの移動では、新しいファイルを 1 つずつ読み戻してから、元のファイルを消します。
- **気が変わりましたか？** 名前の変更と移動は、操作ログから元に戻せます。
- **署名付きのダウンロード。** Zitah LLC がすべてのリリースに署名し、各ダウンロードには SHA-256 を表示しています。

## ほかのツールからの乗り換えですか？

<details>
<summary>WizTree、WinDirStat、TreeSize、Everything などに SpaceTide が加えるもの</summary>

| お使いのツール | SpaceTide で加わるもの |
| --- | --- |
| [WizTree](https://www.spacetide.app/ja/wiztree-alternative) | 2 つのスキャンを比べ、重複ファイルを中身で見つけ、ドライブを 15 種類のチャートで見られます。 |
| [WinDirStat](https://www.spacetide.app/ja/windirstat-alternative) | 2 つのスキャンの間に大きくなったフォルダがわかり、見つけたものはまとめて移動や名前の変更ができます。 |
| [TreeSize](https://www.spacetide.app/ja/treesize-alternative) | スキャン履歴、重複ファイル、権限、スケジュールスキャン、コマンドラインを $10 のアプリひとつで。自宅でも職場でも使えます。 |
| [SpaceSniffer](https://www.spacetide.app/ja/spacesniffer-alternative) | ツリーマップのほかに 14 種類のチャート。その隣には並べ替え済みのリスト。スキャンはあとから比べられます。 |
| [Everything](https://www.spacetide.app/ja/everything-search-alternative) | どの結果にも、サイズとドライブ上の場所を表示。すべての結果をまとめて名前変更や移動ができ、元に戻すこともできます。 |
| [Bulk Rename Utility](https://www.spacetide.app/ja/bulk-rename-utility-alternative) | 好きな順に並べられるルールと、ステップごとのプレビュー。ドライブ全体の検索結果をそのまま名前変更でき、あとから元に戻せます。 |
| [Recuva](https://www.spacetide.app/ja/recuva-alternative) | どのファイルも、検査してから完全と判定。Windows の復元ポイントの中も探せます。 |
| [CrystalDiskInfo](https://www.spacetide.app/ja/crystaldiskinfo-alternative) | 理由付きの診断結果、どうすればよいかのアドバイス、速度テスト。管理者権限は不要です。 |
| [CCleaner](https://www.spacetide.app/ja/ccleaner-alternative) | どの項目も、消す前に説明します。レジストリクリーナーなし、バックグラウンドサービスなし、サブスクリプションなし。 |

ほかのツールについての記述は、それぞれの公式サイトに基づいています。[比較ページ](https://www.spacetide.app/ja/compare)には出典と、各ツールのほうが向いている場面を載せています。間違いを見つけましたか？ [お知らせください](https://github.com/zitahdev/SpaceTide/issues)。

</details>

## 動作環境

Windows 7 SP1 から Windows 11 まで、x64。[.NET Framework 4.8](https://learn.microsoft.com/en-us/dotnet/framework/get-started/system-requirements) が必要です。エクスプローラーで SpaceTide を使ってコピーするには、Windows 10 (ビルド 19041 以降) または Windows 11 が必要です。SpaceTide は管理者権限なしで起動し、ドライブ全体を最速でスキャンできるように、管理者として再起動するかどうかを尋ねます。

<a id="build"></a>

## 自分でビルドする

**この手順で、フル版を無料でビルドできます。** 必要なのは Windows と Microsoft のビルドツールだけです。

1. [Visual Studio Community](https://visualstudio.microsoft.com/vs/community/) をインストールします。その際に **.NET desktop development** を選択します。
2. このページの上部で **Code → Download ZIP** を選びます。展開して **Spacetide.sln** を開きます。
3. ツールバーで **Release** を選択します。続いて **Build → Build Solution** (Ctrl+Shift+B) を選びます。
4. 展開したフォルダにある `src\Spacetide\bin\Release\SpaceTide.exe` を開きます。

そのほかのビルド方法、プロジェクトの構成、パッケージ化については、[英語版 README](../../README.md#build) に記載しています。

## さらに詳しく

- [ユーザーガイド](../user-guide.md): アプリのすべてのページを例とともに解説
- [SpaceTide の仕組み](../how-it-works.md): ファストスキャン、変更ジャーナル、コピーの検証、復元、ドライブの状態
- [ベンチマーク](../benchmarks.md)と[コピーのベンチマーク](../copy-benchmarks.md): 結果と使用した環境
- [更新履歴](../../CHANGELOG.md): 各リリースでの変更点
- [コントリビューション](../../CONTRIBUTING.md): ソースの構成、ビルド、テスト、スクリーンショット
- [セキュリティとプライバシーの報告](../../SECURITY.md): 問題を非公開で報告する方法

## SpaceTide を支援する

SpaceTide で時間を節約できたなら、[その価値に見合うと思う金額を PayPal で寄付](https://www.paypal.com/donate/?business=support%40zitah.dev&item_name=SpaceTide&currency_code=USD)してください。金額はあなたが決められます。[フィードバックやバグ報告](https://github.com/zitahdev/SpaceTide/issues)も助けになります。

## コード署名ポリシー

Zitah LLC は、SpaceTide Free を含む SpaceTide の Windows 向けダウンロードに署名しています。[リリースポリシー](../RELEASING.md)では、誰がソースをレビューするのか、ダウンロードがどのようにビルドされるのか、署名をどう確認するのかを説明しています。

## ライセンス

SpaceTide のソースコードは [Functional Source License (FSL-1.1-MIT)](../../LICENSE.md) のもとで公開されています。自宅でも職場でも、読む、ビルドする、変更する、使うことができますが、販売したり、競合する商用製品の中で提供したりすることはできません。また、各リリースは公開から 2 年後に MIT ライセンスになります。アイコン、xxHash、ChainHash のライセンスは[サードパーティに関する通知](../../THIRD-PARTY-NOTICES.txt)に記載しています。
