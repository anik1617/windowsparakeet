# Security

## Report a problem

Please report security problems [privately on GitHub](https://github.com/anik1617/windowsparakeet/security/advisories/new), not in a public issue. Say which version you used and how to repeat the problem. Only the latest release gets fixes.

Especially important: audio or text leaving the PC without being asked, a transcript or web link that makes the app run something, and API keys that can be read by others.

## Check a download

Only download WindowParakeet from [this repository's releases](https://github.com/anik1617/windowsparakeet/releases). The installer is not signed yet, so Windows warns about it. GitHub builds it from the public source code and records proof of that, which you can check with the [GitHub command line tool](https://cli.github.com):

```powershell
gh attestation verify WindowParakeet-Setup.exe --repo anik1617/windowsparakeet
```

Each release also has a `.sha256` file. Compare it with the output of:

```powershell
Get-FileHash WindowParakeet-Setup.exe
```
