# 中指を上げてから画面に出るまで

設計の中心は、手元で作った演出を「意図したときだけ、意図した画面へ出せる」ことです。中指は片手と両手で別々のアクションを持ちます。指に付く装飾は追跡中、画面全体の衝撃波や文字はポーズが確定した瞬間に始まります。

## 境界

| プロジェクト | 担当 | 依存関係 |
| --- | --- | --- |
| [Party.Core](../src/Party.Core) | 関節の分類、両手の合成、時間判定、演出設定と安全な保存 | .NET 標準ライブラリ |
| [Party.Vision](../src/Party.Vision) | 画素から手の位置と関節を推定、最大 2 手を追跡 | Core、ONNX Runtime CPU |
| [Party.Studio](../src/Party.Studio) | WPF 画面、Windows の映像・写真入力、描画、音、保存 | Vision、Core、Windows SDK、System.IO.Hashing |
| [Party.Tests](../tests/Party.Tests) | 実写の再現試験、時間判定、WPF の操作、画像・音声形式と実機チェック | 本体 3 プロジェクト、MSTest |

Windows 専用の WPF を選んだ理由は、カメラと複数ウィンドウを単一プロセスで扱え、同じ描画処理をオフスクリーンでも検査できるためです。HTTP 待ち受け、WebView、スクリプト実行環境、オンラインの推論 API は使いません。配布サイズと初回の展開コストを受け入れて、.NET、ネイティブ依存ライブラリ、モデル、フォントを 1 本の EXE に含めています。

## 映像を追いかける

1. [CameraCatalog](../src/Party.Studio/Capture/CameraCatalog.cs) がカラー映像の取得元を列挙します。起動時は撮影しません。ユーザーが開始したときにだけ [CameraSession](../src/Party.Studio/Capture/CameraSession.cs) が UI スレッドで [MediaCapture と MediaFrameReader](https://learn.microsoft.com/en-us/windows/apps/develop/camera/process-media-frames-with-mediaframereader) を初期化します。共有読み取り・映像専用です。
2. BGRA8、長辺最大 1280 px を優先し、変換に非対応の場合はネイティブ解像度・形式も試します。入力待ち行列は 1 フレームです。混雑時は古いフレームを破棄して解放します。ワーカーが受け取るまでに 250 ms を超えたフレームは推論しません。
3. [HandTracker](../src/Party.Vision/HandTracker.cs) は手のひら検出器を最大 1 回 / フレーム実行します。全体、中央や左右、より狭い領域を順番に調べ、16:9 の端や小さい手を探します。手の位置が分かれば前の座標から回転と拡大率を予測します。片手を検出した直後は反対側も早めに調べます。
4. 手のひら検出は 192 × 192、指の推定は回転補正した 224 × 224 の RGB 入力です。関節モデルの 2D 投影と 3D 相対座標を分けて受け取ります。単色の照明が極端に強いときは推論用のサンプルだけ最大チャンネルから明度を取ります。元の画素は変えません。セッションごとにテンソルのメモリを再利用し、推論は逐次、演算内は 2 スレッド、待機時のスピンは無効です。
5. WPF への転送を待ってから同じ画素バッファを再利用します。停止済み、または到着から 350 ms を超えた結果は表示しません。映像が止まると追跡と画面をクリアし、受信が再開しなければセッションを終了します。最初のフレームは約 15 秒、通常時は約 5 秒が待機の目安です。デバイスの初期化時間は別です。

通常の探索で手のひらが見つからなければ、接写の中指だけを対象に、画面の下側に余白を設けた大きな正方形から関節を推定します。通常より高い信頼度（0.93 以上）に加え、推定手首が画面より下、中指の先が画面内、付け根からの高さが映像の 40% 以上で直立に近いことを要求します。指先の炎は投影方向の余白に収まるようサイズと位置を調整します。

### 判定と演出を分ける理由

[Gestures](../src/Party.Core/Gestures.cs) は各指の関節の角度、伸び率、手首からの距離を使います。半端な曲げは棄却し、親指の上下には投影方向と他の指からの突出も要求します。片方だけが認識されたらその手を採用し、異なる有効ポーズが衝突したら発動しません。中指が 2 本のときは専用の両手判定です。

[HoldGate](../src/Party.Core/HoldGate.cs) は単調時計のフレーム時刻で同じポーズの保持を測ります。標準 300 ms。120 ms 以内の短い見失いでは候補を維持し、見えない時間は加算しません。時刻の逆行や 240 ms を超えるフレーム間隔で状態をリセットします。発動後は 360 ms 以上ポーズを解けば再発動できます。例外として片手の中指から両手への移行は一度だけ通します。

[FingerTracking](../src/Party.Studio/Stage/FingerTracking.cs) は関節 9 と 12 を表示座標に射影し、付け根と先端を追跡します。左右は画面上の並び順で決め、片方が一瞬隠れたときは 110 ms まで直前の位置を使います。小さな移動は滑らかにし、大きく振ったときは追従を速めます。[光の軌跡](../src/Party.Studio/Stage/FingerTrail.cs) は 235 ms で消え、瞬間移動や片手・両手の切り替えはつなぎません。指の追従と演出の確定を分けることで、手を出してすぐに指先の反応が見えてもメッセージと効果音は連発しません。

## プレビュー、出力、保存

[StageSurface](../src/Party.Studio/Stage/StageSurface.cs) は 1280 × 720 の共通座標に描画します。[Cue](../src/Party.Studio/Stage/Cue.cs) は発動時点の設定と時刻を持ちます。出力ウィンドウとプレビューが同じ時刻で描画するので、描画頻度が異なってもアニメーションの進行が一致します。試し再生はプレビューにだけ重ねます。出力画面が選べる背景は緑、青、明示的に指定するカメラの 3 種です。

[Photo](../src/Party.Studio/Capture/Photo.cs) は端末上の画像を 1 枚ずつデコードし、同じトラッカーで最大 14 回の探索と安定判定を行います。写真はリハーサルだけを起動します。表示の左右反転はカメラだけに適用します。

[AnchorWindow](../src/Party.Studio/AnchorWindow.xaml.cs) で、指先と付け根を写真や透明レイヤーの上に配置できます。ポーズが一致すれば検出位置を使い、一致しなければ中央付近に仮置きします。編集点は 1280 × 720 の共通座標で保持し、保存時には手動で合わせた位置を優先します。操作用のガイドは編集画面だけの要素です。

[Sticker](../src/Party.Studio/Stage/Sticker.cs) は保存専用の新しい描画状態を作り、カメラから独立した STA スレッドで処理します。初期状態は透明背景です。指先に合わせたレイヤーには座標のみを渡し、明示的に写真合成を選んだ場合だけ縮小写真を渡します。[APNG エンコーダー](../src/Party.Studio/Stage/AnimatedPng.cs) は [PNG 仕様](https://www.w3.org/TR/png-3/) に沿って静止表示用の代表画像と、非乗算 RGBA のフレームを順に書きます。全フレームをメモリに溜めません。

### 短い動画

[ClipSource](../src/Party.Studio/Capture/ClipSource.cs) はローカルの MP4 を開き、Windows の [MediaComposition.GetThumbnailsAsync](https://learn.microsoft.com/en-us/uwp/api/windows.media.editing.mediacomposition.getthumbnailsasync) で選択区間のフレームを 8 枚ずつ取得します。表示方向を反映した縦横比を保ち、960 × 540 の内側に収めます。1 区間は最大 5 秒 × 24 fps です。推論用の画素は 1 枚分を使い回し、シーク用に圧縮された縮小画像を保持します。プレビューと MP4 保存はそれぞれ専用の `WriteableBitmap` に必要なフレームを展開し、透過 APNG では展開しません。

[ClipSequence](../src/Party.Studio/Stage/ClipSequence.cs) はカメラと同じ分類器、保持判定、追従処理を使い、時刻を動画内のフレーム番号から決めます。任意のフレームへ移動したときに直前の軌跡も再現します。[ClipExport](../src/Party.Studio/Stage/ClipExport.cs) は透明な APNG には座標と演出だけを渡します。MP4 を選んだ場合は合成したフレームを Windows の [MediaStreamSource と MediaTranscoder](https://learn.microsoft.com/en-us/windows/uwp/audio-video-camera/screen-capture-video) に送り、無音の H.264 に変換します。UI との間でカメラのバッファは共有しません。

設定・画像・動画は [AtomicFile](../src/Party.Core/AtomicFile.cs) で同一ディレクトリの一時ファイルに書き、完了後に置換します。エラー・キャンセルでは以前のファイルを維持します。扱うデータの詳細は [プライバシー](privacy.md) を参照してください。
