# Third-party components

Middle Finger Detection's own source code is under the [MIT license](LICENSE). The following works retain their own licenses. [Source asset checksums](scripts/assets.sha256) are verified before publication. The release includes `THIRD_PARTY_NOTICES.txt`, also available in the executable under **使い方 → ライセンス**. [The packaging script](scripts/new-notices.ps1) reads the licenses and notices from the same packages as the build.

## Models

Unmodified February 2023 ONNX artifacts from [OpenCV Zoo at 48b10fa](https://github.com/opencv/opencv_zoo/tree/48b10fa505aeb51fbd127fc60a5c660040e823b7/models). The original model family is [MediaPipe Hands](https://ai.google.dev/edge/mediapipe/solutions/vision/hand_landmarker).

| Model | License from the upstream model directory |
| --- | --- |
| [Palm Detection](https://github.com/opencv/opencv_zoo/tree/48b10fa505aeb51fbd127fc60a5c660040e823b7/models/palm_detection_mediapipe) | [Apache 2.0](src/Party.Vision/Models/palm_detection_mediapipe.LICENSE) |
| [Hand Pose Estimation](https://github.com/opencv/opencv_zoo/tree/48b10fa505aeb51fbd127fc60a5c660040e823b7/models/handpose_estimation_mediapipe) | [Apache 2.0](src/Party.Vision/Models/handpose_estimation_mediapipe.LICENSE) |

The application does its own image preparation, tracking, classification and drawing. It does not ship OpenCV, the MediaPipe framework or the training data.

## Graphics and lettering

- [Microsoft Fluent Emoji](https://github.com/microsoft/fluentui-emoji/tree/1ffb34c752ecf5d402f04cfb4b392c77f57c54bc/assets), © Microsoft Corporation, [MIT](src/Party.Studio/Art/Fluent/LICENSE.txt). The [eleven 3D PNGs](src/Party.Studio/Art/Fluent) depict five hand signs, collision, fire, party popper, sparkles, red heart and bubbles. The double-middle stamp draws the same hand twice. Keep the MIT notice with redistributions of the artwork.
- [Lilita One](https://github.com/google/fonts/tree/ba5b6e57f9ba58c967fbe54dafb5eaa12fcc77c9/ofl/lilitaone), © 2011 Juan Montoreano, [SIL Open Font License 1.1](src/Party.Studio/Fonts/lilitaone/OFL.txt).
- [M PLUS Rounded 1c Black](https://github.com/google/fonts/tree/ba5b6e57f9ba58c967fbe54dafb5eaa12fcc77c9/ofl/mplusrounded1c), © 2016 The Rounded M+ Project Authors, [SIL Open Font License 1.1](src/Party.Studio/Fonts/mplusrounded1c/OFL.txt).
- The six pre-rendered mascot illustrations were created for this application. [Prompts and provenance](docs/artwork.md). The sound cues are synthesized in [ReactionAudio.cs](src/Party.Studio/ReactionAudio.cs).

## Runtime

- [ONNX Runtime](https://github.com/microsoft/onnxruntime), Microsoft.ML.OnnxRuntime and Managed 1.32.0, [MIT](https://github.com/microsoft/onnxruntime/blob/v1.32.0/LICENSE) with upstream third-party notices.
- [.NET runtime](https://github.com/dotnet/runtime), Windows Desktop runtime, System.Numerics.Tensors and System.IO.Hashing, .NET Foundation, Microsoft and contributors, [MIT](https://github.com/dotnet/runtime/blob/main/LICENSE.TXT) with their respective notices. Exact dependency versions are in the [studio lock file](src/Party.Studio/packages.lock.json) and the release notices.
- Microsoft Windows SDK projections and the Visual C++ x64 runtime are subject to the applicable Microsoft software terms. See the [Windows SDK license](https://aka.ms/WinSDKLicenseURL) and [Visual Studio redistribution list](https://learn.microsoft.com/en-us/visualstudio/releases/2026/redistribution). Use the redistributable files supplied with a properly licensed build environment.

## Development and tests

See [fixture attribution](tests/fixtures/README.md) for the two CC BY-SA 3.0 photographs by TexasDex and Gabrie, the public domain photographs by Nathan Spratt and Morfeo753951, and the five Apache 2.0 MediaPipe assets. [Frozen joint coordinates](datasets/gestures/manifest.json) were derived from the MediaPipe assets. The release EXE contains no test photographs or recorded landmarks. MSTest, the test platform and the optional [FFmpeg](https://ffmpeg.org/) command used to encode the demonstration video are development tools only.
