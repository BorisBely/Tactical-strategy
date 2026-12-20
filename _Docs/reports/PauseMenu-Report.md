# Отчёт пакета `PauseMenu` — меню паузы и слоты сохранений

**Состояние:** выполнен — код, тесты, quick gate + auto-targeted Long, независимое ревью (`PASS`, minor закрыты/зафиксированы), документация и `Tools/check-docs.ps1`; коммит пакета — после отчёта (см. `_Docs/SESSION_LOG.md`). В quick/авто-targeted `success=false` только из-за предсуществующих `D-06` вне пакета; все тесты пакета зелёные.
**План и контракт:** `_Docs/plans/archive/PauseMenu_SaveSlots_Plan_2026-12-18.md`, решение владельца 2026-12-18 (несколько слотов, профильные действия только в `BaseCamp`, «Выйти» — выход из игры, настройки — заглушка), `ADR-0008` в `_Docs/DECISIONS.md`.
**Последний полный gate (до пакета):** 2026-12-18, HEAD `83399ed2`, `TestResults/gate/20261218-110031/summary.json` (`Tier=full`): EditMode 815/815; PlayMode 340 total / 338 passed / 2 failed (`D-06`) / 0 skipped; `tierIntegrity.verified=true`, `longTestCount=144`, `testsDecreased=false`; `success=false` из-за предсуществующих `D-06` вне пакета. Пакетов после full — см. `Gate` и `_Docs/CURRENT_STATE.md`.

**Изменённые файлы:**
- `Assets/_Scripts/Profile/ProfileFileStorage.cs` — `ProfileSlotInfo`, read-only `ListSlots()` (валидный `profile.json`/backup-fallback, проверка совпадения id с каталогом, сортировка по UTC, пропуск битых/чужих/временных каталогов);
- `Assets/_Scripts/Profile/NewGameProfileFactory.cs` — необязательные `profileId`/`displayName` (существующие вызовы совместимы);
- `Assets/_Scripts/Profile/GameProfileService.cs` — `CreateNewGame(profileId, displayName)`, сохранение активного id при загрузке, атомарная ошибка загрузки без изменения текущего профиля/recovery;
- `Assets/_Scripts/UI/PauseMenuSessionActions.cs` (новый) — доступность действий, список слотов, автоимя «Кампания N», save/load/new/delete, форматирование даты;
- `Assets/_Scripts/UI/PauseMenuController.cs`, `Assets/_Scripts/UI/PauseMenuController.Ui.cs` (новый) — runtime-меню паузы: главный экран, список загрузки, новая игра, заглушка настроек, подтверждения, тестовые seams перезагрузки/выхода;
- `Assets/_Scripts/UI/EscapeInputRouter.cs` — при открытой паузе `Esc` делегируется `PauseMenuController.HandleEscape()` (сначала вложенный экран, затем закрытие паузы);
- `Assets/Resources/Localization/russian.json`, `Assets/Resources/Localization/english.json` — ключи `pause.menu.*`, `pause.load.*`, `pause.new.*`, `pause.slot.*`, `pause.status.*`, `pause.settings.*`, `pause.confirm.*`;
- `Assets/_Tests/EditMode/ProfileSlotsTests.cs` (новый), `Assets/_Tests/PlayMode/PauseMenuPlayModeTests.cs` (новый), `Assets/_Tests/PlayMode/EscapeInputRouterPlayModeTests.cs`, `Assets/_Tests/PlayMode/BaseCampLegacyIntegrationPlayModeTests.cs`; новые `.meta` (`PauseMenuController.Ui.cs.meta`, `PauseMenuSessionActions.cs.meta`, `ProfileSlotsTests.cs.meta`, `PauseMenuPlayModeTests.cs.meta`) — в коммит пакета;
- `Tools/test-tiers.json` — `expectedCounts`: full EditMode 819 / PlayMode 349; quick EditMode 819 / PlayMode 204; Long EditMode 0 / PlayMode 145 (`204+145==349`);
- `_Docs/plans/archive/PauseMenu_SaveSlots_Plan_2026-12-18.md`, `_Docs/reports/PauseMenu-Report.md`, `_Docs/reviews/PauseMenu-review.md`, `_Docs/DECISIONS.md` (`ADR-0008`), `_Docs/OPEN_ITEMS.md` (`D-07`, `D-08`), `AGENTS.md` (список открытых пунктов); `_Docs/CURRENT_STATE.md` и `_Docs/SESSION_LOG.md` обновлены в рабочем дереве, но не включаются в коммит пакета из-за незакоммиченного docs-концепта владельца (см. `Отклонения`).

### Реализованное поведение

- **Главный экран паузы:** кнопки «Продолжить», «Сохранить», «Загрузить», «Новая игра», «Настройки», «Выйти из игры» в указанном порядке; справа — существующая справка «Управление» (две колонки, локализация RU/EN). Под кнопками — статус: имя текущего слота и признак несохранённых изменений, причина блокировки, «Сохранено»/ошибка или пояснение вне лагеря. UI строится один раз в `Awake`; `Update`/`LateUpdate` не добавлены.
- **Продолжить / Esc:** закрывает паузу и возвращает `Time.timeScale`; тактическая пауза, если была включена, сохраняется. В подтверждении `Esc` отменяет его и возвращает к экрану/списку, откуда оно открыто; в подэкране (список слотов, настройки) `Esc` возвращает на главный экран паузы; на главном экране — закрывает паузу. `EscapeInputRouter` делегирует `Esc` контроллеру паузы, слои вне паузы работают как раньше. (Поведение `Esc` в подтверждении уточнено по итогам ревью и синхронизировано с планом/AC-7.)
- **Сохранить:** только в `BaseCamp` при активном профиле и отсутствии `ProfileRecoveryState.IsSaveBlocked`; вызывает `CampProfileCaptureService.SaveNow()` (захват здоровья/инвентаря/техники, не только DTO в памяти), пишет текущий слот, не закрывает паузу; при блокировке кнопка недоступна и показана причина.
- **Загрузить:** только в `BaseCamp`; показывает слоты с диска (имя, дата последнего сохранения, метки «текущий слот»/«резервная копия»), пустой список — «Сохранений нет»; выбор → подтверждение → `GameProfileService.LoadProfile(id)` → сохранение активного id → сброс паузы/тактической паузы (`Time.timeScale = 1`) → перезагрузка активной сцены `BaseCamp`. Ошибка загрузки не меняет активный профиль/recovery и остаётся в меню с текстом ошибки; отмена возвращает к списку.
- **Новая игра:** только в `BaseCamp`; список начинается с «Новый слот» (автоимя «Кампания N» по свободному номеру), существующие слоты можно выбрать для перезаписи. Перед созданием — подтверждение с предупреждением о потере несохранённых изменений. Новый слот получает новый id; перезапись сохраняет id/имя слота, предыдущая версия остаётся в backup. После успеха — сброс паузы и перезагрузка `BaseCamp`; ошибка не переключает активный профиль.
- **Удалить:** в списке загрузки только у не-текущего слота, с подтверждением; текущий слот защищён (кнопки удаления нет), удаление — `ProfileFileStorage.DeleteProfile`, список обновляется, статус «Слот удалён».
- **Настройки:** подэкран-заглушка «Раздел настроек пока в разработке.» с кнопкой «Назад»/`Esc`; значения не сохраняются (`D-07`).
- **Выйти из игры:** подтверждение «Выйти без сохранения» / «Отмена»; в плеере `Application.Quit()`, в редакторе — `UnityEditor.EditorApplication.isPlaying = false`; автосохранения при выходе нет.
- **Вне лагеря:** при отсутствии сценового `CampProfileCaptureService` кнопки «Сохранить», «Загрузить», «Новая игра» заблокированы, статус «Сохранение и загрузка доступны в лагере»; «Продолжить», «Настройки», «Выйти из игры» доступны. Ориентация только на `CampProfileCaptureService`, а не на переживающий смену сцен `GameProfileService`, исключает ложную доступность сохранения в бою/песочнице.
- **Слоты и профиль:** формат `ProfileSaveData` не менялся; слот = каталог `Profiles/<profileId>/`. Список читается только по открытию/действию; `ListSlots` проверяет схему через существующую загрузку, пропускает каталоги без валидного профиля, каталоги с несовпадающим `profileId`, временные файлы; при повреждённом основном файле использует backup и помечает слот. `LoadProfile` сохраняет `active_profile_id` и при ошибке не сбрасывает текущее состояние.
- **Модель обновления:** новых покадровых обходов нет; сканирование слотов, перестройка строк и пересчёт локализации — только по событию/открытию/действию пользователя. Runtime-UI не меняет сцены/префабы; `EventSystem` берётся существующий, fallback создаётся только при отсутствии.

### Таблица AC → доказательство

| AC | Что доказываем | Как проверено | Артефакт | Статус |
|---|---|---|---|---|
| AC-1 | 6 кнопок в заданном порядке, локализация, «Продолжить» снимает паузу | `PauseMenu_MainButtons_HaveRequiredOrder_AndContinueUnpauses` (подписи по ключам, sibling order, `interactable`, `timeScale` 0→1); локализация RU/EN — ключи в обоих JSON, обновление по `LanguageChanged` в коде | targeted PlayMode (см. `Gate`), diff тестов | закрыто авто |
| AC-2 | «Сохранить» пишет текущий слот через capture, статус, блокировка recovery | `PauseMenu_Save_WritesCurrentSlot_AndBlockedSaveDisablesButton` (изменение `displayName` в памяти → диск; `IsSaveBlocked` → кнопка disabled, причина в статусе, load/new доступны); `PauseMenuSessionActions_SaveLoadNewDelete_EnforceSlotRules` | targeted PlayMode/EditMode, `Gate` | закрыто |
| AC-3 | «Загрузить»: список, подтверждение, смена активного слота, сброс паузы/тактической паузы, перезагрузка; отмена/ошибка | `PauseMenu_LoadList_ConfirmLoadsSlot_AndResetsPauseBeforeReload` (отмена → без reload; подтверждение → активный слот B, активный id на диске, reload=1, `IsPaused=false`, `IsTacticalPaused=false`, `timeScale=1`); `PauseMenu_LoadList_DeletesOnlyNonCurrentSlot`; `GameProfileService_LoadProfile_PersistsActiveSlot_AndFailedLoadKeepsCurrentState`; Long `PauseMenu_LoadSlotAndNewGame_ReloadBaseCampWithSelectedProfile` | targeted, Long, `Gate` | закрыто |
| AC-4 | «Новая игра»: новый слот, перезапись с backup, подтверждение, reload; ошибка не переключает | `PauseMenu_NewGame_CreatesNewSlot_AndOverwritesChosenSlotWithBackup` (новый id, 24 юнита, слот на диске; перезапись Alpha → id/имя Alpha, backup есть); `GameProfileService_CreateNewGameInExistingSlot_OverwritesSlotAndKeepsBackup`; Long-сценарий (новый слот после реальной перезагрузки `BaseCamp`) | targeted, Long, `Gate` | закрыто |
| AC-5 | Удаление только не-текущего слота с подтверждением | `PauseMenu_LoadList_DeletesOnlyNonCurrentSlot` (у текущего нет delete-кнопки; подтверждение → каталог удалён, список 1, статус); `PauseMenuSessionActions_SaveLoadNewDelete_EnforceSlotRules` (текущий удалить нельзя) | targeted, `Gate` | закрыто |
| AC-6 | Настройки-заглушка, выход только после подтверждения, блокировка вне лагеря | `PauseMenu_SettingsStub_BackAndEscapeReturnToMainBeforeClosing`; `PauseMenu_OutsideCamp_DisablesProfileActions_AndExitRequiresConfirmation` (Save/Load/New disabled, статус camp-only; Exit: cancel → 0, accept → 1); Long и PlayMode не вызывают реальный выход (seam) | targeted, `Gate` | закрыто; ручной выход в плеере — human-only |
| AC-7 | Вложенный `Esc`, совместимость слоёв и тактической паузы | `Escape_InPauseSubView_ReturnsToMainBeforeClosingMenu` (реальный ввод `Esc`: settings → main → closed); `EscapeInputRouterPlayModeTests` 4/4 (3 существующих + 1 новый); сброс тактической паузы проверен в AC-3; `Esc` в подтверждении — отмена к текущему экрану (код `HandleEscape`, план/отчёт синхронизированы; отдельный автотест — в ручном чек-листе) | targeted, `Gate` | закрыто авто (settings/слои); подтверждение — ручная проверка |
| AC-8 | Слоты: пусто/несколько/backup/битый JSON/чужой каталог/временные файлы; атомарность; активный id | `ProfileFileStorage_ListSlots_ReturnsSortedLoadableSlotsAndSkipsInvalid`; `GameProfileService_LoadProfile_PersistsActiveSlot_AndFailedLoadKeepsCurrentState`; `ProfileSlotsTests` 4/4 | targeted EditMode, `Gate` | закрыто |
| AC-9 | Модель обновления: UI один раз, нет новых Update, сканирование по действию | Код: один `BuildUiIfNeeded`, нет новых `Update`/`LateUpdate`; `RefreshSlotRows`/`ListSlots` вызываются только из открытия/подтверждения/языка; локализация — по событию; `EscapeInputRouter` без изменений частоты | дифф кода, ревью | закрыто (код/ревью) |
| AC-10 | Тесты, карта тиров, gate, доки, ревью, коммит | См. `Автотесты`, `Ревью`, `Gate`, `Документация`; `Tools/check-docs.ps1`: `Scanned files: 79; path references checked: 783; check-docs: OK` | `Tools/test-tiers.json`, `_Docs/...` | закрыто (кроме фиксации коммита) |

### Автотесты

- **Команды (точечно):**
  - EditMode `ProfileSlotsTests`: `TestResults/gate/20261218-171838` — красный (3/4; ошибочное ожидание имени backup в тесте: backup хранит предыдущее сохранение «Gamma», а не новое «Gamma Backup»), после исправления ожидания `TestResults/gate/20261218-184217` — 4/4 passed, 0 failed, 0 skipped.
  - PlayMode `PauseMenuPlayModeTests;EscapeInputRouterPlayModeTests`: `TestResults/gate/20261218-183757` — 11/11 passed (8 новых: 7 `PauseMenuPlayModeTests` + 1 новый `Escape_...`; 3 существующих `EscapeInputRouterPlayModeTests`), 0 failed, 0 skipped; fixture `EscapeInputRouterPlayModeTests` — 4/4, `PauseMenuPlayModeTests` — 7/7.
  - Long `BaseCampLegacyIntegrationPlayModeTests.PauseMenu_LoadSlotAndNewGame_ReloadBaseCampWithSelectedProfile`: `TestResults/gate/20261218-184259` — 1/1 passed, `long=1`.
  - Первый запуск `20261218-171258` — ошибки компиляции тестов (отсутствовал `using UnityEngine.TestTools`, неверные типы `RectTransform` в UI-билдере), исправлены до зелёных прогонов; это не классический «красный тест до фикса» — см. `Отклонения`.
- **Tier / counts:** `quick`: EditMode 819 / PlayMode 204, `excludedCategory=Long`, Long 145, full 349 (`204+145==349`); карта `Tools/test-tiers.json` обновлена. `longFixtures`/`longTests` не менялись (новый Long-сценарий добавлен в уже помеченную Long-фикстуру `BaseCampLegacyIntegrationPlayModeTests`).
- **Diff тестов (добавлено / изменено / удалено):** добавлено 13 тестов — `ProfileSlotsTests` (4), `PauseMenuPlayModeTests` (7), 1 тест `Escape_InPauseSubView_ReturnsToMainBeforeClosingMenu` в `EscapeInputRouterPlayModeTests` (до пакета в файле было 3 теста), 1 Long-сценарий `PauseMenu_LoadSlotAndNewGame_ReloadBaseCampWithSelectedProfile` в `BaseCampLegacyIntegrationPlayModeTests`; изменено — существующие проверки не ослаблялись (добавлен только новый тест); удалено/пропущено — 0; `[Ignore]`/skip — нет.
- **Новые негативные сценарии:** отмена загрузки, удаление текущего слота (запрещено/нет кнопки), пустой список, битый JSON, backup-fallback, несовпадающий каталог, пустой/временный каталог, заблокированное сохранение, действия вне лагеря, отмена выхода, вложенный `Esc`, ошибка загрузки без смены активного профиля и recovery, отмена подтверждения новой игры.

### Отклонения от плана / упрощения

- Классический красный прогон «тест до фикса» не зафиксирован: тесты писались параллельно с реализацией; первый точечный запуск был красным по компиляции/ожиданию backup-имени, затем зелёный. Тесты проверяют контракт и не ослаблялись; это отклонение от `PlanExecutionPolicy.md` §3 фиксируется явно.
- `_Docs/CURRENT_STATE.md` и `_Docs/SESSION_LOG.md` обновлены в рабочем дереве, но не включены в коммит пакета: на старте сессии они уже содержали незакоммиченный docs-концепт владельца (`Infantry_Fire_Control_Concept`), который запрещено коммитить/перезаписывать чужим пакетом.
- Слоты не имеют переименования/фиксированных номеров; перезапись доступна через «Новая игра» → выбор существующего слота; сохранение боя/позиций не входит (`D-08`).
- Автоимя нового слота зависит от текущей локали и хранится в `meta.displayName`; при смене языка уже созданные имена не переводятся.

### Ручная проверка (human-only — не выполнялась агентом)

- [ ] 1920×1080, 1280×720, 4:3, 21:9: главный экран (6 кнопок + справка), список слотов, подтверждения, заглушка настроек; нет обрезания/наложений, читаемость и контраст.
- [ ] RU/EN: подписи и справка, переключение языка при открытой паузе/списке слотов; длинные имена слотов.
- [ ] «Сохранить» в лагере: изменение экипировки/здоровья/техники → сохранить → изменить → «Загрузить» этот слот → после перезагрузки восстановлено; статус «Есть несохранённые изменения».
- [ ] «Новая игра»: новый слот, перезапись существующего (backup), отмена; «Загрузить»: переключение между слотами, удаление не-текущего, попытка удалить текущий (кнопки нет); ошибка загрузки (повреждённый слот) без перезагрузки.
- [ ] «Выйти из игры» в собранном плеере (реальный выход) и в редакторе (остановка Play Mode); отмена; отсутствие автосохранения.
- [ ] Вне лагеря (SampleScene/CombatArena): профильные кнопки заблокированы, статус-пояснение; «Продолжить»/«Настройки»/«Выйти» работают; `Esc` в подэкранах.
- [ ] Тактическая пауза (`Space`) + меню (`Esc`): «Продолжить» возвращает тактическую паузу; load/new сбрасывают её; `Time.timeScale` корректен.

### Известные ограничения

- Реальные настройки — заглушка (`D-07`); переименование/фиксированные номера слотов и сохранение боя/позиций/главное меню — вне пакета (`D-08`).
- Список слотов читает и десериализует профили синхронно при открытии/обновлении; для большого числа слотов (сотни) может потребоваться кэш метаданных — текущий масштаб (несколько кампаний) не оптимизировался.
- Ручная визуальная приёмка и проверка реального выхода в плеере остаются за владельцем.
- По итогам ревью приняты как minor-ограничения (не блокируют, вынесены в ручную проверку/будущую правку): тело подтверждения при смене языка не переводится (заголовок/кнопка/подписи обновляются); при смене языка в списке слотов текущий статус сбрасывается; сохранение тактической паузы при «Продолжить»/`Esc` и UI-путь ошибки загрузки проверяются вручную (код/сервисный путь покрыты); перезапись слота, загруженного из backup, при повреждённом основном файле может записать повреждённый main в backup (слот осознанно заменяется новой игрой); при ошибке записи активного id новый файл слота уже создан на диске, но активный профиль в памяти не переключён; `LoadProfile` пишет в `active_profile.txt` `profile.profileId`, UI-путь защищён проверкой id в `ListSlots`; неиспользуемые поля `m_VisibleSlots`/`m_SlotsStatusOverride`/`m_SlotsStatusError` оставлены до следующей правки UI.
- В Long-тесте `CampSpawnedArmedUnit...`/анимационные проверки не относятся к пакету; новый сценарий не сравнивает identity старых/новых экземпляров bridge/roster, но подтверждает смену активного профиля и фактическую перезагрузку сцены.

### Ревью

- `_Docs/reviews/PauseMenu-review.md`: субагент `reviewer` (read-only, чистый контекст), вердикт **PASS**; blocker/major — нет; 11 minor. Закрыты правками документации/отчёта: числа `EscapeInputRouterPlayModeTests` (3 существующих + 1 новый, fixture 4/4; targeted 11 = 8 новых + 3 существующих), разделы шаблона/`check-docs`, синхронизация контракта `Esc` в подтверждении (отмена к текущему списку/экрану), список `.meta`, формулировки о локе/`AGENTS`. Остальные minor (тактическая пауза при Continue, capture с реальным ростером через кнопку, UI-ошибка загрузки, локализация тела подтверждения, краевые эффекты backup/активного id, мёртвые поля, identity старых объектов в Long) зафиксированы в `Известных ограничениях` и ручном чек-листе; код после ревью не менялся, артефакты gate относятся к проверенной версии.

### Производительность

- **Полоса:** `cold` (UI-событийный слой без покадрового hot-path). Новых `Update`/`LateUpdate`/`FixedUpdate`, подписок на покадровые события и managed-аллокаций в покое нет; `ListSlots`/перестройка строк/локализация вызываются только по открытию меню, действию пользователя или `LanguageChanged`. Runtime-UI строится один раз в `Awake`. Замеры baseline/after и перф-бриф не требовались; `_Docs/PERF_LOG.md` не менялся.

### Модель обновления и покой

- Пауза и тактическая пауза — существующие `GamePauseState`/`EscapeInputRouter`; меню не добавляет покадрового опроса. Слоты читаются с диска по открытию/подтверждению/удалению; строки перестраиваются только по действию; `EventSystem` берётся из сцены, fallback создаётся только при отсутствии; в покое (закрытая пауза) контроллер не выполняет работы.

### Координация/блокировки

- Heavy-этапы (targeted EditMode/PlayMode/Long, quick gate + auto-targeted Long) выполнялись последовательно с общим локом `D:\UnityProjects\.opencode-lock\owner.json` (проект «My project 001», heartbeat обновлялся, `expiresAt` продлевался); после завершения gate лок освобождён (файл удалён). Light-этапы (код/тесты/доки, ревью) — без лока; один пишущий агент; чужой WIP не изменялся. Unity Editor не был открыт; heavy-прогоны не прерывались.

### Документация

- Обновлены/созданы: план `_Docs/plans/archive/PauseMenu_SaveSlots_Plan_2026-12-18.md`, отчёт `_Docs/reports/PauseMenu-Report.md`, ревью `_Docs/reviews/PauseMenu-review.md`, `ADR-0008` в `_Docs/DECISIONS.md`, `D-07`/`D-08` в `_Docs/OPEN_ITEMS.md`, `AGENTS.md` (список открытых пунктов), `Tools/test-tiers.json`; `_Docs/CURRENT_STATE.md` и `_Docs/SESSION_LOG.md` обновлены в рабочем дереве (не в коммите пакета из-за незакоммиченного docs-концепта владельца).
- `Tools/check-docs.ps1`: `Scanned files: 79; path references checked: 783; check-docs: OK` (запущен после сохранения ревью и правок отчёта; ссылки/лимиты/кодировка — OK).

### Не проверено

- Ручная приёмка human-only (список выше): визуал/контраст/разрешения, реальные клики/raycast/скролл, RU/EN при открытом подтверждении, реальные save/load/new/overwrite/delete в `BaseCamp`, поведение вне лагеря, реальный выход в плеере/редакторе, сохранение тактической паузы при «Продолжить»/`Esc`, `Esc` в подтверждении из списка, UI-ошибка загрузки.
- Замеры производительности/idle не проводились — полоса `cold`, нового покадрового кода нет.
- Полный gate в этом пакете не запускался (каденция 5 коммитов не достигнута, `fullGateDue=false`); `success=false` quick/авто-targeted — только предсуществующие `D-06`.

### Gate

- **Команда:** `Tools/gate.ps1 -Tier quick` (общий лок `D:\UnityProjects\.opencode-lock\owner.json` взят перед heavy-шагами, обновлялся heartbeat, освобождён после gate; точечные прогоны — EditMode `20261218-184217`, PlayMode `20261218-183757`, Long targeted `20261218-184259`).
- **Артефакт quick:** `TestResults/gate/20261218-184614/summary.json` (`tier=quick`, `excludedCategory=Long`, `partial=false`, `head=b10e57b3`, `durationSeconds=1796.922`, `success=false` из-за предсуществующих `D-06`).
  - EditMode: 819 total / 819 passed / 0 failed / 0 skipped, `durationSeconds=31.292`, `success=true`.
  - PlayMode (quick, без Long): 204 total / 203 passed / 1 failed / 0 skipped, `durationSeconds=619.98`; единственное падение — `ManualBoltCycle_Crouch_UsesPresentationCrossFades("Tune-Bolt762x54R")` (предсуществующий флейк `D-06`, не связан с пакетом; baseline-воспроизведение — `_Docs/OPEN_ITEMS.md` `D-06`).
  - `tierIntegrity`: `applicable=true`, `verified=true`, `quickPlusLongEqualsFull=true`; EditMode 819/819/0 (ожидания 819/819/0), PlayMode quick 204 + long 145 == full 349 (ожидания 349/204/145); `testsDecreased=false`; `longTestCount` в quick-части 0 (Long исключён).
  - `lastFullGate`: 2026-12-18T11:00:31, commit `83399ed2`, `TestResults/gate/20261218-110031/summary.json`; `commitsSinceLastFull=3` на момент запуска (после коммита пакета — 4), `fullGateDue=false`.
- **Авто-защита quick (Long targeted):** `autoTargeted.ran=true`, причины — область `camp-profile-inventory-ui` (`Profile/GameProfileService.cs`, `NewGameProfileFactory.cs`, `ProfileFileStorage.cs`, `UI/**`, `Resources/**`) и изменённый Long-тест-файл `BaseCampLegacyIntegrationPlayModeTests.cs`; цели — `BaseCampLegacyIntegrationPlayModeTests`, `CampRosterPlayModeTests.PresetScreen_ShowsRosterAndTemplates_AndAppliesTemplate`, `MissionPrepSquadBoardPlayModeTests`, `SquadHudPerfPlayModeTests`; итог 61 total / 60 passed / 1 failed / 0 skipped, `durationSeconds=758.902`; единственное падение — `CampSpawnedArmedUnit_UsesArmedRelaxedIdle_AndReSnapsDuringTransition` (предсуществующий `D-06`, не связан с пакетом). Новый Long-сценарий `PauseMenu_LoadSlotAndNewGame_ReloadBaseCampWithSelectedProfile` — `Passed` (30.8 с); `CampRoster...PresetScreen`, все `MissionPrepSquadBoardPlayModeTests`, `SquadHudPerfPlayModeTests` — `Passed`.
- **Пакетные тесты в gate:** EditMode `ProfileSlotsTests` — 4/4 `Passed`; PlayMode `PauseMenuPlayModeTests` — 7/7 `Passed`; `EscapeInputRouterPlayModeTests` — 4/4 `Passed` (3 существующих + новый `Escape_InPauseSubView_ReturnsToMainBeforeClosingMenu`; в паре с 7 тестами `PauseMenuPlayModeTests` targeted дал 11/11); Long-сценарий — `Passed`.
- **Вывод:** все новые и изменённые тесты пакета зелёные; `success=false` в quick/авто-targeted обусловлен только предсуществующими флейками `D-06` (`ManualBoltCycle_Crouch...`, `CampSpawnedArmedUnit...`), не связанными с изменениями `PauseMenu`/`Profile`/`UI`. Полный gate в этом пакете не требовался (каденция 5 коммитов не достигнута, `fullGateDue=false`); следующий коммит/пакет — кандидат на `full`. Артефакты точечных прогонов: `TestResults/gate/20261218-184217/summary.json` (EditMode 4/4), `TestResults/gate/20261218-183757/summary.json` (PlayMode 11/11), `TestResults/gate/20261218-184259/summary.json` (Long 1/1).
