# QuietMix

**Автоматический микшер громкости для Windows.**  
Ограничивает громкость приложений или приглушает выбранные источники, пока ты говоришь. Общую громкость Windows не меняет.

[Скачать для Windows](https://github.com/Emoculture/QuietMix/releases/latest) · [English](#english)


### Что нового в 1.0.2

- Интерфейс Liquid Glass в светлой и чёрной темах, аккуратные ползунки, контрастные переключатели и выезжающие меню микрофона и профиля.
- Русский и английский для основного интерфейса, настроек и трея. Классический запасной интерфейс остаётся на русском.
- «Ещё → Обновления»: версия, список изменений, ручная проверка и отключаемая автопроверка. Установка только по нажатию.
- Крестик завершает работу, «В трей» оставляет микшер включённым. При аварийном завершении отдельный помощник пытается восстановить только громкость, которую менял QuietMix.

[Все изменения →](https://github.com/Emoculture/QuietMix/releases/tag/v1.0.2)


| Система | Формат | Интерфейс |
| --- | --- | --- |
| Windows 11 x64 | Portable ZIP, без установки | Русский |

## Что умеет

### Авто-лимит

Выстави общий предел или отдельный для каждого приложения. QuietMix показывает приложения с активным аудиопотоком, не поднимает громкость тихих источников и не использует микрофон в этом режиме. Значок щита исключает приложение, молния включает дополнительную защиту от всплесков только для выбранного источника.

На скриншотах текущая сборка из репозитория с плавным раскрытием панели «Ещё».

![Авто-лимит: пределы приложений, исключения и защита от всплесков](docs/auto-limit.png)

### Приглушение по голосу

Выбери микрофон, приложения и силу приглушения. Когда речь заканчивается, QuietMix плавно возвращает исходную громкость. Есть автопорог, профили, управление из трея и сочетание Ctrl+Alt+F9 по умолчанию.

![Режим «По голосу»: микрофон, профили и источники](docs/voice-ducking.png)

![Чёрная тема с раскрытой панелью настроек](docs/black-theme.png)

### Тест микрофона

За 12 секунд показывает, когда QuietMix распознал бы речь, насколько приглушил бы звук и когда его вернул бы. Реальную громкость тест не меняет, голос не записывает. Если приглушение уже работает, сначала поставь его на паузу.

![Тест микрофона: уровень сигнала и расчёт приглушения без изменения звука](docs/mic-test.png)

## Быстрый старт

1. Скачай **QuietMix-Windows-x64.zip** из раздела Releases и распакуй.
2. Запусти **QuietMix.exe**. Установщик и права администратора не нужны.
3. Выбери «Авто-лимит» или «По голосу», настрой нужные приложения и включи режим.

Сборка не подписана. Windows может показать предупреждение. Сверяй SHA-256 с файлом из того же релиза. Для современного интерфейса нужен Microsoft Edge WebView2 Runtime; при проблемах можно запустить классический интерфейс через QuietMix.exe --classic.

> Лимит задаёт процент громкости приложения, а не акустические дБ. Всплески обрабатываются после обнаружения: самый короткий первый пик может пройти. Браузеры управляются целиком, не по вкладкам.

Скриншоты показывают работу на тестовых источниках; часть сделана до обновления дизайна 1.0.2.

---

## English

**Automatic per-app volume control for Windows.** Set volume caps or duck selected apps when you speak. The Windows master volume stays untouched.

[Download for Windows](https://github.com/Emoculture/QuietMix/releases/latest) · [Русский](#quietmix)

**New in 1.0.2:** Liquid Glass in light and black, animated device and profile menus, clearer controls, and a bilingual Windows interface. Check stable updates and read notes in **More → Updates**. Closing exits the mixer; a small recovery helper can restore volumes QuietMix changed after a sudden exit. [Full release notes](https://github.com/Emoculture/QuietMix/releases/tag/v1.0.2).


- **Auto-limit.** Set a global cap and per-app overrides without raising quiet sources or using the microphone. Exclude apps with the shield; enable reactive spike protection only where you need it. [Screenshot](docs/auto-limit.png)
- **Voice ducking.** Choose a microphone, apps and attenuation. Volume returns after you stop speaking. Includes automatic threshold calibration, profiles, tray controls and a default Ctrl+Alt+F9 shortcut. [Screenshot](docs/voice-ducking.png)
- **Microphone check.** A 12-second dry run shows speech detection and the volume the app would apply and restore. It does not record your voice or change real playback volume. Pause active ducking before testing. [Screenshot](docs/mic-test.png)

**Quick start:** Download **QuietMix-Windows-x64.zip**, extract it, then run **QuietMix.exe**. Tested on Windows 11 x64. No installer or administrator privileges needed. The modern interface supports Russian and English. Screenshots include earlier versions.

The build is unsigned. Windows may show a warning; verify SHA-256 against the checksum file in the release. The modern UI uses Microsoft Edge WebView2 Runtime; QuietMix.exe --classic opens the fallback interface.

**Limits:** Volume caps are Windows app slider percentages, not acoustic levels. Reactive spike protection can miss the initial transient. Browser tabs are grouped by app.

### Build and third-party notices

See [build instructions](BUILD.md) and [third-party notices](third-party/).