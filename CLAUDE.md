# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

WindowParakeet is a Windows rewrite of MacParakeet in C#/.NET 10, with an interface in React shown by WebView2. This repository is public.

## Commands

```powershell
dotnet build WindowParakeet.sln
dotnet test
dotnet test --filter "FullyQualifiedName~HotkeyTests"
dotnet run --project src\WindowParakeet.App   # also builds the interface with npm
npm run check --prefix src\WindowParakeet.Ui  # type check only
dotnet run --project src\WindowParakeet.Cli -- health
scripts\publish.ps1 -Installer               # dist\WindowParakeet-Setup.exe, needs Inno Setup 6.7
```

Set `WINDOWPARAKEET_HOME` to a temporary folder before running the app or command line tool, so tests never touch a real library.

## Structure

- `Core` is plain `net10.0` and holds all logic that can be tested without Windows. `Platform` holds Windows calls. `App` and `Cli` only connect them.
- `Ui` is the interface. It calls methods and hears events through `lib/host.ts`; the other end is `App/Web/Api*.cs`. A new method needs a handler there, and an argument record in `Messages.cs`.
- `AppView` hosts the page. The main window really closes a second after it is hidden, to free the browser's memory, so keep long work in C#.
- The dictation pill (`OverlayWindow`, `LevelMeter`) stays native WPF: it must appear at once and never take focus.
- `AppServices` creates one of everything. All speech goes through `SpeechScheduler`, which has a lane for dictation and a lane for everything else. Do not create a second engine: the model uses about 900 MB.
- `DictationController` turns shortcut events into pasted text. `HotkeyEngine` is the pure gesture logic behind `KeyboardHook`. Hook handlers must only queue work, because Windows removes slow hooks.
- `TranscriptionService` runs one job at a time. It saves with `LibraryStore.SaveResult`, which leaves titles, notes and speaker names alone because the user may edit them during a job.
- Meetings record two WAV tracks. `TrackWriter` fills gaps with silence, because Windows sends nothing while the PC is quiet. `MeetingMerger` removes speech the microphone overheard.
- Releases include .NET. A tag such as `v0.2.0` makes GitHub build a draft release, and must match `Version` in `Directory.Build.props`.
- `scripts/smoke-test.ps1` installs and uses the app on GitHub's clean machines. Do not call tools that come with Windows without checking Windows 10: its `tar` hangs on bzip2.

## Rules

- Audio never leaves the PC. Text goes only to an AI provider the user has set up. There is no telemetry.
- The page is untrusted too. Never use `dangerouslySetInnerHTML`, never send it an API key, and never accept a file path from it.
- WebView2 must stay offline. After changing its options, check that its processes have no outside connections.
- Transcripts are untrusted text. Command-line AI agents must run without tools (`CommandProvider.WithoutTools`) and never automatically.
- Never delete or change a user's original files. Confirm before deleting recordings.
- Schema changes are new entries in `LibraryStore.Migrations`. Never edit an existing one.
- `TextPipelineTests` expectations come from MacParakeet. Keep them the same so both apps clean text alike.
- The look is dark and matte, with colours from `styles.css` only. No purple, and never the Windows accent colour. Coral only means recording or deleting. Speaker colours were checked for colour blindness.
- A new package that ships with the app needs its licence text in `licenses` and a line in `THIRD_PARTY_LICENSES.md`.
- Do not copy from React Bits or Animate UI. Their Commons Clause conflicts with the GPL. Cult UI, shadcn/ui and Kibo UI are MIT.
- Keep the app's own name and icon. The MacParakeet name and logo belong to that project.

## Reference

The optional `macparakeet/` folder is a local copy of the Mac source, ignored by git. Never edit or commit it here.
