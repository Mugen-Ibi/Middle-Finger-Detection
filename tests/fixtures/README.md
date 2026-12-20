# テスト用素材の出典

公開された JPEG を改変せずにテストに使っています。大会場での実測や一般の利用者の映像は含みません。アプリには同梱しません。[ファイルごとの URL と SHA-256](../../datasets/gestures/manifest.json) を参照してください。

| ファイル | 著作者・出典 | 条件 |
| --- | --- | --- |
| [middle_back.jpg](middle_back.jpg) | TexasDex, [Middle finger.JPG](https://commons.wikimedia.org/wiki/File:Middle_finger.JPG), 2004 | [CC BY-SA 3.0](https://creativecommons.org/licenses/by-sa/3.0/) |
| [middle_close.jpg](middle_close.jpg) | Nathan Spratt (Shmithers), [Thefinger.jpg](https://commons.wikimedia.org/wiki/File:Thefinger.jpg), 2007 | 著作者がパブリックドメインに提供 |
| [middle_palm.jpg](middle_palm.jpg) | Gabrie, [Middle finger2.jpg](https://commons.wikimedia.org/wiki/File:Middle_finger2.jpg), 2012 | [CC BY-SA 3.0](https://creativecommons.org/licenses/by-sa/3.0/) |
| [rock.jpg](rock.jpg) | Morfeo753951, [Signofthehorns.jpg](https://commons.wikimedia.org/wiki/File:Signofthehorns.jpg), 2008 | 著作者がパブリックドメインに提供 |
| `fist.jpg`、`pointing_up.jpg`、`right_hands.jpg`、`thumb_up.jpg`、`victory.jpg` | The MediaPipe Authors, [MediaPipe](https://github.com/google-ai-edge/mediapipe) | [Apache License 2.0](MEDIAPIPE_LICENSE.txt) |

アプリの MIT ライセンスは第三者の写真には適用されません。写真を再利用するときは各画像の条件を確認してください。テスト中に作る回転、合成、反転、露出変更はメモリ上で行います。ローカルに描画確認用の画像を書き出す場合も、写真を含む画像の扱いは同じです。

## 動画

[portrait.mp4](portrait.mp4) と [rotation.mp4](rotation.mp4) はこのプロジェクト用に FFmpeg のカラー生成フィルターと libx264 で作った 3 秒の無音動画です。MIT ライセンスが適用されます。上半分が赤、下半分が緑で、左上が黄色になるように構成しています。一方は 360 × 640 の縦映像、もう一方は 640 × 360 の横映像に 90 度の表示回転を指定しています。映像の再生・試験には Windows のコーデックを使います。
