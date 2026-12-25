# Разработка, bootstrap и поставка

**Роль:** Владелец рабочих процедур и реальной сборки

**Читать когда:** создание проекта, CLI, репозиторий, поставка

**Авторитет:** порядок bootstrap, build и границы операций

**Не является источником:** состояние фактической сборки, версии конкретных ассетов

## R0-BOOTSTRAP

1. Проверить AGENTS, PROJECT_STATE, INDEX и Git. Сохранить файлы и индекс владельца. Remote создаётся по разрешению.
2. Проверить Unity, Windows build support и лицензию по ENVIRONMENT. Создать URP-проект из штатного шаблона и проверить конфликты при переносе `Assets`, `Packages` и `ProjectSettings`.
3. Закрепить `ProjectVersion.txt`, manifest и lock, сохранить ProvingGround и добавить Unity YAML и `.meta` в Git.
4. Выполнить импорт, тесты, сборку x64 и оконный smoke. Сохранить выходные файлы и коды, обновить PROJECT_STATE, FILE_INDEX, TEST_EXECUTION и WORK_LOG. Недоступные проверки отметить BLOCKED с причиной.

### Локальные команды Unity

Команды выполняются из корня проекта в PowerShell 7.

```powershell
pwsh -NoProfile -File eng/unity.ps1 -Action Import
pwsh -NoProfile -File eng/unity.ps1 -Action EditMode
pwsh -NoProfile -File eng/unity.ps1 -Action Build
pwsh -NoProfile -File eng/smoke.ps1 -Player '<путь к Penetration.exe из вывода Build>'
```

Скрипт ищет редактор версии из `ProjectVersion.txt` в каталоге Hub. Для другого пути передать `-UnityEditor` или `PENETRATION_UNITY_EDITOR`. По умолчанию два потока Jobs и таймаут 20 минут. Логи и отчёты пишутся в `out/<Action>/`. Build проверяет EXE, UnityPlayer.dll и данные Player.

Smoke открывает окно 840 × 480, сохраняет кадр и лог в `out/Smoke/` и проверяет завершение в пределах 45 секунд. Кадр требуется просмотреть.

### Rider

`pwsh -NoProfile -File eng/unity.ps1 -Action SyncRider` вызывает генератор Unity Rider Editor. Открыть `Penetration.slnx` или сгенерированный `Penetration.sln`. После изменений набора проектов обновить общую `.slnx` из сгенерированной `.sln`. [Подключение Unity к Rider](https://www.jetbrains.com/help/rider/Unity.html)

Синхронизировать локальные `.csproj` после переноса изменений на другой ПК, добавления, удаления или перемещения
C#-файлов, изменений `.asmdef` или пакетов. Перед сдачей проверить анализ всего решения в Rider и зафиксировать
0 ошибок. Если Rider не разрешает тип, проверить наличие файла в `Compile Include`, ссылки между проектами и
свежий результат компиляции Unity.

## Git и поставка

В Git входят `.meta`, manifest и lock, ProjectSettings, код, документация, исходные ассеты и `Penetration.slnx`. `.gitignore` исключает локальные `.csproj` и `.sln`, кэши, сборки и временные рендеры.

В новом клоне выполнить `git lfs install --local` и `git lfs pull`. Форматы определены в `.gitattributes` и ASSET_PIPELINE. Проверить `git lfs status` и после фиксации `git lfs fsck --pointers`. Переписывание опубликованной истории согласуется отдельно. [Руководство Git LFS](https://github.com/git-lfs/git-lfs/blob/main/docs/man/git-lfs.adoc)

Восстановление Git LFS из origin проверено отдельным временным клоном. Новые FBX, BLEND и бинарный TerrainData R1 сверены через отдельный индекс. Результат зафиксирован в журнале этапа. [WORK_LOG](WORK_LOG.md)

Поставка позже: standalone Windows x64, ZIP **всего нужного набора** Unity Player, не только exe, локальные сохранения через runtime path, THIRD_PARTY атрибуции. Проверить упаковку из чистого каталога, старт/выход. Изменение движка и пакетов — отдельный проверяемый checkpoint, не обновлять автоматически всякий раз при запуске.
