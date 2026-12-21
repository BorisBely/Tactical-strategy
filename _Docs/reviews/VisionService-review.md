# Ревью пакета `VisionService` (независимый субагент `reviewer`, read-only)

**Дата:** 2026-12-21
**Область:** незакоммиченные файлы пакета `VisionService` (блок 3 §3.1) поверх `87a1409b`; посторонний WIP дерева вне области.
**Вердикт первого прохода:** `NEEDS_WORK` (блокеров нет; 6 major, 10 minor).
**Повторный проход:** не запускался (исправления major/minor внесены после ревью; см. ниже).

## Major findings и статус исправления
1. **Pending-пары (`VisionLink.Waiting`) могли стать «вечными» контактами; scope-сортировка могла дать ложную потерю.** Исправлено: `VisionLink.LastProbeSerial`/`WaitingSince`, `MarkWaiting(serial)`, `ApplyScanDelta(resolvePending)` разрешает pending только если пара реально пробовалась в этом eye-скане и цель активна; иначе шлёт `lost` и чистит связь; scope-свип pending не разрешает (`ApplyScanDelta(false)`); `CachedOrDefaultExposure` читает `TryPeekExposure` без валидации/мутации; `GetInvalidReason` проверяет `Waiting` до `!HasGeometry` (DirtyPending работает). Добавлен PlayMode-тест `WaitingPair_TargetDisabled_IsReportedLost_NoGhostObservation`.
2. **Occluder-трекер — небюджетная покадровая работа каждого объекта.** Исправлено: убран `VisionDynamicOccluder.LateUpdate`; единый статический список + `TickBudgeted(VisionServiceBudgetSettings.MaxOccluderChecksPerFrame` (дефолт 16) из `VisionService.LateUpdate` под бакетом `visionOccluderTrack`; в отчёте формулировка исправлена на «бюджетная порционная проверка», не «O(1)».
3. **Аллокации в `VisionOccluderGrid.Update` при движении.** Исправлено: `FillCells` в переиспользуемый `List<long>`, переиспользование массива клеток `Entry.Cells` (рост только при увеличении span), пустые occupant-списки не удаляются (переиспользуются), `OccupiedCellCount` ведётся счётчиком. Аллокации при движении в пределах прежнего span/cell-набора убраны.
4. **Неполная телеметрия/бакеты §3.9.** Исправлено: добавлены `PerfDiagBucket.VisionLinkValidate/VisionProbe/VisionOccluderTrack/VisionDeltaApply` (+Names), счётчики `ActiveLinks`, `LinksRemoved`, `PendingMaxWaitSeconds`, `PendingStarved`, `OccluderGridChanges`, `CorridorPairs/StepsTotal/StepsMax`; обёртки CPU-бакетов в валидации ссылки, пробе, трекере окклюдеров и применении дельты. Полный набор `used/frame, deferred, starved` в разрезе по кадрам не выводится в perf-лог (остаётся в телеметрии/существующих счётчиках `VisionRayBudget`/`VisionScanStats`).
5. **AC-8 idle не доказан тестом.** Исправлено частично: добавлен `VisionServiceIdlePlayModeTests` (90 кадров, изолированный наблюдатель: 0 лучей, 0 проб, 0 новых ссылок, 0 изменений occluder-сетки, 0 managed-аллокаций в steady state); при этом плановые дешёвые membership/RangeFov проходы в покое остаются по расписанию (нужны для обнаружения новых противников) — AC-8 в отчёте помечен «частично», статус плана/`CURRENT_STATE` уточнён.
6. **Нет финальной строки after ×3 в `PERF_LOG.md`.** Исправлено: добавлена строка после ×3 с медианами, вердиктом `keep (частично; разрыв D-13)`; метаданные `after-summary.json` обновлены (метрики сняты до post-review исправлений; повторный замер after не выполнялся).

## Minor findings и статус
- Мёртвый код: удалены `SortEyeCandidates`/`CandidateAngleDegrees`/`m_Sort*`, `c_MaxScopeLosPerScan`, `ShouldRefreshResolvedProfileForUpdateInternal`/`ShouldRefreshResolvedProfileForUpdate`, `EnsureDynamicOccluderInternal`; `Links.PruneNull()` вызывается в `RunVisionScan` с телеметрией `LinksRemoved`.
- Static/lifecycle: `VisionService.Update/LateUpdate/OnDestroy` проверяют `s_Instance == this`; `OnDestroy`/`ResetForTests` чистят сетки и кэш `TacticalTransparency`; убрана тавтологичная чистка в `RemoveStateAt`/`PruneDestroyed`.
- NearThreat: приоритет теперь назначается в `RunVisionScan` (selected → RecentlyLost → NearThreat по `DefaultCombatRelevanceMeters` → Normal).
- `bodyVersion` цели: `VisionCandidate.BodyVersion` заполняется из `UnitVision.BodyVersionInternal` и передаётся в `VisionLink`/`TryGetValid`; явная инвалидация сохранена.
- Dev-валидатор: `CollectUnregisteredMovable` дедуплицирует GameObject; добавлен EditMode-тест.
- `TacticalTransparency`: сброс кэша на `sceneLoaded` (BeforeSceneLoad hook), в `OnEnable/OnDisable` маркера и при сбросе сервиса.
- Артефакты/статусы: в отчёте отмечено, что EditMode/PlayMode quick summary — `partial: true`/`success: false` (EditMode-only/PlayMode-only), без единого combined `-Tier quick`; статус плана/`CURRENT_STATE` уточнён (задачи 1–5 выполнены, AC-8/AC-11 частично); добавлена строка о локе heavy-прогонов.
- Guard-пороги perf-теста: добавлены `ResolveCpuGuard` (грубые пороги по сценариям/числу юнитов) и `allocSyncScanBytes <= 4096`.
- Комментарий фасада `UnitVision` обновлён (фасад без сканирующего цикла); `VisibilityChecker` конфигурируется при регистрации состояния (`state.SyncChecker()` в `VisionService.Register`).

## Не проверено
- Повторный независимый проход ревью, `Tools/gate.ps1 -Tier full`, повторный after-замер после post-review исправлений (метрики §4 отчёта сняты до них), ручная приёмка Unity.

## Второй проход ревью (после исправлений)

**Вердикт:** `NEEDS_WORK` (блокеров нет); подтверждены фиксы pending-логики, occluder-трекера, аллокаций сетки, AC-8-теста; найдены:
- `WaitingSince` сбрасывался при `Pending`-ретрае → `PendingMaxWaitSeconds/PendingStarved` ~0. Исправлено: `TryGetValid` не инвалидирует `Pending`; `MarkWaiting` сохраняет `WaitingSince`; тест `BudgetExhaustion...` ждёт 0.6 с и проверяет `PendingMaxWaitSeconds>0.5`/`PendingStarved>0` (`20261221-023343` 7/7).
- Перф-метрика не включала `visionOccluderTrack`, новые бакеты/счётчики не печатались в лог. Исправлено: `visionCpu` включает `VisionOccluderTrack`; в лог добавлены `visionLinkValidate/visionProbe/visionOccluderTrack/visionDeltaApply`, `activeLinks/linksRemoved/occluderGridChanges/corridorPairs/corridorStepsTotal/corridorStepsMax/pendingMaxWaitSec/pendingStarved`; новая серия `after-final ×3` (`20261221-023419|023627|023835`, 3/3 каждая) и `after-final-*` артефакты.
- Документы отставали от post-fix метрик — обновлены (отчёт §4–8, `PERF_LOG`, `CURRENT_STATE`, `OPEN_ITEMS`, план, `ADR-0015`, `_Docs/Metrics/README.md`, `_Docs/README.md`).
- Minor: `OnGridCleared` перерегистрирует живые окклюдеры после очистки сетки; счётчики ссылок/окклюдеров обновляются при очистке/снятии; `MaxOccluderChecksPerFrame` покрыт тестом и reset-hook; stale-null наблюдение при уничтоженной цели форсирует дельту; AC-8 формулировка исправлена; `VisionDynamicOccluderGridTests` 10/10.
- `Tools/gate.ps1 -Tier full` пройден: `TestResults/gate/20261221-024101` — EditMode 903/903, PlayMode 377/377 (long=154), skipped 0, `tierIntegrity.verified=true`, `success=true`.

**Третий проход ревью не запускался**; после правок зелёные: EditMode 903/903 (`20261221-023258`/`020857`), PlayMode targeted 40/40 (`020928`), 7/7 (`023343`), after-final ×3 (3/3 ×3), full gate (`024101`).
