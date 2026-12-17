# Command line

`windowparakeet-cli` transcribes files and reads the library from scripts. It uses the same models and library as the app.

It is installed with the app. To use it from any terminal, tick **Add the windowparakeet-cli command** in the installer, then open a new terminal.

```powershell
windowparakeet-cli models download parakeet-v3
windowparakeet-cli transcribe interview.mp3 --format srt
windowparakeet-cli transcribe .\recordings --output-dir .\transcripts --format md
windowparakeet-cli transcribe call.m4a --speakers 3
windowparakeet-cli list --search "budget" --json
windowparakeet-cli help
```

Formats are `txt`, `md`, `srt`, `vtt` and `json`. Add `--no-history` to keep a transcript out of the library.

| Exit code | Meaning |
|---|---|
| 0 | It worked |
| 1 | It failed |
| 2 | Wrong usage |
| 130 | Cancelled |
