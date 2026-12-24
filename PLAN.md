# Krusofiya ScreenPick · Roadmap / План

## 1.0.5

- [x] Move the project to Krusofiya-ScreenPick and keep the legacy update channel / Перенос репозитория с сохранением канала обновлений для 1.0.4
- [x] Fetch releases by repository and asset ID / Проверка версии и загрузка установщика по числовым идентификаторам GitHub

## 1.0.4

- [x] Register the downloaded installer on an STA worker / Регистрация установщика в Windows в выделенном потоке STA
- [x] Exercise the real download from an MTA caller / Проверка загрузки из фонового потока через `UpdatesTest --download`

## 1.0.3

- [x] Focus search when opening from a text field / Фокус поиска при вызове Win+Shift+S из поля ввода
- [x] Test typing during startup and returning to the draft with Esc / Проверка ввода во время запуска и возврата в черновик по Esc (`SearchFocusTest`)

## 1.0.2

- [x] Daily release check with opt-out and a settings indicator / Ежедневная проверка GitHub, выключатель и индикатор в настройках
- [x] Manual check, skip a version and install on request / Ручная проверка, пропуск версии и установка по нажатию
- [x] Verify package and wait for Setup before exiting, with recording and editing guards / Проверка пакета, ожидание готовности установщика и защита текущей работы

## 1.0.1

- [x] Redesigned light and dark lessons, progress and keyboard replay / Обновлённые светлая и тёмная темы обучения, индикатор прогресса и повтор с клавиатуры
- [x] Animated walkthroughs in both READMEs and a separate 1080p60 video / Анимации в обоих README и отдельное видео 1080p60
- [x] Seven animated lessons with replay and offline practice / Семь уроков с анимациями, повтором и локальной тренировкой
- [x] One-click shortcuts and startup, optional Windows association / Клавиши и автозапуск одной кнопкой. Отдельное системное назначение MS-SCREENCLIP через параметры Windows
- [x] Keep the first frame through window activation / Сохранение первого кадра до отрисовки активного окна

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

- [ ] Confirm on more hardware / Повторить проверку первого кадра на других ПК. 23.12.2026 на одном экране 1920×1080, 125% контрольные пиксели показали вспышку при первой попытке до отключения системного перехода окна. После изменения в пяти холодных вызовах без нагрузки и одном с Direct3D вспышек не обнаружено. Нагрузочная серия прервана при 87 °C. Проверка через `Startup.exe <label> <path-to-exe> handoff idle 5` в интерактивном сеансе с запущенной утилитой.
- [ ] Moving the panel between physical displays with different DPI / Перенос панели между мониторами с разным масштабом
- [ ] HDR, multiple screens and clear errors on unavailable capture / HDR, несколько экранов и сообщение при недоступном захвате
- [ ] Clipboard history in a fresh profile / Поведение Win+V в чистом профиле
- [ ] Fullscreen gameplay including focus return after Esc / Полноэкранная игра и возврат фокуса после Esc
- [ ] Keyboard navigation with Windows high contrast enabled / Навигация с клавиатуры при высокой контрастности Windows
- [ ] First Google scroll across result types and refresh rates / Первая прокрутка разных выдач при разных частотах дисплея
- [ ] Cold sign-in and long sessions on real hardware / Холодный вход в Windows и длительная работа на разных ПК

If you report an issue, include the Windows version, scaling, display refresh rate and steps to reproduce. Remove personal details from screenshots and recordings.

В сообщении об ошибке укажи версию Windows, масштаб, частоту экрана и шаги воспроизведения. Удали личные данные со скриншотов и записей.
