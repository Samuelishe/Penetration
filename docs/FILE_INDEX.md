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

- `Assets/Penetration/Scenes/ProvingGround.unity` — стартовый полигон. Его список сборки хранится в
  `ProjectSettings/EditorBuildSettings.asset`.
- `Assets/Penetration/Art/` — материалы полигона. `Assets/Penetration/Settings/` — профиль URP и связанные настройки.
- `Assets/Penetration/Scripts/ProvingGroundSmoke.cs` и `Assets/Penetration/Tests/EditMode/` — проверка Player и
  редакторский тест стартовой сцены.
- `ProjectSettings/ProjectVersion.txt`, `Packages/manifest.json` и `Packages/packages-lock.json` — версия Unity и
  пакеты.
- `eng/unity.ps1` и `eng/smoke.ps1` — локальные команды импорта, EditMode, сборки и проверки окна Player. Готовность
  маршрутов зафиксирована в TEST_EXECUTION.

## Есть в R2-PREVIEW

- [art-source/renault-ft/r2-preview](../art-source/renault-ft/r2-preview/README.md) — Blender, генератор Renault FT,
  FBX, материалы и скрипты проверки. `art-source/vehicle_modeling.py` — общие операции моделирования.
- `Assets/Penetration/Art/Vehicles/RenaultFT/` — импортированный FBX и девять материалов URP.
  `Assets/Penetration/Prefabs/Vehicles/RenaultFT.prefab` — префаб, экземпляр которого установлен на ProvingGround.
- `.gitattributes` — правила Git LFS для художественных бинарников. `.gitignore` — правила кэшей, сборок, временных
  рендеров и файлов IDE.

## Есть в R1

- `Assets/Penetration/Scripts/Vehicle/` — команда гусениц, профиль SI, решатель, водитель, орбитальная камера, окружение
  и Player smoke.
- `Assets/Penetration/Data/RenaultFTPhysics.asset` — физическая конфигурация Renault FT.
- `Assets/Penetration/Art/ProvingGround/` — контрольные участки, `Assets/Penetration/Art/Countryside/` — игровой
  ландшафт и FBX, `Assets/Penetration/Prefabs/Environment/` — библиотека окружения.
- `Assets/Penetration/Editor/CountrysideAuthoring.cs` собирает библиотеку и местность в
  Unity. [Исходники сельского окружения](../art-source/proving-ground/README.md)
- `Assets/Penetration/Tests/PlayMode/`, `eng/r1-smoke.ps1`, `Penetration.slnx` — испытания, Windows smoke и решение
  Rider.

## Навигация и просмотр брони

- `Assets/Penetration/Scenes/MainMenu.unity` — вход в игру и настройки. `Assets/Penetration/Scenes/ArmorViewer.unity`
  — отдельная сцена просмотра брони и её каталог машин.
- `Assets/Penetration/Scripts/Vehicle/ArmorViewer.cs` — управление просмотром. `Assets/Penetration/Scripts/Vehicle/Combat/ArmorRaster.cs`
  — проекция боевой геометрии и послойный расчёт исхода.

## План дальнейшей структуры

| Область          | Предполагаемый путь                              |
|------------------|--------------------------------------------------|
| Внешние ассеты   | отдельные папки по происхождению/Package Manager |
| Сборки, evidence | out/, TestResults/ (ignored)                     |

R0-BOOTSTRAP: заменить предполагаемые пути фактическими, не перечислять все .meta/texture файлы. Если индекс устарел,
`git ls-files` и узкий `rg --files` по соответствующему корню. Не трогать генерируемые Unity кэши.

## Есть в R2

- `Assets/Penetration/Scripts/Vehicle/RenaultFTVisuals.cs` — замкнутые ленты траков, катки, подвеска и материалы Renault
  FT. `ProvingGroundGraphics.cs` — локальные настройки Windows Player.
- `Assets/Penetration/Editor/RenaultFTAuthoring.cs` — обновление префаба, составные физические оболочки и импорт PBR.
  `art-source/renault-ft/r2-preview/textures.py` — собственные карты окраски и металла.
- `Assets/Penetration/Tests/PlayMode/R1PhysicsTests.cs` — исходные регрессии R1 и новые проверки R2.
  `eng/r1-smoke.ps1 -R2` — нативный ввод, экранные режимы, сравнение при движении и замер. `WorldCourseLabels.cs` и
  `Art/ProvingGround/Resources/WorldSignText.shader` отвечают за надписи с учётом глубины.
- [R2_ACCEPTANCE](R2_ACCEPTANCE.md) — соответствие между входными кадрами владельца, исправлениями и доказательствами.

## Есть в R3

- `Assets/Penetration/Scripts/Vehicle/Combat/` — установки, команды, конфигурации, HP, боевые зоны, снаряды, ремонт и
  эффекты.
- `Assets/Penetration/Data/{SA18,RenaultFTCombat}.asset`, `Editor/CombatRangeAuthoring.cs` — игровые параметры и
  авторинг мишеней на существующей сцене.
- `Assets/Penetration/Scripts/Vehicle/CombatHud.cs`, `Assets/Penetration/UI/Resources/` — интерфейс боя и оптики.
  `FireInterlock.cs` — управление ЛКМ после возврата фокуса.
- `CombatRulesTests.cs`, `SA18AccuracyTests.cs`, `R3CombatTests.cs`, `eng/native-player.ps1`, `eng/r3-smoke.ps1` —
  правила, интеграция и нативный прогон.
- [Ведомость приёмки R3](R3_ACCEPTANCE.md).
- `ImpactSurfaces.cs`, `ImpactDecals.cs`, `ImpactMark.shader`, `R3ImpactReview.cs`, `eng/r3-impact-review.ps1` —
  привязка следов к отображаемым деталям и визуальный прогон.

## Есть в R4

- `art-source/duel-hamlet/model.py`, `Assets/Penetration/Editor/HamletPrefabs.cs`,
  `Assets/Penetration/Prefabs/Environment/Hamlet/` — генератор сельского набора, материалы, префабы и физические части
  амбара.

- `Assets/Penetration/Scenes/Duel.unity`, `Assets/Penetration/Editor/DuelAuthoring.cs`,
  `Assets/Penetration/Art/Countryside/Terrain/DuelTerrain.asset` — карта боя, воспроизводимый авторинг и рельеф в LFS.
- `Assets/Penetration/Scripts/Vehicle/DuelMatch.cs`, `BattleVision.cs` — цикл боя 1×1 и снимки засвета.
- `DuelTactics.cs`, `DuelNavigation.cs`, `DuelBot.cs`, `DuelGunner.cs`, `BotBehaviorProfile.cs` и
  `Assets/Penetration/Data/RenaultFTDuelBot.asset` — тактика, маршрутизация, управление, стрельба и настройка сложности.
- `R4DuelTests.cs`, `DuelPlayerSmoke.cs`, `eng/r4-smoke.ps1` — проверка физического боя и Windows
  Player. [Ведомость R4](R4_ACCEPTANCE.md)
