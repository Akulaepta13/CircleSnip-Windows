# Krusofiya ScreenPick

Capture a highlight, copy subtitles or look up an object without leaving the video.

**[↓ Install for Windows x64](https://github.com/Akulaepta13/CircleSnip-Windows/releases/download/v1.0.2/Krusofiya-ScreenPick-1.0.2-x64-Setup.exe)**　·　[Portable ZIP](https://github.com/Akulaepta13/CircleSnip-Windows/releases/download/v1.0.2/Krusofiya-ScreenPick-1.0.2-x64-Portable.zip)　·　[What’s new in 1.0.2](https://github.com/Akulaepta13/CircleSnip-Windows/releases/tag/v1.0.2)　·　[Русский](README.ru.md)

[![Win + Shift + S brings up ScreenPick as waves of light trace the screen edges](docs/media/edge.webp)](https://github.com/Akulaepta13/CircleSnip-Windows/releases/download/v1.0.2/ScreenPick.mp4)

**[Watch all seven lessons · 1080p60 · 39 s](https://github.com/Akulaepta13/CircleSnip-Windows/releases/download/v1.0.2/ScreenPick.mp4)**　·　[Search, translation and screen recording](docs/DEMO.md)

## Your first screenshot

1. Run **Setup** and click **Install**. No admin rights needed. The app interface is in Russian.
2. Try the gestures on the sample photo. Choose **Использовать ScreenPick по умолчанию** to enable Snipping Tool shortcuts and start ScreenPick at sign-in.
3. Press **Win + Shift + S** or **PrtSc**. Drag with the left mouse button, then press **Ctrl + V** to paste your screenshot.

| Capture a region | Point and blur |
| --- | --- |
| ![The selected mountain peak shrinks into a thumbnail](docs/media/capture.webp) | ![An arrow points to the summit and a brush blurs the caption](docs/media/edit.webp) |
| Click the thumbnail to edit your screenshot. | Hold **Shift** as you drag to open the editor right away. |
| **Copy subtitles** | **Search by image** |
| ![Selecting and copying the words Northern lights](docs/media/copy.webp) | ![Practice selection of a mountain for Lens](docs/media/lens.webp) |
| Right-drag from a word or press **Win + Shift + T** to select text. | Right-drag from the background. Releasing the button sends the selection to **Google Lens**. |

The lessons simulate search results offline. To disable Google search and translation in the app, check **Работать без Google** on first launch.

<details>
<summary>Updates, Windows defaults and restoring Snipping Tool</summary>

**Upgrading from a version older than 1.0.2?** Save your edits and finish recording. Open **ScreenPick Settings** from Start, select **Выйти из ScreenPick** to quit, then run the new installer.

**Starting with 1.0.2**, installed copies check GitHub daily. When a dot appears on the settings icon, select **Обновить и перезапустить** to download, install and restart. Turn off background checks under **Обновления**. Portable users can download a new ZIP.

To handle capture requests from other apps, open **ScreenPick Settings → Клавиши → Выбрать в Windows** after installation and choose ScreenPick for `MS-SCREENCLIP`. This is optional. The keyboard shortcuts work independently.

To go back to Snipping Tool, turn off its shortcuts in ScreenPick. If you changed the `MS-SCREENCLIP` handler, restore Snipping Tool in Windows Settings before uninstalling.

</details>

Windows 10 (1809+) or 11 x64 · .NET Framework 4.8 · Russian UI. Google needs WebView2. Silent MP4 recording needs [FFmpeg](GUIDE.ru.md#как-записать-сам-screenpick). The build is unsigned. Windows may show a warning. [SHA-256](https://github.com/Akulaepta13/CircleSnip-Windows/releases/download/v1.0.2/SHA256SUMS.txt)

[Guide in Russian](GUIDE.ru.md) · [Build & test](docs/BUILD.md) · [Roadmap](PLAN.md) · [Issues](https://github.com/Akulaepta13/CircleSnip-Windows/issues) · [MIT](LICENSE) · [Brand terms](BRAND.md)
