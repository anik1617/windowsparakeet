# Third-party software and models

WindowParakeet is licensed under the [GPL-3.0](LICENSE). It builds on the work below.

## Source material

| Work | Used for | Licence |
|---|---|---|
| [MacParakeet](https://github.com/moona3k/macparakeet), Copyright (C) 2026 Daniel Moon | Design, text cleanup rules and their test cases, built-in prompts, start and stop sounds | GPL-3.0 |

## Libraries included in the app

| Library | Licence |
|---|---|
| [sherpa-onnx](https://github.com/k2-fsa/sherpa-onnx) | Apache-2.0 |
| [ONNX Runtime](https://github.com/microsoft/onnxruntime), included in sherpa-onnx | MIT |
| [NAudio](https://github.com/naudio/NAudio) | MIT |
| [Anthropic C# SDK](https://github.com/anthropics/anthropic-sdk-csharp) | Apache-2.0 |
| [PDFsharp and MigraDoc](https://github.com/empira/PDFsharp) 6.2 | MIT |
| [Microsoft.Data.Sqlite](https://github.com/dotnet/efcore) and other .NET libraries | MIT |
| [SQLitePCLRaw](https://github.com/ericsink/SQLitePCL.raw) | Apache-2.0 |
| [SQLite](https://sqlite.org/copyright.html) | Public domain |

## Downloaded when you ask for them

These are not part of this repository or the app. Each has its own terms, which you should read at the source.

| Item | Source |
|---|---|
| Parakeet TDT 0.6B v2 and v3 speech models, by NVIDIA. Version 3 is licensed under [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/). NVIDIA does not endorse this project. | [NVIDIA on Hugging Face](https://huggingface.co/nvidia/parakeet-tdt-0.6b-v3), converted by sherpa-onnx |
| pyannote segmentation 3.0 | [pyannote on Hugging Face](https://huggingface.co/pyannote/segmentation-3.0), converted by sherpa-onnx |
| WeSpeaker ResNet34-LM voice model | [WeSpeaker](https://github.com/wenet-e2e/wespeaker), converted by sherpa-onnx |
| yt-dlp | [yt-dlp](https://github.com/yt-dlp/yt-dlp) |
