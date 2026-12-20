# Windows でのビルドと検証

通常の利用には [配布 EXE](https://github.com/Mugen-Ibi/Middle-Finger-Detection/releases/latest/download/MiddleFingerDetection.exe) だけで足ります。以下はソースからビルドする手順です。作業ディレクトリはリポジトリ直下です。

## 前提

- Windows 11 x64、PowerShell 7.2 以上、Git。
- [global.json](../global.json) で示す .NET 10 SDK（10.0.405、同一機能バンドの新しいパッチも可）。Windows Desktop を含む x64 SDK を使用します。
- 配布版の作成には Visual Studio / Build Tools の MSVC x64 ビルドツールと再頒布可能なリリース CRT が必要です。画面の開発・試験には MSVC のコンパイル工程はありません。
- 初回のパッケージ復元と脆弱性情報の更新には NuGet への接続が必要です。モデルと表示素材は Git に格納しています。Git LFS、Node.js、Python、Web サーバーは不要です。
- 動画機能と `Media` カテゴリの統合試験は Windows のメディア機能（Media Foundation と H.264 コーデック）を使用します。アプリは実行時に FFmpeg を利用しません。

## 開発・検査

```powershell
./scripts/verify-assets.ps1
dotnet restore --locked-mode
dotnet build -c Release --no-restore
dotnet format MiddleFingerDetection.slnx --no-restore --verify-no-changes
dotnet package list --vulnerable --include-transitive --no-restore
dotnet test -c Release --no-build --filter "TestCategory!=Hardware" --logger "console;verbosity=normal"
dotnet run --project src/Party.Studio -c Release --no-build
```

[Directory.Build.props](../Directory.Build.props) で nullable、推奨アナライザー、警告のエラー化、推移的パッケージまでの監査を有効にしています。依存の意図的な更新時だけ `dotnet restore --force-evaluate` を使い、各 `packages.lock.json` の差分と配布物のライセンスを確認します。

実写、関節、発動時刻の検査条件は [回帰評価](../datasets/gestures/README.md) を参照してください。描画結果をファイルで確認するには次のようにします。

```powershell
$env:MFD_RENDER_DIR = Join-Path $PWD 'artifacts/screens'
try {
    dotnet test -c Release --no-build --filter "TestCategory!=Hardware" --logger "console;verbosity=detailed"
}
finally {
    Remove-Item Env:MFD_RENDER_DIR
}
```

`WindowTests` は WPF ウィンドウを画面外で実際に開きます。出力される画像は同梱イラスト・テスト用写真・模擬機器名による画面です。個人の映像は書き出しません。生成物の再利用時は [写真の条件](../tests/fixtures/README.md) を確認してください。

## 単体 EXE

```powershell
./scripts/publish.ps1
./scripts/verify-release.ps1
pwsh -NoProfile -STA -File ./scripts/smoke.ps1
```

[publish.ps1](../scripts/publish.ps1) は `vswhere` で MSVC の再頒布ディレクトリを探します。必要なら `-VCRedistRoot` に x64 の `Microsoft.VC*.CRT` ディレクトリを渡します。`msvcp140.dll`、`msvcp140_1.dll`、`vcruntime140.dll`、`vcruntime140_1.dll` を同梱します。`-OutputDirectory` で出力先を指定できます。ライセンスは [new-notices.ps1](../scripts/new-notices.ps1) で復元済みのパッケージから集めます。

`artifacts/windows/` に `MiddleFingerDetection.exe`、`THIRD_PARTY_NOTICES.txt`、`SHA256SUMS.txt` ができます。署名工程はありません。配布用には上記スクリプトを使ってください。[単一ファイルのプロファイル](../src/Party.Studio/Properties/PublishProfiles/Standalone.pubxml) ではネイティブ依存の展開と圧縮が有効です。

[smoke.ps1](../scripts/smoke.ps1) は Windows の対話デスクトップで動かします。別ディレクトリに EXE だけをコピーし、未使用の展開先で `--self-test` と UI Automation を実行します。自己検査はカメラと設定を開かずに両モデルを実行します。終了コードは 0 が成功、1 が想定外の出力、2 が実行エラーです。UI 試験は実写の判定、保存の選択、6 つのパッド、設定、ライセンス、出力画面、TCP と子プロセスの状態、正常終了を確認します。通常はカメラを開きません。

上記の `MFD_RENDER_DIR` 付き試験で `artifacts/screens/手の動画 入力.mp4` が生成されます。`pwsh -NoProfile -STA -File ./scripts/smoke.ps1 -Clip` はこの動画を EXE に渡し、片手・両手の発動、シーク、終了まで追加で確認します。

## 実機カメラを使う場合

実際の機器を使ってよい環境で、一覧に表示される機器名を正確に指定してください。テスト中はカメラが作動します。記録するのはフレーム数、処理時間、状態などです。

```powershell
$env:MFD_CAMERA_TEST_DEVICE = Read-Host '使用するカラー映像の機器名'
try {
    dotnet test -c Release --no-build --filter "TestCategory=Hardware" --logger "console;verbosity=detailed"
    pwsh -NoProfile -STA -File ./scripts/smoke.ps1 -CameraName $env:MFD_CAMERA_TEST_DEVICE
}
finally {
    Remove-Item Env:MFD_CAMERA_TEST_DEVICE
}
```

テストホストと配布 EXE で結果が異なることがあります。両方の結果を分けて記録してください。[実機での制約](validation.md)

## リリース

[Windows standalone](../.github/workflows/build-windows.yml) はプルリクエスト、main への push、手動実行で検査します。CI ではテスト用の写真と、その場で生成した MP4 で配布用 EXE を操作します。テスト画像・映像は配布物に含めません。自動公開はしません。実機カメラは CI の対象外です。

1. バージョン、変更履歴、検証記録、リリースノートを更新します。対象のコミットで CI が完了したら、その実行の `MiddleFingerDetection-windows-x64` を空のディレクトリに取得します。
2. デモ動画を添付する場合は同じコミットの作業ツリーで `./scripts/render-demo.ps1` を実行します。開発環境の FFmpeg（libx264）を使います。作業中は約 610 MB の一時領域を使用します。
3. `./scripts/verify-release.ps1 -Directory <取得先> -AttachDemo` で検証済みの成果物に動画とその SHA-256 を追加します。動画を付けない場合は `-AttachDemo` を外します。
4. `pwsh -NoProfile -STA -File ./scripts/smoke.ps1 -Exe <取得先>/MiddleFingerDetection.exe` で確認します。対象コミットにタグを付けて GitHub Releases へ公開します。
5. 公開ファイルを別フォルダーへ再取得し、`./scripts/verify-release.ps1 -Directory <再取得先>` と EXE の動作試験を再実行します。main、タグ、CI のコミットも照合します。
