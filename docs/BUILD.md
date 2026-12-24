# Building Krusofiya ScreenPick

Use Windows PowerShell on Windows x64 with .NET Framework 4.8. Run from the repository root.

```powershell
.\build.ps1
.\bin\ScreenPick.exe
```

The build uses the system C# compiler and Windows metadata. It verifies the SHA-256 of Microsoft.Web.WebView2 1.0.4402.50 and ZXing.Net 0.16.11. Their notices ship alongside the executable. See [MIT](../LICENSE) and [brand terms](../BRAND.md).

## Recording

Install FFmpeg with libx264 separately using `winget install Gyan.FFmpeg` or place it under `%ProgramFiles%\FFmpeg\bin`. Restart the app after installation. The default output is Videos → ScreenPick. Choose 30 or 60 fps. Actual frame rate varies with load.

## Setup and verification

Compile [installer.iss](../installer.iss) with Inno Setup 6.7.3 after building the app. The [release workflow](../.github/workflows/release.yml) verifies the compiler package, builds Setup, tests per-user installation and removal, creates a ZIP and checks the published assets.

- `.\build.ps1 -Test` runs component checks. Use an interactive Windows account with FFmpeg and Russian and English OCR installed.
- `.\build.ps1 -Lab` builds integration programs. `out\FirstRun.exe` uses isolated settings and activation events. Leave login startup unchecked. `out\PreferencesTest.exe` exercises preferences. Other lab programs can move the pointer, change the clipboard, capture the display or contact Google. Use a dedicated test session.
- With one idle instance running, Snipping Tool shortcuts enabled and an English or Russian keyboard, run `out\SearchFocusTest.exe "C:\path\to\ScreenPick.exe" 50 150 800`. It opens a scratch draft, presses Win+Shift+S and types at each delay in milliseconds. It checks the exact query, the unchanged draft and focus after Esc. Allow six seconds of idle time before the first trial for a cold start. The test never presses Enter.
- `.\tests\SetupTest.ps1` temporarily installs the build in a unique directory under out, verifies files, protocol registration and Start shortcuts, then runs the uninstaller. Use an account without ScreenPick installed.
- See the [Russian guide](../GUIDE.ru.md) for additional checks and [Alpha 7 results](ALPHA7.md) for historical timings.

## Update checks

Installed copies from 1.0.5 check the latest stable release of [Akulaepta13/Krusofiya-ScreenPick](https://github.com/Akulaepta13/Krusofiya-ScreenPick) by GitHub repository ID `1508581719` and download the matching installer by asset ID. Only the HTTPS redirect to GitHub's release asset host is allowed.

Keep `Akulaepta13/CircleSnip-Windows` and its 1.0.5 installer available. The 1.0.4 client requests that exact name and rejects repository redirects. After installing 1.0.5 it uses the main channel. Preserve the original tag and installer bytes on both channels. Never rebuild the migration package for the old address.

The resident starts a short-lived check after 90 seconds without a ScreenPick session. The success interval is 24 hours. Failed checks retry at most hourly while running. The local cache stores a version, never a trusted download URL or digest. Installation requires a click. Portable builds check manually and link to the release.

Keep the assembly, Inno Setup and tag versions aligned. The installer must be named `Krusofiya-ScreenPick-X.Y.Z-x64-Setup.exe`. The client requires GitHub’s SHA-256 digest and file size and checks the executable’s numeric version. Both metadata and the download depend on trust in the GitHub repository. There is no independent publisher signature. Forks should change the repository name and numeric ID, installer identity and Windows registration before enabling updates.

Run `out\UpdatesTest.exe` after `.\build.ps1 -Test` for offline checks. Before tagging, run `out\UpdatesTest.exe --download` to test a real stable package in a temporary folder without executing it. The test calls the same download method as Settings from an MTA thread. Attachment Services must run in its own STA. The release workflow tests the installer’s readiness signal and background restart in a disposable Windows account.

## Privacy

The GitHub release check sends the application version in the User-Agent header. It can be turned off independently of Google features. Windows OCR, QR and editing work locally. Search loads the Google homepage on the first typed character by default. The query is sent on submit. Translation sends recognized text. Lens sends a PNG. A missed word can trigger an image search. The monitor button sends the entire display. You can disable Google persistently or exclude individual applications. Settings and WebView2 data continue to use `%LOCALAPPDATA%\Krusofiya\CircleSnip` for compatibility. Uninstalling keeps this data, screenshots and videos.
