# Индекс фактических и плановых файлов

**Роль:** Короткая навигация к реализации

**Читать когда:** поиск места изменения, bootstrap, перемещение доменов

**Авторитет:** реально присутствующие пути и явно планируемые корни

**Не является источником:** контракты продукта, проверка наличия вне текущего checkout

## Есть в R0-DOCS

- `AGENTS.md`, `README.md`, `CODEX_START.md`, `.gitignore`, `.editorconfig`.
- `docs/INDEX.md`, `docs/PROJECT_STATE.md`, owner-документы по маршрутам, history/ledger и `docs/archive/README.md`.
- `eng/context-routes.json`, `eng/test-routes.json` — реестры точных маршрутов.
- `eng/context_plan.py`, `eng/doc_check.py` — простые offline-инструменты, stdlib.
- `docs/SOURCES.md` — внешние технические ориентиры, не исторические ТТХ.

## Есть в R0-BOOTSTRAP

- `Assets/Penetration/Scenes/ProvingGround.unity` — стартовый полигон. Его список сборки хранится в `ProjectSettings/EditorBuildSettings.asset`.
- `Assets/Penetration/Art/` — материалы полигона. `Assets/Penetration/Settings/` — профиль URP и связанные настройки.
- `Assets/Penetration/Scripts/ProvingGroundSmoke.cs` и `Assets/Penetration/Tests/EditMode/` — проверка Player и редакторский тест стартовой сцены.
- `ProjectSettings/ProjectVersion.txt`, `Packages/manifest.json` и `Packages/packages-lock.json` — версия Unity и пакеты.
- `eng/unity.ps1` и `eng/smoke.ps1` — локальные команды импорта, EditMode, сборки и проверки окна Player. Готовность маршрутов зафиксирована в TEST_EXECUTION.

## Есть в R2-PREVIEW

- [art-source/renault-ft/r2-preview](../art-source/renault-ft/r2-preview/README.md) — Blender, генератор Renault FT, FBX, материалы и скрипты проверки. `art-source/vehicle_modeling.py` — общие операции моделирования.
- `Assets/Penetration/Art/Vehicles/RenaultFT/` — импортированный FBX и девять материалов URP. `Assets/Penetration/Prefabs/Vehicles/RenaultFT.prefab` — префаб, экземпляр которого установлен на ProvingGround.
- `.gitattributes` — правила Git LFS для художественных бинарников. `.gitignore` — правила кэшей, сборок, временных рендеров и файлов IDE.

## План, не утверждение существования

| Область | Предполагаемый путь |
|---|---|
| Данные | Assets/Penetration/Data/ |
| UI и редакторские инструменты | Assets/Penetration/UI/, Editor/ |
| Внешние ассеты | отдельные папки по происхождению/Package Manager |
| Сборки, evidence | out/, TestResults/ (ignored) |

R0-BOOTSTRAP: заменить предполагаемые пути фактическими, не перечислять все .meta/texture файлы. Если индекс устарел, `git ls-files` и узкий `rg --files` по соответствующему корню. Не трогать генерируемые Unity кэши.
