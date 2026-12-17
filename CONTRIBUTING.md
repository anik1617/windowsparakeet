# Contributing

Thank you for helping. Small fixes are as welcome as large features.

## Without writing code

- **Report a bug** or **suggest a feature** with the [issue forms](https://github.com/anik1617/windowparakeet/issues/new/choose).
- **Test it** on your PC, with your microphone and your meeting app, and say what happened. Reports from Windows 10 and from Arm PCs are especially useful.
- **Improve the writing.** If something in the app or these pages confused you, that is a bug.

Do not attach private recordings or transcripts. Issues are public.

## Run it from source

You need Windows, the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) and [Node.js](https://nodejs.org) 22 or later.

```powershell
git clone https://github.com/anik1617/windowparakeet.git
cd windowparakeet
dotnet run --project src\WindowParakeet.App
```

The app offers to download its speech model the first time. Quit the installed app first if you have it, because both use the same library. To try things without touching your own library, set another folder before you start it:

```powershell
$env:WINDOWPARAKEET_HOME = "$env:TEMP\parakeet-test"
```

Run the tests with `dotnet test`. They need no microphone and no speech model.

## Where things are

| Project | Contents |
|---|---|
| `WindowParakeet.Core` | Text cleanup, speech, library, AI and exports. No Windows calls, except for unpacking models. |
| `WindowParakeet.Platform` | Keyboard hook, pasting, audio capture, decoding and PDF |
| `WindowParakeet.App` | The app: windows, tray icon, dictation pill, and the requests the interface can make (`Web`) |
| `WindowParakeet.Ui` | The interface, in React and Tailwind. Building the app builds it too. |
| `WindowParakeet.Cli` | The command line tool |

[CLAUDE.md](CLAUDE.md) has more about how the parts fit together. It is written for coding assistants, but people can use it too.

## Waiting for someone to build them

MacParakeet has these, and WindowParakeet does not yet. Open an issue before you start a large one, so that two people do not build the same thing.

- Live text while you dictate
- Pausing music while you dictate
- Compressing meeting recordings
- Importing a recording as a meeting, and splitting meetings
- Deleting old audio automatically
- Calendar reminders, and starting meetings automatically
- Prompt collections, and separate AI settings for each prompt
- Automatic updates
- More speech engines, which would add Chinese, Japanese and Korean

## Rules that do not bend

- Audio never leaves the PC, and there is no telemetry.
- The interface stays offline. It never receives an API key and never sends a file path.
- Never change or delete a person's original files.
- The app is dark, with the colours in `styles.css` and no purple. Coral only means recording or deleting.
- New code and packages must be compatible with the GPL-3.0. Do not copy from React Bits or Animate UI, and keep PDFsharp on 6.2.

## Pull requests

1. Make one change per pull request, and say what it does for the person using the app.
2. Add a test when you fix a bug in `Core`.
3. Run `dotnet test` and try the change in the app. Add a picture if it changes how something looks.

AI assistants are fine to use. You are responsible for understanding and testing what they write.

Your contribution is licensed under the GPL-3.0, like the rest of the project. Please follow the [code of conduct](CODE_OF_CONDUCT.md).

## Making a release

For maintainers:

1. Change `Version` in `Directory.Build.props` and merge it to `main`.
2. Push a tag with the same number, such as `v0.2.0`. GitHub tests, builds and uploads the installer to a draft release.
3. Download the installer from the draft, install it and try it. Then edit the notes and publish.

To build the installer yourself, install [Inno Setup](https://jrsoftware.org/isinfo.php) 6.7 and run `scripts\publish.ps1 -Installer`.
