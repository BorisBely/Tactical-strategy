# Журнал решений (ADR)

> Append-only: прошлые записи не редактируются. Изменение решения оформляется новой записью со статусом `superseded`/`amends` у прежней. Одно решение — одна запись, коротко.

## Формат записи

```markdown
## ADR-NNNN — Краткое название

**Статус:** accepted | proposed | superseded by ADR-MMMM | rejected
**Дата:** YYYY-MM-DD
**Контекст:** что вынудило принять решение (ссылка на документ/раздел/дефект)
**Решение:** правило, которое можно проверить
**Отвергнутая альтернатива:** что рассматривали и почему отказались
**Доказательство:** тест/замер/документ
**Пересмотреть, если:** конкретный сигнал, при котором решение стоит пересмотреть
```

---

## ADR-0001 — Внедрение агентского процессного контура и обязательных проверок

**Статус:** accepted
**Дата:** 2026-12-17
**Контекст:** в проекте `My project voxel rts` уже работает процесс для агентов (единый вход `AGENTS.md`, журналы `_Docs`, политики выполнения/производительности, независимый ревьюер, команды opencode, скрипты gate и проверки документации). В `My project 001` документация велась в `Assets/_Docs/plans` без журналов, baseline gate не было, конфигурация opencode не была зафиксирована.
**Решение:** перенести контур с адаптацией под проект: `AGENTS.md` в корне — роутер и ядро правил; `_Docs/` — журналы (`CURRENT_STATE`, `DECISIONS`, `OPEN_ITEMS`, `TROUBLESHOOTING`, `PERF_LOG`, `SESSION_LOG`), политики (`_Docs/process/PlanExecutionPolicy.md`, `_Docs/process/PerformancePolicy.md`), `_Docs/Metrics/README.md`, `_Docs/GLOSSARY.md`, `_Docs/ProjectVersions.md`, `_Docs/ideas/ideas.md`, `_Docs/sources/`; независимое ревью — read-only субагент `.opencode/agents/reviewer.md` и команды `.opencode/commands/*`; `opencode.json` с `instructions` на `_Docs/CURRENT_STATE.md` и `.opencode/rules.md`, правами `ask` на опасные git-команды и MCP Unity; `Tools/gate.ps1` (адаптирован под `Assets/_Tests` и baseline `_Docs/Metrics/baseline/`) и `Tools/check-docs.ps1` (проектный список обязательных файлов и старых путей).
**Отвергнутая альтернатива:** оставить процесс в виде набора правил в чате/старых планах и проверять вручную; либо копировать voxel-документы без адаптации (ссылки на несуществующие дизайн-доки и инструменты ломают маршрутизацию и check-docs).
**Доказательство:** `AGENTS.md`, `_Docs/README.md`, `_Docs/process/PlanExecutionPolicy.md`, `_Docs/process/PerformancePolicy.md`, `Tools/gate.ps1`, `Tools/check-docs.ps1`; отчёт `_Docs/reports/ProcessSetup-Report.md`.
**Пересмотреть, если:** сменится инструмент/агент, правила перестанут соблюдаться или появится другой источник истины для процесса.

## ADR-0002 — Перенос существующих планов и источников в `_Docs`

**Статус:** accepted
**Дата:** 2026-12-17
**Контекст:** планы проекта лежали в `Assets/_Docs/plans` (с Unity `.meta`-файлами), исходники дизайна — в `design-sources/`, таблица боевого баланса — в `Assets/_Docs/CombatBalanceParameters.xlsx`. В `Assets/_Docs/Logs/` рантайм пишут редакторские утилиты (путь зашит в константах кода и gitignored).
**Решение:** активные планы перенесены в `_Docs/plans/`, архив (`Assets/_Docs/plans/Archive`) — в `_Docs/plans/archive/` (нижний регистр), `design-sources/` — в `_Docs/sources/design/`, `Assets/_Docs/CombatBalanceParameters.xlsx` — в `_Docs/sources/`; `.meta`-файлы планов удалены; `Assets/_Docs/Logs/` остаётся рантайм-путём (не документация); в планах поправлены ссылки на перенесённые пути, смысл истории не менялся.
**Отвергнутая альтернатива:** оставить планы в `Assets/_Docs/plans` и держать два корня документации (новый `_Docs/` только для процесса и новых планов) — хуже для маршрутизации, check-docs и навигации.
**Доказательство:** `_Docs/plans/`, `_Docs/sources/`, `Tools/check-docs.ps1` (OK), `git status` (переносы).
**Пересмотреть, если:** понадобится вернуть планы внутрь `Assets/` для инструментов Unity или подключить внешний просмотрщик документов с другим корнем.

## ADR-0003 — `opencode.json` версионируется, `.opencode/rules.md` — авто-инструкция

**Статус:** accepted
**Дата:** 2026-12-17
**Контекст:** `/opencode.json` был указан в `.gitignore` (файла в репозитории не было), поэтому права и инструкции не разделялись между машинами; `.opencode/rules.md` (стиль C#/Unity: префиксы `m_`/`c_`/`s_`, `#region`, `TryGetComponent` и т.д.) лежал без подключения к сессиям opencode.
**Решение:** убрать `/opencode.json` из `.gitignore`, создать и версионировать `opencode.json`; в `instructions` подключить `_Docs/CURRENT_STATE.md` и `.opencode/rules.md`; `Tools/check-docs.ps1` сканирует `.opencode/rules.md`.
**Отвергнутая альтернатива:** держать `opencode.json` локальным (настройки не воспроизводятся на другой машине), а стиль кода держать только в `AGENTS.md` (дублирование и риск расхождения).
**Доказательство:** `opencode.json`, `.gitignore`, `.opencode/rules.md`, `Tools/check-docs.ps1`.
**Пересмотреть, если:** в `opencode.json` появится машинно-зависимая конфигурация — вынести её в локальный файл/переменные окружения.

## ADR-0004 — `StartReady` задаёт боевую/мирную позу спавна; поза принадлежит юниту

**Статус:** accepted
**Дата:** 2026-12-17
**Контекст:** пакет `219d079d` ввёл юнит-владельца позы спавна (`UnitFactionConfigurator` → `UnitWeaponReadyHandsLayer.ApplySpawnPose(UnitSpawnConfig.StartReady)`) и убрал сценовое принуждение `ApplyPeacefulNotReadyToHierarchy`, но не зафиксировал семантику `StartReady` в ADR и не довёл её до боевых спавнеров/сцен: armed-юниты в `CombatTestArenaSpawner`, `EnemyAITestArenaController`, `PerfBenchRunner` и armed-записи `SampleScene` остались с `false`/`0`, тогда как тестовые хелперы перешли на `true`. Ревью `_Docs/reviews/PoseFix-review.md` отметило это как blocker.
**Решение:** `StartReady` — это стартовая готовность к бою: armed + `StartReady=true` → `HipFire`; armed + `StartReady=false` или без оружия → мирная `NotReady` (relaxed idle, без `WeaponHold`). Боевые спавнеры и тестовые арены передают `true`, боевые armed-записи `SampleScene` имеют `m_StartReady: 1`; лагерь, подготовка миссии, гражданские и невооружённые шаблоны остаются с `false`. Позу по-прежнему применяет только юнит; сценовое принуждение позы не возвращается.
**Отвергнутая альтернатива:** вернуть `ApplyDefaultEquippedPose` (armed всегда `HipFire`) и оставить `StartReady` только для `EnemyUnitSetup` — тогда лагерь снова требует сценового форсирования `NotReady`, а полю `StartReady` нельзя доверять; либо оставить production на `false` и подгонять только тесты — тесты перестают представлять реальный спавн.
**Доказательство:** `UnitPoseResolverTests`, `BaseCampLegacyIntegrationPlayModeTests` (armed-юнит лагеря: `NotReady` и relaxed idle), `WeaponEngagementPosePlayModeTests` (armed-спавн с `StartReady=true` → `HipFire`), изменения `CombatTestArenaSpawner.cs`, `EnemyAITestArenaController.cs`, `PerfBenchRunner.cs`, `Assets/Scenes/SampleScene.unity`; подтверждение владельца в сессии 2026-12-17 (команда «делай» по плану с вопросом о контракте).
**Пересмотреть, если:** понадобится третье состояние спавна (например, `LowReady`) или мирный спавн вооружённых юнитов в боевой сцене станет массовым сценарием.

## ADR-0005 — Звуковые изменения контактов коалесятся до maintenance-тика; ревизия растёт при рассылке

**Статус:** accepted
**Дата:** 2026-12-17
**Контекст:** `OnSoundEventsApplied` (`DetectionProcessor.cs`) намеренно коалесит звуковые изменения до 4 Гц maintenance-рассылки (`MarkContactsChanged` без немедленного `RaiseContactsChanged`), чтобы не будить `TargetSelector` на каждый звук. Добавленный в `ea587000` тест `DetectionProcessorChangeSemanticsTests.SoundConfidenceDecay...` ожидал немедленного роста `PerceptionRevision` после `ApplySyntheticSound` и падал на baseline (`Expected 0, But was 1`); вопрос `Q-02` требовал решения владельца между немедленной ревизией (A), немедленной рассылкой (B) и признанием теста устаревшим с явным контрактом (C).
**Решение:** владелец выбрал вариант C (сессия 2026-12-17, команда «делай» по плану с рекомендацией C). Контракт: звуковые события обновляют контакт и ставят `m_ContactsDirty`; `PerceptionRevision` и событие `ContactsChanged` выдаются один раз на плановом maintenance-тике (`Advance`/`Tick` → `RaiseContactsChangedIfDirty` → `RaiseContactsChanged`). Тест явно выполняет один плановый тик `Advance(0f, 0f)` перед замером ревизии, затем проверяет, что затухание ревизию не меняет, а истечение срока звука даёт `+1`. Продакшн-код `DetectionProcessor` не менялся.
**Отвергнутая альтернатива:** (A) наращивать ревизию в `MarkContactsChanged` — тогда `AIPerceptionSensor`, читающий `PerceptionRevision` в `LateUpdate`, начнёт пересобирать кадр восприятия на каждый звук и частично потеряет выигрыш коалесинга; (B) вернуть немедленный `RaiseContactsChanged` для звука — прямо ломает коалесинг 4 Гц, ради которого оптимизация сделана.
**Доказательство:** `DetectionProcessorChangeSemanticsTests.SoundConfidenceDecay_DoesNotRaiseContactsChanged_UntilEvidenceExpires` (ревизия и счётчик событий не меняются сразу после звука, плановый тик даёт `+1`/`1`, затухание — без изменений, истечение — `+1`/`2`) и `SharedConfidenceDecay...` зелёные (`TestResults/gate/20261217-211115`, 9/9), `_Docs/reports/D02-Fix-Report.md`; закрытый `Q-02` в `_Docs/OPEN_ITEMS.md`.
**Пересмотреть, если:** понадобится немедленная реакция AI/целеуказания на звук в том же кадре (тогда разделить «логическую ревизию» и «ревизию рассылки» отдельными полями, а не ломать коалесинг).

## ADR-0006 — Тиры тестов по стоимости запуска и каденция полного прогона

**Статус:** accepted
**Дата:** 2026-12-17
**Контекст:** полный PlayMode gate занимает ~54–55 мин (baseline `20261217-133653`: 325 тестов, 3029 с тестов), при этом 4 фикстуры из 38 дают ~72% времени, а EditMode — 14 с тестов при ~1 мин старта Unity. Долгий gate на каждой итерации замедляет пакеты и провоцирует шум; при этом пропускать/ослаблять тесты запрещено. Требуется управлять только расписанием прогона и сохранить защиту от регрессий.
**Решение:** ввести тиры по стоимости: `quick` — full минус явно помеченные `[Category("Long")]`, `full` — канонический набор, `targeted` — `-Filter` без исключения `Long`. Скрипт `gate.ps1` по умолчанию `full`; рабочий цикл пакета — `quick` после внедрения `D-03`. Long в PlayMode: fixture-level для `FacingBoneMatrixDiagnosticsTests`, `FacingContinuityTests`, `MissionPrepSquadBoardPlayModeTests`, `BaseCampLegacyIntegrationPlayModeTests`, `CombatReactionMeasurementPlayModeTests`, `RocketLauncherAnimationDiagnosticsPlayModeTests`; test-level для отдельных тестов ≥15 с вне них (перечень — `_Docs/process/TestTierPolicy.md`); параметризованный `SampleSceneSmokeTest.MagazineAndTubeWeapons_DrainReloadAndFireAgain` остаётся quick. EditMode Long не размечается (quick EditMode = full). Защита: карта «путь/модуль → Long-тесты» (`Tools/test-tiers.json`), обязательный targeted для изменённых/новых Long-тестов и затронутых областей, полный прогон каждые 5 пакетов/коммитов, на границах этапов, перед приёмкой/релизом/merge, после крупного рефакторинга и по запросу владельца; в summary/отчёте/`CURRENT_STATE` — tier, `excludedCategory`, `lastFullGate`, `quick + long == full`, сравнение counts только с тем же tier. Флаки в Long не прятать; `Long` — не `Ignore`/skip. `D-02` к моменту решения закрыт зелёным full gate `20261217-211243` (EditMode 815/815, PlayMode 328/328).
**Отвергнутая альтернатива:** всегда запускать полный gate (медленно и шумно); исключать тяжёлые тесты через `Ignore`/skip (теряется канонический набор и защита); делить тесты по важности, а не стоимости (субъективно и не даёт измеримой экономии); агрессивно перенести в Long весь `SampleSceneSmokeTest` вместе с `CombatFireRegression` (теряется быстрый fire-regression guard); размечать Long в EditMode (экономия ~8–9 с тестов не оправдывает потерю guard-тестов и оверхед старта).
**Доказательство:** замер baseline `TestResults/gate/20261217-133653` и `_Docs/Metrics/README.md`; `_Docs/process/TestTierPolicy.md`; обновлённые `AGENTS.md`, `_Docs/process/PlanExecutionPolicy.md`, `.opencode/agents/reviewer.md`, `.opencode/commands/*`; отчёт `_Docs/reports/TestTierDocs-Report.md`. Механика раннера/карта/разметка и пер-тир baseline — `D-03` в `_Docs/OPEN_ITEMS.md`.
**Пересмотреть, если:** после пилота `M-02` экономия quick окажется малой, участились регрессии в Long-тестах между полными прогонами, состав/длительности тестов заметно изменились (новый замер full) или `quick` перестал покрывать основные модули.

## ADR-0007 — Приёмка `HUD-01` при предсуществующих PlayMode-флейках вне пакета

**Статус:** accepted
**Дата:** 2026-12-18
**Контекст:** полный gate `HUD-01` `TestResults/gate/20261218-010102` дал EditMode 815/815 и PlayMode 340/337: все HUD/перф-тесты пакета зелёные, но 3 существующих теста анимаций/затвора (`BaseCampLegacyIntegrationPlayModeTests.CampSpawnedArmedUnit_UsesArmedRelaxedIdle_AndReSnapsDuringTransition` и `SampleSceneSmokeTest.ManualBoltCycle_Crouch_UsesPresentationCrossFades` ×2) упали на проверках `Animator.IsInTransition` после одного кадра. На baseline-коде без изменений `HUD-01` те же падения воспроизведены (`TestResults/gate/20261218-022431`: `CampSpawnedArmedUnit...` и `ManualBoltCycle_Crouch...("Tune-Bolt762x54R")`; третий вариант флейкует), в сценах `BaseCamp`/`SampleScene` HUD-компоненты отсутствуют/не изменялись. Пакет `HUD-01` не должен менять несвязанные pose/animator-тесты.
**Решение:** владелец 2026-12-18 (команда «считаем закрытым полный гейт не нужен, зафиксируй и сделай комит и пуш») принял полный gate `HUD-01` закрытым и повторный full для этого пакета не требует; 3 падения вынесены в отдельный долг `D-06` (`_Docs/OPEN_ITEMS.md`) на стабилизацию/карантин отдельным пакетом. `HUD-01` фиксируется с артефактом `20261218-010102` и подтверждением baseline-воспроизведения `20261218-022431`; тесты пакета не ослаблялись, пропусков/`[Ignore]` нет.
**Отвергнутая альтернатива:** менять в `HUD-01` чужие pose/animator-тесты или маскировать падения `Long`/skip/категорией (нарушает границы пакета и целостность тестов); либо блокировать/doc-пакет до устранения внешних флейков и повторного ~53-минутного full под нагрузкой от другого Unity-процесса (не относится к контракту `HUD-01`).
**Доказательство:** `_Docs/reports/HUD-01-Report.md`; `_Docs/Metrics/HUD-01/summary.json`; `TestResults/gate/20261218-010102/playmode.xml` (все 19 HUD/перф-тестов `Passed`); `TestResults/gate/20261218-022431/playmode.xml` (baseline-код, те же падения); `D-06`.
**Пересмотреть, если:** `D-06` будет закрыт/изменены тесты или владелец потребует отдельный полный прогон перед merge/релизом.

## ADR-0008 — Меню паузы: слоты профиля, сохранение только в лагере, выход из игры

**Статус:** accepted
**Дата:** 2026-12-18
**Контекст:** существующее меню паузы (`PauseMenuController`) показывает только справку «Управление» и не имеет кнопок; `GamePauseState` и `EscapeInputRouter` уже управляют паузой/тактической паузой. `GameProfileService` и `ProfileFileStorage` сохраняют один активный профиль (`Profiles/<profileId>/profile.json` + backup), бой и позиции мира в профиль не входят; `GameProfileService.LoadProfile` не сохранял активный id и при ошибке сбрасывал recovery-состояние. Владелец 2026-12-18 запросил меню паузы с кнопками и подключением новой игры/сохранения/загрузки, настройки — заглушкой; выбрал несколько слотов сохранений, доступность профильных действий только в `BaseCamp` и «Выйти» как выход из игры.
**Решение:** слот сохранения = каталог профиля; список слотов читается с диска (валидный `profile.json`, при повреждении — backup с пометкой; битые/чужие/временные каталоги пропускаются). «Сохранить» пишет текущий слот через `CampProfileCaptureService.SaveNow()`; «Загрузить» показывает список, загружает выбранный слот с сохранением активного id и перезагружает `BaseCamp`; «Новая игра» создаёт слот «Кампания N» или перезаписывает выбранный слот (id/имя сохраняются, старая версия — в backup); удаление доступно только для не-текущего слота с подтверждением. Профильные действия активны только при наличии сценового `CampProfileCaptureService` (`BaseCamp`), иначе кнопки заблокированы с пояснением. Перед перезагрузкой после load/new game пауза и тактическая пауза сбрасываются, `Time.timeScale = 1`; ошибка загрузки не меняет активный профиль/recovery. «Настройки» — подэкран-заглушка; «Выйти из игры» — подтверждение и `Application.Quit` (в редакторе — остановка Play Mode). Бой, позиции и главное меню в пакет не входят.
**Отвергнутая альтернатива:** полноценное сохранение боя/позиций или отдельное главное меню — крупные отдельные системы вне запроса; сохранение только `GameProfileService.SaveNow()` без capture-сервиса — потеряло бы здоровье/инвентарь/технику; фиксированные числовые слоты — потребовали бы миграции существующих профилей и второго источника соответствия слот↔профиль; `Esc`, закрывающий паузу раньше вложенного экрана, — потеря контекста подтверждения.
**Доказательство:** план `_Docs/plans/PauseMenu_SaveSlots_Plan_2026-12-18.md`; отчёт `_Docs/reports/PauseMenu-Report.md`; тесты `ProfileSlotsTests`, `PauseMenuPlayModeTests`, `EscapeInputRouterPlayModeTests`, Long-сценарий `BaseCampLegacyIntegrationPlayModeTests`; артефакты gate — в отчёте и `_Docs/CURRENT_STATE.md`.
**Пересмотреть, если:** понадобится сохранение боя/позиций, выбор фиксированных слотов или переименование, отдельное главное меню/стартовый экран, либо сохранение в сценах вне лагеря.

## ADR-0009 — Run/Sprint NotReady: единая поза переноски рук, переработка muscle-кривых и отвязка веса Aim-слоёв от LOD

**Статус:** accepted
**Дата:** 2026-12-18
**Контекст:** разбор Run/Sprint (`_Docs/plans/RunSprint_Loop_Animator_Fix_Plan_2026-12-17.md`): коммит `db361faa` превратил кривые правой руки/кисти в `Run_F.anim`/`SprintFwdLoop.anim` в незамкнутые рампы (скачки на стыке петли 0.325/0.344 у `Right Arm Down-Up`, 0.108/0.141 у `Right Arm Front-Back`, IK-цели до 0.129) — правая рука дёргалась раз в цикл; торс/ключицы/голова были за согласованными порогами (Run: боковой наклон до -0.503 односторонне, twist ±0.81, плечи 0.80; Sprint: Spine LR ±0.196, голова 0.699, плечи 0.83, левая рука машет при IK 1.0); на VeryFar LOD `Aim_Point_U90-D90`/`AimPitchTorso` не гасились при Run/Sprint из готовой позы (`TryBeginAim` не открывается); Sprint в `AnimatorHandIk` шёл как `Hold` (левая IK 0.9) вместо `SoftHold` (1.0). Владелец выбрал: оружие в руках, руки почти без размаха; левая IK 1.0 в Run и Sprint; пороги §5 плана; LOD-баги чинить.
**Решение:** (1) В `Run_F`/`SprintFwdLoop` руки/предплечья/кисти/пальцы/ключицы — константы позы переноски `Walk_F_Loop`/`Rifle Idle`, `RightHandT/Q` — константы Walk; торс/голова центрируются/масштабируются в пороги; все кривые кроме `RootT.z` замыкаются и пересчитываются на периодические C1-наклоны; `RootT.x` обнуляется; `RootT.z`, длительности, события и GUID сохраняются. Правка выполняется идемпотентным Editor-скриптом `RunSprintLoopClipRework` по muscle-кривым (`SetEditorCurve`), без DCC-ретаргета. (2) `UnitWeaponAiming.FadeStationaryAimOverlay` гасит веса Aim/AimTorso каждый кадр при fast-lock/Run/Sprint/`NotReady` до гейта `TryBeginAim` (работает на всех LOD, включая VeryFar; reload/throw/rocket удерживают слой; в покое при нулевых весах — ранний выход). (3) `UnitWeaponReadyHandsLayer` помечает `Aim|Weapon` dirty на Begin/End fast-move. (4) `AnimatorHandIk` считает Sprint как `Running` (`SoftHold`, левая IK 1.0). (5) `Magazine_Loading_Hands.defaultWeight = 0`.
**Отвергнутая альтернатива:** пересъёмка/ретаргет в Blender (дрейф humanoid-кривых, потеря калибровки скоростей 4.69/5.88 м/с, неточная повторяемость); просто вернуть константы до `db361faa` без унификации с `Walk_F_Loop` (в Sprint кисть/пальцы и поза руки не совпадали с Walk — рваные переходы между клипами); чинить только правую руку (торс/ключицы/голова остаются за порогами, левая рука в Sprint конфликтует с IK); обходить VeryFar-заморозку через принудительный `TryBeginAim`/Force (открывает тяжёлое прицеливание на VeryFar вместо дешёвого затухания весов).
**Доказательство:** `Assets/_Tests/EditMode/RunSprintClipAuditTests.cs` (5/5, включая `SampleAnimation`-стык относительно `Hips`, порог 1.5×), `Assets/_Tests/PlayMode/RunSprintLayerProbePlayModeTests.cs` (3/3: Near-steady слои/IK, Normal+Far HipFire→Run/Sprint, VeryFar HipFire→Run/Sprint; все 9 слоёв, допуск 0.001), красные прогоны `TestResults/gate/red-run-sprint-audit-final`/`red-run-sprint-probe-final`, полный gate `TestResults/gate/20261218-184443/summary.json` (EditMode 836/836, PlayMode 335/335, `success=true`), перф-бриф `hot` (baseline HEAD → after в пределах шума, `_Docs/PERF_LOG.md`), `_Docs/reports/RunSprintLoopFix-Report.md`.
**Пересмотреть, если:** после ручной визуальной приёмки поза переноски `Walk_F_Loop` на торсе Run/Sprint смотрится высоко/неестественно (тогда подстраиваются только константы рук без смены подхода); меняется контракт Run/Sprint (например, возврат ready-бега) или пороги §5; появляются новые тяжёлые требования к Run/Sprint-циклам.
