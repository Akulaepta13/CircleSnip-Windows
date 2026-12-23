<p align="center">
  <a href="https://github.com/Akulaepta13/CircleSnip-Windows/releases/download/v0.1.0-alpha.7/CircleSnip.mp4"><img src="docs/media/intro.gif" width="100%" alt="CircleSnip over a snowy fjord. A wave of light reveals the capture toolbar"></a>
</p>

<h3 align="center">Capture a frame, select its text or search what you see.</h3>

<p align="center">
  <a href="https://github.com/Akulaepta13/CircleSnip-Windows/releases/download/v0.1.0-alpha.7/CircleSnip-v0.1.0-alpha.7-win-x64.zip"><strong>Download Alpha 7 for Windows x64</strong></a>　·　
  <a href="https://github.com/Akulaepta13/CircleSnip-Windows/releases/download/v0.1.0-alpha.7/CircleSnip.mp4">Watch the demo · 21s · MP4</a>　·　
  <a href="https://github.com/Akulaepta13/CircleSnip-Windows/releases/tag/v0.1.0-alpha.7">Release notes</a>
</p>
<p align="center"><b>English</b>　/　<a href="README.ru.md">Русский</a></p>

Press **Win + Shift + S** to freeze the frame. Save a highlight, copy a subtitle or look up a mountain from a travel video. When the search panel opens, the video is visible in motion behind it.

<table>
  <tr>
    <td width="50%"><img src="docs/media/text.gif" width="100%" alt="Selecting the words Northern lights in a screenshot"></td>
    <td width="50%"><img src="docs/media/lens.gif" width="100%" alt="Drawing around a peak to open Google Lens beside it"></td>
  </tr>
  <tr>
    <td valign="top"><b>Start on a word</b><br>Right-drag across a line. Copy the text, translate it or send it to Google Search.</td>
    <td valign="top"><b>Frame an object</b><br>Right-drag from the background. Releasing the button immediately sends the crop to Google Lens.</td>
  </tr>
</table>

The demo uses scripted gestures on an illustrated backdrop. The overlay, Windows OCR and live Google results were recorded in the running alpha.

## Get started

1. Extract **the entire ZIP** to a folder you control and run `CircleSnip.exe`. The portable build is unsigned. Alpha 7 has a **Russian interface**.
2. Press **Esc** to step back or hide the overlay. The shortcut listener stays active without a tray icon. Open settings with the sliders button and choose **Выйти из CircleSnip** to quit.
3. To start at sign-in, enable **Интерфейс → Запуск**. Use **Клавиши** to change shortcuts if they conflict with Snipping Tool or PowerToys.

Windows 10/11 x64 with .NET Framework 4.8. Web search needs Microsoft Edge WebView2 Runtime. Install the relevant Windows OCR languages for text selection. Russian and English were tested.

> [!IMPORTANT]
> **Before using right-click on sensitive content**, open **Приватность → Отключить Google до выхода из CircleSnip** to disable Google for the session. OCR can miss a word and trigger an image search. A single right-click can include neighboring pixels. The monitor-and-magnifier button sends the entire active display.

## Shortcuts

| Gesture | Action |
| --- | --- |
| **Win + Shift + S** or **PrtSc** | Open the toolbar. Left-drag to copy and save a screenshot. |
| **Shift + left-drag** | Edit before copying. Annotate, crop or brush a blur over an area. |
| **Win + Shift + T** | Select text or read a QR code locally. |
| **Alt + right-drag** | Force an image search even over text. |
| **Ctrl + right-drag** | Adjust the region before sending it to Lens. |
| **Type**, then **Enter** | Open Google results inside CircleSnip. |
| **Win + Shift + R** | Select a recording region. Press again to stop. |

Click the thumbnail to edit a capture or drag it into another app. For sensitive content, check solid masks manually. Blur can leave letters readable. Editing a copy does not clear the original from Windows clipboard history.

**Recording** needs a separate FFmpeg build with libx264. Install with `winget install Gyan.FFmpeg` or place it in `%ProgramFiles%\FFmpeg\bin`. Choose 30 or 60 fps. Recordings are silent H.264 MP4s saved to Videos → CircleSnip by default.

## What leaves the device?

Capture, editing, text recognition and QR decoding run locally. By default, typing the first character loads the Google homepage. The typed query is sent on submission. Screen translation sends recognized text. Lens sends a PNG. You can exclude apps under **Приватность**. Search cookies and preferences live in `%LOCALAPPDATA%\Krusofiya\CircleSnip`.

## Build and test

Run from the repository root in Windows PowerShell on x64 Windows. The build uses the system C# compiler and verifies both NuGet packages against pinned SHA-256 hashes.

```powershell
.\build.ps1 -Alpha7
.\bin-alpha7\CircleSnip.exe
```

Use `-Alpha7 -Test` in an interactive Windows session to run component checks. Use `-Alpha7 -Lab` to compile additional benchmarks. The lab programs can move the pointer, capture the display and contact Google. Run them only in a clean test session.

[Roadmap](PLAN.md) · [Performance notes (RU)](docs/ALPHA7.md) · [Report a problem](https://github.com/Akulaepta13/CircleSnip-Windows/issues)

## License

[MIT](LICENSE) for the code. [Separate brand terms](BRAND.md) cover the Krusofiya dove. Microsoft WebView2 and [ZXing.Net](docs/ZXing-LICENSE.txt) retain their own licenses. CircleSnip is independent of Google and Microsoft.
