# Среда разработки и целевая платформа

**Роль:** Владелец инструментов, платформы и baseline

**Читать когда:** первый запуск, версия редактора, платформы, профилирование

**Авторитет:** требования среды и рабочий стек

**Не является источником:** подтверждение конкретно установленной версии; игровая механика

## Подтверждённые выборы и рабочие defaults

- Windows 11 x64, клавиатура/мышь, офлайн. Standalone Player без лаунчера, аккаунта или сетевых сервисов.
- Домашний ПК владельца (сообщён 10.12.2026): Intel Core i7-13700KF; ASUS ROG STRIX Z690-E GAMING WIFI; 32 ГБ DDR5-6400 CL32 (2×16); Palit GeForce RTX 3080 GamingPro 10 ГБ. Не путать с чужой рабочей системой i5-2500/GTX 560 Ti. Производительность на других ПК не требование R0. Предварительно 1440p/60 FPS, проверять по RENDERING.
- Unity 6.7 LTS (официально выпущена в декабре 2026); URP, C#. Закрепить реальный установленный patch через ProjectSettings/ProjectVersion.txt, точные пакеты через Packages manifest/lock. Не выдумывать существующий patch или самостоятельно назначать версию C#/.NET поверх возможностей установленного Unity.
- Unity Input System, Unity Test Framework; AI Navigation, Cinemachine, Shader Graph при появлении необходимости. UI Toolkit/uGUI выбор реализации. Не устанавливать лишние пакеты заранее.
- Blender 5.2 LTS, Python/bpy, Git LFS для художественных бинарников по `.gitattributes`, Rider, Codex CLI/ACP и PowerShell. Для doc tooling Python 3.10+ stdlib. Unity C# использует инструменты редактора.
- Строить на реальном Windows редакторе либо другой подтверждённой среде с возможностью Windows build. Редактор может отсутствовать; Codex не вправе имитировать установку/активацию.

## Проверка перед bootstrap

Найти Unity Hub/редактор, версию, Windows build support и действующую лицензию, доступность Git/Python/PowerShell/Blender по необходимости, отсутствие чужого проекта и пользовательских изменений. Если Unity нет либо нужна ручная активация/скачивание, перечислить точные требуемые действия; не создавать фиктивный успешный build. Не вводить учётные данные и не устанавливать платное ПО без пользователя. Можно завершить доступные repo/docs действия, пометив игровой build BLOCKED.

### Среда R0 и R2-PREVIEW на ноутбуке

Windows 11 Pro x64, Unity Hub 4.0.4, Unity Editor **6000.7.1f1 (d6f3d73be958)**, Windows Standalone x64 Mono. Установка редактора подтверждена Unity CLI, версия проекта лежит в `ProjectSettings/ProjectVersion.txt`. Прямые пакеты включают URP 17.7.0, Input System 6.7.0, Test Framework 1.9.0 и Rider 3.1.2. Полное разрешение пакетов хранит `Packages/packages-lock.json`.

PowerShell 7.7.1, Python 3.15.3, Git 2.56.1.windows.2. Портативный Blender 5.2.5 LTS проверен запуском и применён для R2-PREVIEW. Целевой ПК указан выше.

### Локальные инструменты на рабочем ПК

- Blender 5.2.5 LTS находится в `%LOCALAPPDATA%\Programs\Blender\blender-5.2.5-windows-x64\blender.exe`.
- Unity CLI 1.4.0 находится в `%LOCALAPPDATA%\Programs\Unity CLI\unity.exe`. Проектные команды используют редактор Unity из Hub. [Команды проекта](DEVELOPMENT.md)

Официальные ориентиры (проверены при подготовке 24.12.2026; состояние версий меняется):
- Unity 6.7 LTS: https://unity.com/blog/unity-6.7-lts-is-now-available
- Unity releases: https://unity.com/releases/unity-6
- Blender LTS: https://www.blender.org/download/LTS/
- Unity archive: https://unity.com/releases/editor/archive
