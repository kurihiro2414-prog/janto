# 雀砥（じゃんと）

[English](README.en.md)

打って、検討して、解き直す。**スマホだけで完結する麻雀ゲーム**です（Android・無料・広告なし）。

麻雀AI [Miai](https://riichi.miai.moe/) と対局して、そのままアプリの中で牌譜を検討できます。対局も検討も、ネットにつながず動きます（通信するのは、新しい版の確認だけです。設定で止められます）。表示は日本語と英語を切り替えられます（設定→一般）。

| 1手ごとの検討 | 牌譜と評価 |
|---|---|
| ![](images/ja_review4.jpg) | ![](images/ja_review3.jpg) |
| **レポート** | **自分で役を作る** |
| ![](images/ja_report1.jpg) | ![](images/ja_yaku4.jpg) |

## できること

- **対局**：四人麻雀と三人麻雀。東風戦と半荘戦。CPUは「よわい」から「Miai」まで5段階
- **牌譜検討**：1手ごとにMiaiの候補と損が出ます。対局ごとにS+〜Eの評価つき
- **悪手ドリル**：自分の悪手だけを集めて解き直し
- **レポート**：一致度、悪手率、場面ごとの弱点、期間ごとの変化
- **AIに聞く**：気になる1手を、Claude・Gemini・ChatGPTのアプリに文章で渡して解説してもらえます
- **役のルール**：翻数や鳴きの可否を変えたり、自分で役を作ったりできます

くわしい操作は、アプリのホームの「使い方」に画面の画像つきで載せています。

## 入れ方

1. [Releases](../../releases) から `janto.apk` をダウンロードして開きます
2. 「提供元不明のアプリ」と出たら、許可すると進めます

新しい版が出ると、アプリのホームに知らせが出ます。押すとこのページが開くので、上書きで入れてください（牌譜は残ります）。

Android 8以降、64ビットのスマホやタブレット向けです。iPhoneでは使えません。
Googleの開発者確認が始まると、入れるときの手順が増えることがあります。

牌譜はスマホの中だけに保存されます。機種変更のときは、設定の「データ」から書き出してください。

## 利用について

- 個人が作った無保証のゲームです。画面や動画の公開は自由です
- **アプリに入っている音源のファイルを取り出して、このゲームとは別の用途で使うことを禁止します。** 利用する人は、この決まりを守ってください
- 雀砥は非公式のゲームで、Miaiの作者や、ほかの麻雀ゲーム、各AIの会社とは関係ありません
- ほかの麻雀ゲームの対戦中に、打つ手を教えてもらう目的では使わないでください
- APKをほかの場所に置き直すのではなく、このページを紹介してもらえると助かります

## 使っているもの

| もの | 作者・出典 | ライセンス |
|---|---|---|
| CPUと検討のモデル（変更なし） | Miai Mahjong by nanomena　https://riichi.miai.moe/ | [Miai Model License 1.0](licenses/miai_model.txt) |
| 推論エンジン Mikiri（スマホ用に変更） | [nanomena/mikiri](https://github.com/nanomena/mikiri) | [MIT](licenses/mikiri.txt) |
| 検討・レポート・ドリルの計算 | Miai Riichi Viewer（nanomena）、Miai Scouter | [CPAL 1.0](source/LICENSE)（[ソース](source)） |
| 牌の画像（色などを加工） | [FluffyStuff/riichi-mahjong-tiles](https://github.com/FluffyStuff/riichi-mahjong-tiles) | CC0 1.0 |
| 声 | VOICEVOX:黒沢冴白 | [利用規約](https://www.virvoxproject.com/voicevoxの利用規約) |
| 牌の音 | 「打牌」稿屋 隆（[OpenTracks](https://opentracks.com/se/detail/310)） | 音源だけの再配布は禁止 |
| 文字 | BIZ UDPGothic、Yuji Boku | [SIL OFL 1.1](licenses/fonts.txt) |

`source` フォルダ以外のソースコードは公開していません。

## 不具合や要望

[Issues](../../issues) にお願いします。機種名と、できれば画面の画像があると助かります。
