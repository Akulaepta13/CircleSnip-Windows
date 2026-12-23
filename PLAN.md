# Krusofiya ScreenPick · Roadmap / План

## 1.0

- [x] Krusofiya ScreenPick with continued access to the CircleSnip profile / Новое имя и совместимость с профилем CircleSnip
- [x] Per-user installer, Start menu settings and removal / Установщик на текущего пользователя, настройки в «Пуске» и удаление
- [x] Offline practice scene, trial and login startup / Учебный кадр без сети, пробный режим и автозапуск
- [x] Persistent offline option and Windows recording fallback / Постоянный режим без Google и передача клавиши записи Windows без FFmpeg
- [x] Smaller bilingual README and separate demos / Короткие README на двух языках, демо на отдельной странице
- [ ] Trusted Windows code signing / Доверенная подпись Windows

## Alpha 7

- [x] Screen and region capture, thumbnail, editor and brush blur / Снимки, миниатюра, редактор и размытие кистью
- [x] Local Windows OCR, QR decoding and keyboard selection / Локальные OCR и QR, выделение с клавиатуры
- [x] Google Search, Lens and screen translation / Поиск, Google Объектив и перевод экрана
- [x] Local-only session and per-app exclusions / Локальный режим и исключения для приложений
- [x] Silent H.264 recording with external FFmpeg / Запись H.264 без звука через внешний FFmpeg
- [x] Animated toolbar and edge, configurable shortcuts and optional startup / Анимации панели и кромки, настраиваемые клавиши и автозапуск
- [x] [Measurements / Замеры](docs/ALPHA7.md) · [MIT](LICENSE) · [Brand / Бренд](BRAND.md)

## Still to test / Осталось проверить

These are open test cases. The Direct3D load tests used a synthetic scene on one display.

Тесты Direct3D проводились на синтетической сцене с одним монитором. Следующие сценарии пока остаются открытыми.

- [ ] Check occasional flash during handoff from the first frame to WPF / Проверить редкую вспышку при передаче первого кадра в WPF. В пяти запусках `Startup.exe` с параметрами `visual idle` 23.12.2026 контрольные пиксели менялись после появления панели в одном холодном запуске. В остальных четырёх и пяти повторных вызовах вспышка не обнаружена.
- [ ] Moving the panel between physical displays with different DPI / Перенос панели между мониторами с разным масштабом
- [ ] HDR, multiple screens and clear errors on unavailable capture / HDR, несколько экранов и сообщение при недоступном захвате
- [ ] Clipboard history in a fresh profile / Поведение Win+V в чистом профиле
- [ ] Fullscreen gameplay including focus return after Esc / Полноэкранная игра и возврат фокуса после Esc
- [ ] Keyboard navigation with Windows high contrast enabled / Навигация с клавиатуры при высокой контрастности Windows
- [ ] First Google scroll across result types and refresh rates / Первая прокрутка разных выдач при разных частотах дисплея
- [ ] Cold sign-in and long sessions on real hardware / Холодный вход в Windows и длительная работа на разных ПК

If you report an issue, include the Windows version, scaling, display refresh rate and steps to reproduce. Remove personal details from screenshots and recordings.

В сообщении об ошибке укажи версию Windows, масштаб, частоту экрана и шаги воспроизведения. Удали личные данные со скриншотов и записей.
