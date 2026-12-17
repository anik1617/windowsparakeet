# WindowParakeet

Private, local voice typing, transcription and meeting notes for Windows.

It is a Windows rewrite of [MacParakeet](https://github.com/moona3k/macparakeet) by Daniel Moon. It is a separate project and is not made or endorsed by the MacParakeet author.

> **Early version.** It works on the author's PC but has not been used widely. Please keep your own copy of important recordings.

## What it does

- **Dictation in any app.** Hold Right Ctrl, speak, let go, and the text is pasted where your cursor is. Double-tap for hands-free. Esc cancels.
- **Files and links.** Drop in audio, video or a folder, or paste a YouTube, Apple Podcasts or other video link.
- **Meetings.** Records your microphone and the PC's sound as two tracks, shows live text as people talk, then makes a full one. Recordings survive a crash.
- **Speakers.** Labels who said what, and you can say how many people there were, before or afterwards.
- **Library.** Search, play back with each word marked as it is spoken, rename speakers, find and replace, take notes, and export to text, Markdown, Word, PDF, SRT, VTT or JSON.
- **Vocabulary.** Fix names, expand spoken snippets, and press Enter by voice.
- **AI, if you want it.** Summaries, questions about a transcript, and Transforms that rewrite selected text in any app. Works with Claude, OpenAI, Gemini, OpenRouter, Ollama, LM Studio and others.
- **Command line.** `windowparakeet-cli` transcribes files and reads the library from scripts.

## Privacy

Speech recognition runs on your PC, and audio is never uploaded. There is no account, no telemetry and no tracking.

The app uses the network only when you:

- download a speech model (from the sherpa-onnx project on GitHub)
- add a link (it downloads [yt-dlp](https://github.com/yt-dlp/yt-dlp) the first time, and contacts the site you linked to)
- set up an AI provider, which is then sent the text of the transcript, notes or selection involved. Ollama and LM Studio keep that on your PC.

The window is drawn by WebView2, which is part of Windows. It only shows files from the app's own folder, and its access to the internet is switched off.

API keys are encrypted with your Windows account. Everything else is stored unencrypted in `%LOCALAPPDATA%\WindowParakeet`.

Always ask people before you record them. In many places the law requires it.

## Requirements

- Windows 10 (version 2004) or 11, 64-bit
- About 1 GB of free memory and 1 GB of disk space. No graphics card is needed.
- The [WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/). Windows 11 includes it, and most Windows 10 PCs have it.
- The [.NET Desktop Runtime](https://dotnet.microsoft.com/download), version 9 or later. Use a version Microsoft still supports.

On an Intel i7-12700H, Parakeet v3 transcribes about 14 times faster than real time on the processor alone.

## Install from source

You need the .NET SDK, version 9 or later, and [Node.js](https://nodejs.org), version 22 or later.

```powershell
git clone https://github.com/anik1617/windowparakeet.git
cd windowparakeet
powershell -ExecutionPolicy Bypass -File scripts\publish.ps1 -Install
```

This installs for your account only and adds a Start menu entry. On first start, the app offers to download its speech model (488 MB).

## Command line

```powershell
windowparakeet-cli models download parakeet-v3
windowparakeet-cli transcribe interview.mp3 --format srt
windowparakeet-cli transcribe .\recordings --output-dir .\transcripts --format md
windowparakeet-cli list --search "budget" --json
windowparakeet-cli help
```

## Not here yet

These MacParakeet features have not been built for Windows:

- The Nemotron, Whisper and Cohere speech engines. Only Parakeet is available, so Chinese, Japanese and Korean are **not** supported.
- Live text while you dictate
- Calendar reminders, and starting or stopping meetings automatically
- Importing a recording as a meeting, splitting meetings, and automatic deletion of old audio
- Prompt collections, and separate AI settings for each prompt
- A second pair of dictation shortcuts, and pausing music while you dictate
- Automatic updates and a signed installer

## Known limits

- Windows does not let a normal app type into one that runs as administrator. The text is left on your clipboard instead.
- Meeting tracks are kept uncompressed, at about 115 MB an hour for each.
- If you use speakers instead of headphones, your microphone also hears the other people. Phrases that match what the PC was playing are removed, which works well but not perfectly.

## Development

```powershell
dotnet test
dotnet run --project src\WindowParakeet.App
```

| Project | Contents |
|---|---|
| `WindowParakeet.Core` | Text cleanup, speech, library, AI and exports. No Windows calls, except for unpacking models. |
| `WindowParakeet.Platform` | Keyboard hook, pasting, audio capture, decoding and PDF |
| `WindowParakeet.App` | The app: windows, tray icon, dictation pill, and the requests the interface can make (`Web`) |
| `WindowParakeet.Ui` | The interface, in React and Tailwind. Building the app builds it too. |
| `WindowParakeet.Cli` | The command line tool |

Set `WINDOWPARAKEET_HOME` to keep test data away from your real library. A `models` folder beside the solution is used in preference to the installed one.

## Licence

[GPL-3.0](LICENSE). Text cleanup rules, built-in prompts and the start and stop sounds come from MacParakeet, Copyright (C) 2026 Daniel Moon. See [third-party licences](THIRD_PARTY_LICENSES.md).
