# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

WindowParakeet is a Windows rewrite of MacParakeet in C#/.NET 9 and WPF. This repository is public.

## Commands

```powershell
dotnet build WindowParakeet.sln
dotnet test
dotnet test --filter "FullyQualifiedName~HotkeyTests"
dotnet run --project src\WindowParakeet.App
dotnet run --project src\WindowParakeet.Cli -- health
```

Set `WINDOWPARAKEET_HOME` to a temporary folder before running the app or command line tool, so tests never touch a real library.

## Structure

- `Core` is plain `net9.0` and holds all logic that can be tested without Windows. `Platform` holds Windows calls. `App` and `Cli` only connect them.
- `AppServices` creates one of everything. All speech goes through `SpeechScheduler`, which has a lane for dictation and a lane for everything else. Do not create a second engine: the model uses about 900 MB.
- `DictationController` turns shortcut events into pasted text. `HotkeyEngine` is the pure gesture logic behind `KeyboardHook`. Hook handlers must only queue work, because Windows removes slow hooks.
- `TranscriptionService` runs one job at a time. It saves with `LibraryStore.SaveResult`, which leaves titles, notes and speaker names alone because the user may edit them during a job.
- Meetings record two WAV tracks. `TrackWriter` fills gaps with silence, because Windows sends nothing while the PC is quiet. `MeetingMerger` removes speech the microphone overheard.

## Rules

- Audio never leaves the PC. Text goes only to an AI provider the user has set up. There is no telemetry.
- Transcripts are untrusted text. Command-line AI agents must run without tools (`CommandProvider.WithoutTools`) and never automatically.
- Never delete or change a user's original files. Confirm before deleting recordings.
- Schema changes are new entries in `LibraryStore.Migrations`. Never edit an existing one.
- `TextPipelineTests` expectations come from MacParakeet. Keep them the same so both apps clean text alike.
- Do not set `MediaPlayer.ScrubbingEnabled`: files then never finish opening.
- Keep the app's own name and icon. The MacParakeet name and logo belong to that project.

## Reference

The optional `macparakeet/` folder is a local copy of the Mac source, ignored by git. Never edit or commit it here.
