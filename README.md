<div align="center">

<img src="docs/media/icon.png" width="88" alt="">

# WindowParakeet

**Hold a key, talk, and your words appear where you are typing.**

Free voice typing, transcription and meeting notes for Windows, based on MacParakeet. Your audio never leaves your PC.

<a href="https://github.com/anik1617/windowsparakeet/releases/latest/download/WindowParakeet-Setup.exe"><img src="docs/media/download.svg" width="260" alt="Download for Windows"></a>

Windows 10 or 11. No account, no subscription, no graphics card.

<picture>
  <source media="(prefers-reduced-motion: reduce)" srcset="docs/media/dictation-still.webp">
  <img src="docs/media/dictation.webp" width="100%" alt="Holding Right Ctrl and saying: Hi Priya, um, can we move our call to Thursday at three? On release, the sentence appears in an email without the um. The same is then done in a code editor.">
</picture>

</div>

## Get started

1. **[Download the installer](https://github.com/anik1617/windowsparakeet/releases/latest/download/WindowParakeet-Setup.exe)** and open it. It does not need an administrator.
2. Let the app download its speech model. This is 488 MB, and happens once.
3. Click into any text box, hold **Right Ctrl**, talk, and let go.

> **"Windows protected your PC"?** Windows shows this for new apps that are not signed yet. Choose **More info**, then **Run anyway**. If you would rather check first, see [how to verify a download](SECURITY.md#check-a-download).

## Meetings, with names

Press record and it listens to your microphone and the PC's sound, so it works with Zoom, Meet, Teams or anything else. No bot joins the call. You get live text, then a full transcript that separates the speakers.

<picture>
  <source media="(prefers-reduced-motion: reduce)" srcset="docs/media/meeting-still.webp">
  <img src="docs/media/meeting.webp" width="100%" alt="Live text appears during a meeting. Afterwards the speakers are renamed to Maya and Tom, the recording plays with each word marked, and an AI summary lists decisions and tasks.">
</picture>

Always ask people before you record them. In many places the law requires it.

## Files, links and everything else

Drop in audio, video or a whole folder, or paste a YouTube or podcast link.

<img src="docs/media/home.webp" width="100%" alt="The home screen, with a box for files and links, a button to record a meeting, and a list of recent transcripts.">

- **Find anything.** Search every transcript, and click a word to hear it.
- **Take it with you.** Export to text, Markdown, Word, PDF, subtitles (SRT, VTT) or JSON.
- **Teach it your words.** Fix names, expand spoken shortcuts, and press Enter by voice.
- **Add AI if you want it.** Get summaries, ask questions about a transcript, or rewrite selected text in any app. Use Claude, OpenAI, Gemini or OpenRouter with your own key, or Ollama and LM Studio on your own PC.
- **Script it.** [`windowparakeet-cli`](docs/command-line.md) does the same work from a terminal.

## Private by design

Speech is recognised on your PC. There is no account, no telemetry and no tracking. The app goes online only when you:

- download a speech model
- paste a link to transcribe
- use an online AI provider, which is sent the text involved but never the audio.

API keys are encrypted with your Windows account. Recordings and transcripts are ordinary, unencrypted files in `%LOCALAPPDATA%\WindowParakeet`.

## Questions

<details>
<summary><b>How fast is it?</b></summary>

On a laptop with an Intel i7-12700H, a 4-second sentence takes about a quarter of a second. Long recordings take about a fourteenth of their length. It runs on the processor alone.
</details>

<details>
<summary><b>Which languages does it understand?</b></summary>

English and 24 other European languages, detected automatically. Chinese, Japanese and Korean are not supported yet. The app itself is in English.
</details>

<details>
<summary><b>What does my PC need?</b></summary>

64-bit Windows 10 (version 2004) or 11, about 1 GB of free memory and 1 GB of disk space. It has not been tested on Windows for Arm.
</details>

<details>
<summary><b>What does not work well yet?</b></summary>

- This is an early version that few people have used. Keep your own copy of important recordings.
- Windows does not let an app type into programs that run as administrator. The text is left on your clipboard instead.
- If you use speakers instead of headphones, your microphone also hears the other people. Repeated phrases are removed, but not perfectly.
- Meeting recordings are uncompressed, at up to 230 MB an hour.
- There are no automatic updates. Download the new installer and run it over the old one.
</details>

<details>
<summary><b>How do I remove it?</b></summary>

Uninstall it from Windows Settings. Your recordings and transcripts stay in `%LOCALAPPDATA%\WindowParakeet` until you delete that folder.
</details>

## Help build it

Bug reports, ideas and pull requests are welcome, and you do not need to write code to help. [CONTRIBUTING.md](CONTRIBUTING.md) explains how to run the app from source in three commands and lists features that are waiting for someone to build them.

## Credits

WindowParakeet is a Windows rewrite of [MacParakeet](https://github.com/moona3k/macparakeet) by Daniel Moon. If you have a Mac, use that. This is a separate project, and is not made or endorsed by its author. Speech recognition uses NVIDIA's Parakeet model through [sherpa-onnx](https://github.com/k2-fsa/sherpa-onnx).

Licensed under the [GPL-3.0](LICENSE): use it, change it and share it, as long as your version stays open too. It also includes [other people's work](THIRD_PARTY_LICENSES.md).
