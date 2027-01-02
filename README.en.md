# Janto (雀砥)

[日本語](README.md)

Play, review, and re-solve your mistakes. **A riichi mahjong game that does it all on your phone** (Android, free, no ads).

Play against the mahjong AI [Miai](https://riichi.miai.moe/) and review the game right inside the app. Both play and review work offline (it only goes online to check for a new version, which you can turn off, and to sync through your own Google Drive if you turn that on; local play talks to devices on the same network). The app follows your phone's language; you can switch between Japanese and English in Settings > General. Voices are in Japanese only.

| Move-by-move review | Replays and grades |
|---|---|
| ![](images/en_review4.jpg) | ![](images/en_review3.jpg) |
| **Report** | **Make your own yaku** |
| ![](images/en_report1.jpg) | ![](images/en_yaku4.jpg) |
| **Check the "why"** | |
| ![](images/en_ask5.jpg) | |

## Features

- **Play**: four-player and three-player mahjong, East-only or hanchan, five CPU levels: Easy, Normal, Hard, Miai A (goes for 1st) and Miai C (avoids last)
- **Local play**: 2 to 4 people on the same Wi-Fi or tethering, with CPUs in empty seats. No server. Everyone needs the same version of the app
- **Free rules**: play with chips, choose the number of red fives, wareme and more
- **Review**: Miai's candidates and the loss for every move, plus a grade from S+ to E for each game
- **Mistake drill**: re-solve only the moves you got wrong. After answering, you can ask an AI about that move
- **Report**: match rate, mistake rate, weak spots by situation, and change over time
- **Ask AI**: hand a move to the Claude, Gemini or ChatGPT app as text and get an explanation. You can also ask about every mistake in a game at once (about 2 minutes for 20 moves, so if you don't want to wait, look through your mistakes and ask only about the one you don't understand). Paste the answer back to keep it with each move
- **Check the "why"**: the AI suggests a reason, and Miai tests it. Recalculate the move with the AI's "what if" conditions, such as a worse wait or a different dora, and see whether the best move changes. You can also change the scores and the round yourself, with or without an AI
- **Sync between devices** (optional, off by default): keep your games, reviews, AI answers and drill results in step across your phones and tablets through your own Google Drive. No developer server is involved
- **Yaku rules**: change the value of any yaku, or make your own

The app has an illustrated guide: press "How to use" on the home screen.

## Rules

Standard (ranked-style) games are based on Mahjong Soul. The one difference is that 4 han 30 fu and 3 han 60 fu count as mangan (kiriage mangan).

In games played under Special Rules, you can remove red fives, ippatsu or ura dora, change the value of any yaku, or make your own. You can also change about 20 scoring and flow settings: starting points, uma and oka, noten payments, busting, dealer repeats, minimum han, wareme, yakitori and more (set separately for four and three players).

## Install

1. Download `janto.apk` from [Releases](../../releases) and open it
2. If Android warns about unknown apps, allow it to continue

When a new version is out, a notice appears on the home screen. Tap it to open this page, then install over the old version (your games are kept).

For 64-bit phones and tablets with Android 8 or later. There is no iPhone version.
Extra steps may be needed once Google's developer verification starts.

Your games are stored on your phone. If you turn on Google Drive sync in Settings > Data, they are also kept in an area of your own Google Drive that only Janto uses. Yaku rules and settings are not synced, so export them from Settings > Data before changing phones.

## Terms

- This is a hobby project with no warranty. You are free to share screenshots and videos.
- The developer does not collect your information. See the [privacy policy](PRIVACY.md).
- **You may not extract the audio files in the app and use them for anything other than this game.** Everyone who uses the app must follow this rule.
- Janto is unofficial. It is not affiliated with the author of Miai, other mahjong games, or any AI company.
- Please don't use it to get move advice during live games elsewhere.
- Rather than re-uploading the APK, please link to this page.

## Credits

| What | Author / source | License |
|---|---|---|
| CPU and review model (unmodified) | Miai Mahjong by nanomena  https://riichi.miai.moe/ | [Miai Model License 1.0](licenses/miai_model.txt) |
| Inference engine Mikiri (modified for phones) | [nanomena/mikiri](https://github.com/nanomena/mikiri) | [MIT](licenses/mikiri.txt) |
| Review, report and drill logic | Miai Riichi Viewer (nanomena), Miai Scouter | [CPAL 1.0](source/LICENSE) ([source](source)) |
| Tile images (modified) | [FluffyStuff/riichi-mahjong-tiles](https://github.com/FluffyStuff/riichi-mahjong-tiles) | CC0 1.0 |
| Voice | VOICEVOX:黒沢冴白 | [Terms (Japanese)](https://www.virvoxproject.com/voicevoxの利用規約) |
| Tile sounds | "打牌" by 稿屋 隆 ([OpenTracks](https://opentracks.com/se/detail/310)) | The sounds may not be redistributed on their own |
| Fonts | BIZ UDPGothic, Yuji Boku | [SIL OFL 1.1](licenses/fonts.txt) |

Source code outside the `source` folder is not published.

## Bugs and requests

Please open an [issue](../../issues). Your phone model and a screenshot help a lot.
