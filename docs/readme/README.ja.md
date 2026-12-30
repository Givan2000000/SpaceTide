<p align="center">
  <a href="../../README.md">English</a> |
  <a href="README.de.md">Deutsch</a> |
  <a href="README.es.md">Español</a> |
  <a href="README.fr.md">Français</a> |
  <a href="README.it.md">Italiano</a> |
  <a href="README.nl.md">Nederlands</a> |
  <a href="README.pl.md">Polski</a> |
  <a href="README.pt.md">Português (Brasil)</a> |
  <a href="README.ro.md">Română</a> |
  <a href="README.sv.md">Svenska</a> |
  <a href="README.da.md">Dansk</a> |
  <a href="README.nb.md">Norsk bokmål</a> |
  <a href="README.fi.md">Suomi</a> |
  <a href="README.cs.md">Čeština</a> |
  <a href="README.sk.md">Slovenčina</a> |
  <a href="README.hu.md">Magyar</a> |
  <a href="README.hr.md">Hrvatski</a> |
  <a href="README.sr.md">Srpski</a> |
  <a href="README.bg.md">Български</a> |
  <a href="README.el.md">Ελληνικά</a> |
  <a href="README.tr.md">Türkçe</a> |
  <a href="README.ru.md">Русский</a> |
  <a href="README.uk.md">Українська</a> |
  <a href="README.zh.md">简体中文</a> |
  <a href="README.zh-Hant.md">繁體中文</a> |
  <strong>日本語</strong> |
  <a href="README.ko.md">한국어</a> |
  <a href="README.vi.md">Tiếng Việt</a> |
  <a href="README.id.md">Bahasa Indonesia</a> |
  <a href="README.ms.md">Bahasa Melayu</a> |
  <a href="README.th.md">ไทย</a> |
  <a href="README.hi.md">हिन्दी</a> |
  <a href="README.bn.md">বাংলা</a> |
  <a href="README.ar.md">العربية</a> |
  <a href="README.he.md">עברית</a> |
  <a href="README.fa.md">فارسی</a> |
  <a href="README.ur.md">اردو</a>
</p>

<p align="center"><sub>このページは<a href="../../README.md">英語版 README</a> の翻訳です。<a href="https://github.com/zitahdev/SpaceTide/issues">誤りを見つけたらお知らせください</a>。</sub></p>

<div align="center">

<img src="../../src/Spacetide/Assets/app.png" width="96" alt="" />

# SpaceTide

### ドライブがいっぱい？ 原因は数秒でわかります。

Windows PC のための、速くて美しいアプリ。何がドライブの容量を食っているのかがひと目でわかり、フォルダーをいくつも並べて開け、どんなファイルも約 1 ミリ秒で見つかります。いらないものの片付けも、ファイルのコピー、名前の変更、復元も、これひとつ。

<a href="https://github.com/zitahdev/SpaceTide/releases/latest"><img src="https://img.shields.io/github/v/release/zitahdev/SpaceTide?style=flat&amp;label=latest%20release&amp;color=2468a6" alt="Latest release" /></a>
<a href="https://github.com/zitahdev/SpaceTide/stargazers"><img src="https://img.shields.io/github/stars/zitahdev/SpaceTide?style=flat&amp;label=stars&amp;color=2468a6" alt="Stars on GitHub" /></a>
<img src="https://img.shields.io/badge/Windows-7%20SP1%20to%2011-2468a6" alt="Windows 7 SP1 to 11, 64-bit" />
<a href="../RELEASING.md#verify-a-download"><img src="https://img.shields.io/badge/signed%20by-Zitah%20LLC-2468a6" alt="Signed by Zitah LLC" /></a>
<a href="../../LICENSE.md"><img src="https://img.shields.io/badge/open%20source-GPL--3.0-2468a6" alt="Open source, GPL-3.0" /></a>

[![Listed on Are We Clean Yet?](https://arewecleanyet.org/badges/listed.svg)](https://arewecleanyet.org/apps/spacetide/)

<a href="https://www.spacetide.app/ja/get"><img src="images/ja/button-free.svg" width="250" alt="無料ダウンロード" /></a>
<a href="https://www.spacetide.app/ja/get"><img src="images/ja/button-full.svg" width="250" alt="SpaceTide を購入、$10 の買い切り" /></a><br>
<a href="https://www.spacetide.app/ja/support"><img src="images/ja/button-tip.svg" alt="SpaceTide を支援する" /></a>

[ダウンロードを検証する](../RELEASING.md#verify-a-download) &nbsp;·&nbsp; [リリースの検査とチェックサム](https://github.com/zitahdev/SpaceTide/releases/latest) &nbsp;·&nbsp; [セキュリティの問題を非公開で報告する](../../SECURITY.md)

[ウェブサイト](https://www.spacetide.app/ja/) &nbsp;·&nbsp; [できること](#tour) &nbsp;·&nbsp; [どれだけ速いか](#speed) &nbsp;·&nbsp; [有料版と無料版の比較](#free) &nbsp;·&nbsp; [自分でビルドする](#build) &nbsp;·&nbsp; [ユーザーガイド](https://www.spacetide.app/ja/guide)

</div>

![SpaceTide がいっぱいのドライブをマップで表示し、いちばん大きなフォルダを開いて、マップをほかのチャートに切り替える様子](images/ja/tour.webp)

<p align="center"><strong>オープンソース。広告なし。アカウント不要。スキャン結果はあなたの PC に残ります。</strong></p>

## ファイルは、ていねいに扱います

- **発行元を確認する。** SpaceTide は [spacetide.app](https://www.spacetide.app/ja/get) または [SourceForge](https://sourceforge.net/projects/spacetide/) からのみダウンロードしてください。インストーラーを右クリックして **プロパティ → デジタル署名** を開き、**Zitah LLC** を選んで **詳細** を確認します。[212 KB のダウンローダー](../RELEASING.md#verify-a-download)は、どのリリースでも同じものです。最新のインストーラーを開く前に、その SHA-256、署名、発行元、エディションを確認します。
- **管理者権限なしで始める。** 標準スキャンは、お使いの Windows アカウントでアクセスできるものを読み取ります。[ファストスキャン](../how-it-works.md#two-scanners)は、ドライブのファイルシステムの記録を読み取る許可を求めます。
- **PC から何が送られるかを知る。** 更新の自動確認はオフにできます。[更新と有料版のインストールのためにアプリが送る情報](../how-it-works.md#checking-for-a-newer-version) · [プライバシーポリシー](https://www.spacetide.app/ja/privacy)
- **変更を先に確認する。** 「削除」「名前の変更」「クリーンアップ」は、何が変わるのかを先に見せます。「削除」は標準で[ごみ箱](../how-it-works.md#moving-items-to-the-recycle-bin)を使います。「クリーンアップ」は、承認した項目を完全に削除します。対応する NTFS ドライブでは、[ごみ箱を空にする](../how-it-works.md#emptying-the-recycle-bin)ときに進み具合がリアルタイムで表示され、一時停止も停止もできます。
- **コピーに失敗しても、元のファイルは残る。** 別のドライブへ移動するときは、標準で[コピーを読み直して確かめて](../how-it-works.md#move-checks-before-removing-originals)から元のファイルを削除します。移動と名前の変更は、操作ログから元に戻せます。

[ファイルの安全性テストを読む](../../src/Spacetide/Cli/Tests/DataSafetyFixtures.cs) · [テストを自分で実行する](../../CONTRIBUTING.md#testing-a-change)

<a id="speed"></a>

## 速い。しかも、計測済み

<img src="images/ja/speed-small-files.svg" alt="小さなファイル 10,000 個をコピー: SpaceTide 0.94 s、Robocopy 1.56 s、FastCopy 1.65 s、TeraCopy 2.69 s、Windows 12.36 s" width="100%" />

<img src="images/ja/speed-large-file.svg" alt="5 GB のファイル 1 個をコピー: SpaceTide 1.30 s、FastCopy 1.48 s、Robocopy 1.52 s、Windows 2.22 s、TeraCopy 3.57 s" width="100%" />

<img src="images/ja/speed-scan.svg" alt="3.3 TB のドライブをスキャン: SpaceTide 1.41 s、WizTree 6.56 s、WinDirStat 7.29 s、TreeSize Free 23.72 s" width="100%" />

**どんなファイルも約 1 ミリ秒で。** 1 文字打つたびに、SpaceTide は 300 万個のファイル名を 1.7 ms で調べ上げます。

**コピーテスト 12 項目のうち 10 項目で最速。** 相手は Windows、Robocopy、TeraCopy、FastCopy です。名前の変更も、20,000 個のファイルを 0.43 s で終わらせます。小さなファイル 10,000 個が入ったごみ箱を、SpaceTide は 0.14 s で空にします。Windows では 1.30 s かかります。

数値は 1 台の PC で計測した中央値です。環境は Windows 11、Ryzen 9 9950X3D、SSD は Samsung 990 PRO と Crucial T705。スキャンの時間は SpaceTide Free 1.4.0 で計測しました。コピーは、すべてのファイルがドライブに書き込まれるまでの時間です。「Windows」はエクスプローラー自体のコピーをウィンドウなしで実行したもの、Robocopy は 4 つの設定のうち最も速いもので実行しています。お使いのドライブやファイルによって、時間は変わります。

[コピーの全結果、勝てなかったものも](../copy-benchmarks.md) &nbsp;·&nbsp; [スキャンの全結果](../benchmarks.md) &nbsp;·&nbsp; [ウェブサイトのチャート](https://www.spacetide.app/ja/benchmarks)

<a id="uses"></a>

## あなたなら、どう使いますか？

- **今夜の新作ゲームに 80 GB 必要。** **大きなファイル** を開けば、忘れていた録画や古いインストーラーが大きい順に並びます。**アプリとゲーム** なら、各ゲームが本当に使っている容量がわかり、遊び終えたものはその場でアンインストールできます。
- **「このドライブ、先月は半分空いていたのに。」** **ディスクの変化** は 2 つのスキャンを比べて、大きくなったファイルとフォルダを、増えた量と一緒にひとつ残らず教えてくれます。
- **写真がカードにも、PC にも、バックアップ用ドライブにもある。** **ファイルマネージャー** なら 3 つを並べて開けます。写真の壁のように一覧で眺め、バックアップに足りないものを見つけて、そのままコピーできます。
- **400 GB を新しい SSD に移したい。** エクスプローラーで貼り付ければ、あとは SpaceTide が引き継ぎます。フルスピードで、一時停止も再開も自由。元のファイルを消す前に、すべてのファイルを読み戻して確かめます。
- **200 万個の中から、1 つのファイルを探したい。** `*.mp4 size:>1gb` と入力すれば、打ち終わる前にもう出ています。
- **IMG_0001 のような名前の旅行写真が 4,000 枚。** **名前の変更** で、日付、場所、番号を付けられます。新しい名前は先に全部確認でき、あとからまとめて元に戻せます。
- **同じ写真のバックアップが 3 つ。** **重複ファイル** は名前だけでなくファイルの中身を比べて、どれだけ空きを取り戻せるかを教えてくれます。Google Drive では、何もダウンロードせずに比べます。
- **間違ったフォルダを削除してしまった。** **復元** がそのフォルダを探し、どのファイルがまだ無事かを教えてくれます。
- **この SSD、そろそろ寿命？** **ドライブの状態** がわかりやすい言葉で答え、30 秒足らずで速度もテストします。

<a id="tour"></a>

## 機能ツアー

### ドライブの見方は 15 通り

ブロックが大きいほど、容量を使っています。1 つのチャートでも、4 つ同時でも、気になるフォルダに近づいていけます。フォルダは一覧の中で開き、上に表示されるパスは変わりません。右クリックして **このフォルダだけを表示** を選ぶと、「ディスク使用量」「大きなファイル」「ファイルの種類」「ディスクの変化」の対象の場所が切り替わります。

![同じドライブを、ツリーマップ、サンバースト、バブル、フロー、3D 円グラフ、アイシクルで順に表示した様子](images/ja/charts.webp)

### どんなファイルも約 1 ミリ秒で見つかる

スキャン済みのドライブなら、名前を数文字打つだけ。指がキーを離れる前に、もう一覧が出ています。サイズ、日付、種類も加えて絞り込んだら、見つけたファイルをそのまま「名前の変更」「コピー / 移動」「削除」へ。

![1 文字打つごとに検索結果が絞られ、マップ上でその場所が光る様子](images/ja/search-typing.webp)

### いらないものを片付けて、空きが戻るのを眺めよう

**クリーンアップ** は、キャッシュ、古い更新ファイル、不要な残りファイルを見つけて、それぞれが何なのかを説明します。削除するのは、あなたが選んだものだけです。[winapp2.ini](https://github.com/MoscaDotTo/Winapp2) をオンにすると、ほかの 2,000 を超えるプログラムの残りファイルも探します。

![クリーンアップがキャッシュを 1 つずつ削除し、ドライブの空き領域が増えていく様子](images/ja/cleaning.webp)

### 数千のファイル名を一度に変更

ファイルやフォルダ、ドライブ丸ごとを追加して、日付、番号、写真の情報、曲のタグのルールを重ねて使えます。新しい名前は実行前にすべて画面で確認でき、あとから全部元に戻すこともできます。

![ルールを入力するそばから、カメラが付けた名前が日付と番号入りの名前に変わる様子](images/ja/renaming.webp)

### コピーや移動をフルスピードで

アプリの中でも、エクスプローラーの Ctrl+V でも。エクスプローラーで使うかどうかは有料版のインストール時に選べ、「設定」でいつでも変更できます。好きなだけキューに入れて、どれでも一時停止でき、すべてのコピーを検証できます。

![「コピー / 移動」ページ: 何を送るか、どれだけ容量を使うか、もう一方のドライブにどれだけ残るか](images/ja/copying.webp)

### すべてのフォルダを並べて開く

**ファイルマネージャー** ページは、必要なだけのフォルダをどのドライブからでも同時に開き、それぞれにタブを持たせられます。ファイルをドラッグするかキーを押すだけで、同じフルスピードで転送されます。フォルダもドライブも PC 全体もパネルの中でそのまま検索でき、パネルは使いやすいように自由に並べられます。2画面ファイラーでありながら、2画面にとどまりません。

コピー、移動、貼り付けは SpaceTide 独自のエンジンで行います。12 回のコピーテストすべてでエクスプローラーより速く、10 回で Robocopy より高速でした。右クリックでファイルを「**名前の変更**」「**重複ファイル**」などのツールに送ったり、その場で削除したりできます。

写真はサムネイルで見られ、動画はプレビューで再生でき、どの表示でも右クリックで名前、サイズ、日付、種類で並べ替えられます。ファイルに色やメモを付けたり、ZIP、7z、RAR のファイルをフォルダのように開いたり、SFTP サーバーや FTP サーバーに接続したり、2 つのフォルダを比べて足りないものだけをコピーしたりもできます。スペースキーで大きなプレビューが開き、配置はフォルダごと名前を付けて保存できます。

![ファイルマネージャーで、選択した4枚の写真をフォルダ間でコピーします。プレビューには、それぞれの写真の相対的なサイズが表示されます。](images/ja/files-side-by-side.webp)

### そのほかのことにも、ちゃんとツールがあります

<table>
<tr>
  <td width="50%" valign="top">
    <img src="../screenshots/largest-files.png" alt="ドライブ上の大きなファイルを古い動画だけに絞り込んだ一覧と、その場所" width="100%"><br>
    <strong>大きなファイル。</strong>ドライブの中でも特に大きなファイルを、種類、古さ、名前で。ひと目見れば、消してよいものがわかります。
  </td>
  <td width="50%" valign="top">
<img src="../screenshots/changes.png" alt="8 週間分の使用量と、変化のあったファイルとフォルダ" width="100%"><br>
<strong>ディスクの変化。</strong>容量の移り変わりが見えます。1時間、1日、1週間ごとに何が増えて何が空いたかを、フォルダの色で表示。新しいファイル、大きくなったファイル、なくなったファイルもすべてわかります。スキャンは1時間ごとでも自動で行われ、記録が残ります。ドライブがいつ頃いっぱいになるかもわかります。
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
<strong>ドライブの状態。</strong>温度、消耗度、速度。それが何を意味し、どうすればよいかまで。速度テストの結果はすべて残るので、ドライブが遅くなったかどうかがわかります。
  </td>
</tr>
</table>

### 28 のテーマ。自作もできます

ダークもライトも、派手なのも落ち着いたのも。チャートの色、フォント、アイコン、進捗バーを選び、ページを好きに並べて、37 の言語で使えます。

![同じウィンドウを 11 のテーマで順に表示した様子](images/ja/themes.webp)

<details>
<summary><strong>アプリのその他の機能</strong></summary>

- **削除**: ごみ箱への移動、完全な削除、上書きしてからの削除ができます。Windows 本体には手を付けません。
- ファイル、フォルダ、コピーしたパスは、どのページにも**ドロップまたは貼り付け**でき、ページに合った動作をします。
- **ピン留めしたフォルダ** とドライブ: クリックひとつ、または Ctrl+1 から Ctrl+9 で開けます。「ディスク使用量」でも「ファイルマネージャー」でも使えます。
- **タスク**: 実行中と待機中のものをすべて表示。一時停止も停止も、順番の入れ替えもできます。
- **操作ログ**: コピー、移動、名前の変更、削除をすべて記録し、元に戻せる操作は元に戻せます。そのあとで同じファイルの名前をまた変えたり、移動したりしていても大丈夫です。**エラーログ**: うまくいかなかったことと、その理由がわかります。**スキャン履歴**: これまでのスキャンを保存します。
- **ディスク容量の警告**: ドライブがいっぱいになる前に、時計の横に表示されます。クリックひとつで、何が容量を使っているのかがわかります。
- **圧縮**: ゲームやフォルダを圧縮して、何も消さずに空きを取り戻せます。
- **権限**: ファイル 1 つでもフォルダ全体でも確認でき、CSV、Excel、HTML、テキストに書き出せます。
- **すべてキーボードで**: ファンクションキー、チャートの中を動ける矢印キー、3 種類のショートカットセット。F1 で全部見られます。
- **Linux (WSL)** には読み取り専用でアクセスできます。スキャン、別の場所へのファイルのコピー、重複ファイルの検索ができます。
- **exFAT**、**FAT** のドライブと、ネットワークフォルダ。
- **エクスポート**: スキャン、検索結果、チャートを CSV と PNG に書き出せます。
- **色覚に配慮した配色**、ハイコントラストのテーマ、大きめの文字。アラビア語、ヘブライ語、ペルシア語、ウルドゥー語は右から左に表示します。
- **コマンドライン**: スクリプト用です。

```powershell
SpaceTide.exe --find "*.mp4 size:>1gb" D:\ --top 20 --csv videos.csv
SpaceTide.exe --largest C:\Users --top 20
SpaceTide.exe --drives
```

[ユーザーガイド](https://www.spacetide.app/ja/guide)では、すべてのページを例とともに紹介しています。おかしな訳を見つけましたか？ [お知らせください](https://github.com/zitahdev/SpaceTide/issues)。

</details>

<a id="suite"></a>

## ドライブに必要なアプリは、これひとつ

| やりたいこと | 多くの人が入れるもの | SpaceTide なら |
| --- | --- | --- |
| ドライブを何が埋めているかを見る | WinDirStat、WizTree または TreeSize | **ディスク使用量**、1 回のスキャンから 15 種類のチャート |
| コピーや移動をフルスピードで | TeraCopy または FastCopy | **コピー / 移動**、エクスプローラーの Ctrl+V でも |
| たくさんのフォルダを並べて作業 | OneCommander または Total Commander | **ファイルマネージャー** |
| 入力するそばからファイルを見つける | Everything | **ディスク使用量** と **ファイルマネージャー** の検索ボックス |
| 数千のファイルの名前を変更する | Bulk Rename Utility | **名前の変更**、プレビューと元に戻す機能付き |
| 削除したファイルを取り戻す | Recuva | **復元** |
| ドライブの健康状態を確認する | CrystalDiskInfo | **ドライブの状態** |

これ全部が、7.3 MB のダウンロードひとつに入っています。

<a id="free"></a>

## 有料版と無料版の比較

SpaceTide Free には、使える期間の制限も、ファイル数や GB 数の制限もありません。スキャンも検索も、コピーも移動も片付けも、好きなだけどうぞ。

| | 有料版 | 無料版 |
| --- | :---: | :---: |
| すべてのドライブのスキャン、全 15 種類のチャート、全 28 のテーマ | ✅ | ✅ |
| 検索、大きなファイル、重複ファイル、ディスクの変化、ドライブの状態 | ✅ | ✅ |
| **ファイルマネージャー**: フォルダを好きなだけ並べて表示、圧縮ファイルとサーバーにも対応 | ✅ | ✅ |
| SpaceTide 内でのコピーと移動 | ✅ 制限なし | ✅ 制限なし |
| クリーンアップと圧縮 | ✅ 制限なし | ✅ 制限なし |
| 削除、アンインストール、ファイルやフォルダの名前の変更 (1 つずつ)、元に戻す | ✅ | ✅ |
| [右クリックメニューからファイルやフォルダを開く](https://www.spacetide.app/ja/guide#scan-from-file-explorer) | ✅ | ✅ |
| ごみ箱を空にする、ごみ箱のファイルを元の場所に戻す | ✅ | ✅ |
| 変更を記録に残すスケジュールスキャン (最短 1 時間ごと) | ✅ | ✅ |
| ファイル名の一括変更、復元したファイルの別ドライブへの保存、マークした重複ファイルの削除またはハードリンクへの置換 | ✅ | プレビュー |
| エクスプローラーでのコピー、移動、貼り付け | ✅ | |
| [Windows のごみ箱のメニューにある「SpaceTide でごみ箱を空にする…」](../how-it-works.md#emptying-the-recycle-bin) | ✅ | |
| [ディスク容量の警告](https://www.spacetide.app/ja/guide#disk-space-alerts) (ドライブと、しきい値は自由に選べます) | ✅ | |
| エクスポート、コマンドライン | ✅ | |
| 価格 | $10 の買い切り、アップデート無料 | $0 |

<div align="center">

<a href="https://www.spacetide.app/ja/get"><img src="images/ja/button-free.svg" width="250" alt="無料ダウンロード" /></a>
<a href="https://www.spacetide.app/ja/get"><img src="images/ja/button-full.svg" width="250" alt="SpaceTide を購入、$10 の買い切り" /></a>

</div>

自分の PC なら、何台でも使えます。合わなければ、30 日以内に返金を受けられます。ソースは公開されているので、無料で[フル版を自分でビルド](#build)することもできます。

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
| [CCleaner](https://www.spacetide.app/ja/ccleaner-alternative) | どの項目も、消す前に説明します。レジストリは指示がない限りそのまま、バックグラウンドサービスなし、サブスクリプションなし。 |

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

- [ユーザーガイド](https://www.spacetide.app/ja/guide): アプリのすべてのページを例とともに解説
- [SpaceTide の仕組み](../how-it-works.md): ファストスキャン、変更ジャーナル、コピーの検証、復元、ドライブの状態
- [ベンチマーク](../benchmarks.md)と[コピーのベンチマーク](../copy-benchmarks.md): 結果と使用した環境
- [更新内容 · 1.6.0](../changelog/CHANGELOG.ja.md#160) · [English](../../CHANGELOG.md#160)
- [コントリビューション](../../CONTRIBUTING.md): ソースの構成、ビルド、テスト、スクリーンショット
- [セキュリティとプライバシーの報告](../../SECURITY.md): 問題を非公開で報告する方法

## SpaceTide を支援する

SpaceTide で時間を節約できたなら、[その価値に見合うと思う金額をチップとして送って](https://www.spacetide.app/ja/support)ください。金額はあなたが決められます。[フィードバックやバグ報告](https://github.com/zitahdev/SpaceTide/issues)も助けになります。

## コード署名ポリシー

Zitah LLC は、SpaceTide Free を含む SpaceTide の Windows 向けダウンロードに署名しています。[リリースポリシー](../RELEASING.md)では、誰がソースをレビューするのか、ダウンロードがどのようにビルドされるのか、署名をどう確認するのかを説明しています。

## ライセンス

SpaceTide は [GNU General Public License (GPL-3.0)](../../LICENSE.md) によるオープンソースです。使う、読む、ビルドする、変更する、共有することができます。変更の有無にかかわらず、ほかの人に渡すときは、ソースコードも同じライセンスで提供する必要があります。以前のバージョンには、公開時のライセンスがそのまま適用されます。アイコン、xxHash、ChainHash のライセンスは[サードパーティに関する通知](../../THIRD-PARTY-NOTICES.txt)に記載しています。

クリーンアップでオンにできるクリーンアップリスト、winapp2.ini と winapp3.ini は、[Winapp2 プロジェクト](https://github.com/MoscaDotTo/Winapp2)が作成し、[CC BY-SA 4.0](https://creativecommons.org/licenses/by-sa/4.0/) で共有しているものです。SpaceTide には含まれていません。使うことを選んだときに、SpaceTide がプロジェクトからダウンロードします。
