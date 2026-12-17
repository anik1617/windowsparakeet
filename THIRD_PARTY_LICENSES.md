# Third-party software and models

WindowParakeet is licensed under the [GPL-3.0](LICENSE). It builds on the work below.

## Source material

| Work | Used for | Licence |
|---|---|---|
| [MacParakeet](https://github.com/moona3k/macparakeet), Copyright (C) 2026 Daniel Moon | Design, text cleanup rules and their test cases, built-in prompts, start and stop sounds | GPL-3.0 |

## Libraries included in the app

Their full licence texts are in [`licenses`](licenses), which is installed with the app.

| Library | Licence |
|---|---|
| [sherpa-onnx](https://github.com/k2-fsa/sherpa-onnx) | Apache-2.0 |
| [ONNX Runtime](https://github.com/microsoft/onnxruntime), included in sherpa-onnx | MIT |
| [SharpZipLib](https://github.com/icsharpcode/SharpZipLib) | MIT |
| [NAudio](https://github.com/naudio/NAudio) | MIT |
| [Anthropic C# SDK](https://github.com/anthropics/anthropic-sdk-csharp) | Apache-2.0, with parts under MIT |
| [.NET](https://github.com/dotnet/runtime), with WPF and Windows Forms | MIT |
| [PDFsharp and MigraDoc](https://github.com/empira/PDFsharp) 6.2 | MIT |
| [Microsoft.Data.Sqlite](https://github.com/dotnet/efcore) and other .NET libraries | MIT |
| [SQLitePCLRaw](https://github.com/ericsink/SQLitePCL.raw) | Apache-2.0 |
| [SQLite](https://sqlite.org/copyright.html) | Public domain |
| [WebView2 SDK](https://developer.microsoft.com/microsoft-edge/webview2/) | BSD-3-Clause |
| [React](https://react.dev), [Motion](https://motion.dev), [Radix](https://www.radix-ui.com), [Lucide](https://lucide.dev), [Paper Shaders](https://github.com/paper-design/shaders) and the packages they use | MIT, ISC, 0BSD and Apache-2.0. The full texts are in `ui\licenses.md` beside the app. |
| [Atkinson Hyperlegible Next](https://github.com/googlefonts/atkinson-hyperlegible-next) font | OFL-1.1. The full text is in `ui\font-license.txt`. |

## Interface parts copied into this repository

Each file names its source. They were changed to fit the app.

| Work | Files in `src/WindowParakeet.Ui/src/components` |
|---|---|
| [Cult UI](https://www.cult-ui.com), Copyright (c) 2023 Jordan-Gilliam | `cult` |
| [shadcn/ui](https://ui.shadcn.com), Copyright (c) 2023 shadcn | `ui` |

Both use the MIT License:

> Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the "Software"), to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the following conditions:
>
> The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software.
>
> THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.

## Downloaded when you ask for them

These are not part of this repository or the app. Each has its own terms, which you should read at the source.

| Item | Source |
|---|---|
| Parakeet TDT 0.6B v2 and v3 speech models, by NVIDIA. Version 3 is licensed under [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/). NVIDIA does not endorse this project. | [NVIDIA on Hugging Face](https://huggingface.co/nvidia/parakeet-tdt-0.6b-v3), converted by sherpa-onnx |
| pyannote segmentation 3.0 | [pyannote on Hugging Face](https://huggingface.co/pyannote/segmentation-3.0), converted by sherpa-onnx |
| WeSpeaker ResNet34-LM voice model | [WeSpeaker](https://github.com/wenet-e2e/wespeaker), converted by sherpa-onnx |
| yt-dlp | [yt-dlp](https://github.com/yt-dlp/yt-dlp) |

The installer downloads the [WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/) from Microsoft if the PC does not have it.
