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
