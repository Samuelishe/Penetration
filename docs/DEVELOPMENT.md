# Разработка, bootstrap и поставка

**Роль:** Владелец рабочих процедур и реальной сборки

**Читать когда:** создание проекта, CLI, репозиторий, поставка

**Авторитет:** порядок bootstrap, build и границы операций

**Не является источником:** состояние фактической сборки, версии конкретных ассетов

## R0-BOOTSTRAP

1. Проверить AGENTS, PROJECT_STATE, INDEX, корень и Git. Сохранить существующие файлы и индекс. Remote создаётся по разрешению владельца.
2. Проверить редактор, Windows build support и доступ к лицензии по ENVIRONMENT. Создать Unity URP-проект штатным шаблоном. При переносе из временной папки проверить конфликты в `Assets`, `Packages` и `ProjectSettings`.
3. Закрепить `ProjectVersion.txt`, manifest и lock. Сохранить `ProvingGround` с камерой, светом и площадкой. Хранить Unity YAML и `.meta` в Git.
4. Запустить импорт, тест, Windows x64 build и визуальный smoke. Зафиксировать exit code, файлы Player и логи. Недоступную проверку отметить BLOCKED с причиной. Обновить PROJECT_STATE, FILE_INDEX, TEST_EXECUTION и WORK_LOG. Локальный checkpoint относится к принятому этапу.

### Локальные команды Unity

Команды выполняются из корня проекта в PowerShell 7.

```powershell
pwsh -NoProfile -File eng/unity.ps1 -Action Import
pwsh -NoProfile -File eng/unity.ps1 -Action EditMode
pwsh -NoProfile -File eng/unity.ps1 -Action Build
pwsh -NoProfile -File eng/smoke.ps1 -Player '<путь к Penetration.exe из вывода Build>'
```

Скрипт читает `ProjectSettings/ProjectVersion.txt` и ищет `Unity.exe` в стандартном каталоге Hub. Для другого каталога передать `-UnityEditor` либо задать `PENETRATION_UNITY_EDITOR`. По умолчанию два рабочих потока Jobs и таймаут 20 минут на вызов. Каждый запуск пишет `Editor.log` в отдельный каталог `out/<Action>/`. `EditMode` требует отчёт с пройденными тестами. `Build` проверяет `Penetration.exe`, `UnityPlayer.dll` и данные Player. Фактическая готовность маршрутов указана в TEST_EXECUTION.

Smoke открывает окно 840 × 480, сохраняет кадр и лог в `out/Smoke/` и проверяет завершение в пределах 45 секунд. Кадр требуется просмотреть.

### Rider

`pwsh -NoProfile -File eng/unity.ps1 -Action SyncRider` вызывает генератор Unity Rider Editor. В Rider открывать `Penetration.sln` с проектами Unity. Открытый при bootstrap `Penetration.slnx` локально обновлён из этого решения. `.sln`, `.slnx` и `.csproj` генерируются для рабочей копии. [Подключение Unity к Rider](https://www.jetbrains.com/help/rider/Unity.html)

## Git и поставка

В Git входят `.meta`, manifest и lock, ProjectSettings, код, документация и исходные ассеты. Кэши, локальные решения, результаты сборки и временные рендеры закрывает `.gitignore`.

В новой копии выполнить `git lfs install --local`. Для материализации указателей выполнить `git lfs pull`. Форматы определены в `.gitattributes` и ASSET_PIPELINE. При добавлении проверить `git lfs status` и указатели через `git lfs fsck --pointers` после фиксации. Перед подключением remote проверить LFS и квоту хостинга. В текущем репозитории remote отсутствует. Переписывание опубликованной истории согласуется отдельно. [Руководство Git LFS](https://github.com/git-lfs/git-lfs/blob/main/docs/man/git-lfs.adoc)

Поставка позже: standalone Windows x64, ZIP **всего нужного набора** Unity Player, не только exe, локальные сохранения через runtime path, THIRD_PARTY атрибуции. Проверить упаковку из чистого каталога, старт/выход. Изменение движка и пакетов — отдельный проверяемый checkpoint, не обновлять автоматически всякий раз при запуске.
