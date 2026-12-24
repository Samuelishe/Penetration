# Индекс и маршруты RAG

**Роль:** Точка навигации; точные пути и триггеры

**Читать когда:** каждая задача после PROJECT_STATE

**Авторитет:** выбор owner-документов и именованных маршрутов

**Не является источником:** значения игровых параметров; снимок исходников

Базовое чтение: `AGENTS.md → docs/PROJECT_STATE.md → docs/INDEX.md`. Затем **один релевантный маршрут**, а не все документы подряд. `eng/context-routes.json` — машиночитаемый список. Маршруты и порядок в JSON должны соответствовать этому индексу.

| Маршрут | Когда | Owner-документы (после базовых) |
|---|---|---|
| bootstrap | новый проект, Unity/сборка | PROJECT_VISION, ARCHITECTURE, ENVIRONMENT, CODING_GUIDELINES, DEVELOPMENT, VERSIONING, TEST_EXECUTION, THIRD_PARTY |
| physics | движение, подвеска, коллизии, опрокидывание | ARCHITECTURE, TANK_DATA, VEHICLE_PHYSICS, TEST_EXECUTION |
| tank-data | конфигурация/вариант/модули/боеприпасы | TANK_DATA, COMBAT, ASSET_PIPELINE, THIRD_PARTY |
| combat | урон, HP, орудия, выстрел, боекомплект | COMBAT, TANK_DATA, UX_CONTRACT, VISIBILITY, TEST_EXECUTION |
| ai | навигация, прицел, поведение, сложность | AI, VISIBILITY, BATTLE, VEHICLE_PHYSICS, TEST_EXECUTION |
| battle | 5×5, захват, итог, наблюдение, возрождение | BATTLE, COMBAT, VISIBILITY, PROGRESSION, UX_CONTRACT |
| progression | ангар, исследования и валюты, сохранения | PROGRESSION, TANK_DATA, UX_CONTRACT, ARCHITECTURE |
| assets | модель, импорт, коллизии, текстуры, происхождение | ASSET_PIPELINE, TANK_DATA, RENDERING, THIRD_PARTY |
| ui | камера, HUD, меню, ангар, доступность | UX_CONTRACT, UI_DESIGN, COMBAT, PROGRESSION |
| rendering | URP, материалы, освещение, LOD, FPS | RENDERING, ASSET_PIPELINE, ENVIRONMENT, TEST_EXECUTION |
| release | версия, пакет, smoke, сборка | ENVIRONMENT, VERSIONING, DEVELOPMENT, TEST_EXECUTION, THIRD_PARTY |
| docs | документация, индексы, журнал | DOCUMENTATION_GOVERNANCE, FILE_INDEX, VERSIONING, TEST_EXECUTION |
| architecture | границы кода, рефакторинг | ARCHITECTURE, CODING_GUIDELINES, DEVELOPMENT, TEST_EXECUTION |

Имена в столбце — файлы `docs/<NAME>.md`. Полный порядок/бюджеты — JSON. При пересечении задач дочитай нужный owner отдельно; не запускай все маршруты. `docs/FILE_INDEX.md` нужен для локализации реализации, а не для определения контракта.

Справочно: `ROADMAP.md` — границы этапов (читать целевую секцию), `DECISIONS_LOG.md` — история решений, `KNOWN_PROBLEMS.md` — проверенные проблемы/риски, `TECH_DEBT.md` — сознательно принятый долг, `WORK_LOG.md` — компактный журнал, `archive/README.md` — история.

Новый домен добавляй только когда реально появился отдельный контракт. Обнови таблицу и JSON вместе.
