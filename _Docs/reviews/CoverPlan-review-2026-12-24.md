# Ревью: план блока 3.2 «Узкие места, укрытия, помещения, двери и окна»

**Дата:** 2026-12-24
**Ревьюер:** субагент `reviewer` (read-only, свежий контекст)
**Предмет:** пересобранный план `_Docs/plans/NarrowPlaces_Cover_Plan_2026-12-23.md`, `_Docs/design/Level_Assembly_Guide.md` (§9), `_Docs/OPEN_ITEMS.md`, ссылки в `_Docs/README.md`, `_Docs/process/Navigation.md`, `_Docs/plans/Roadmap_2026-12-12.md`, `_Docs/CURRENT_STATE.md`, `_Docs/SESSION_LOG.md`.
**Первый проход:** `NEEDS_WORK` (3 блокера, 6 major, 5 minor). Ниже — находки и внесённые правки.
**Второй проход (после правок):** `PASS_WITH_MINOR`; остаточные 2 minor внесены: (1) шапка `_Docs/plans/Roadmap_2026-12-12.md` обновлена на пересобранный план (старая строка помечена исторически); (2) в §7.1 добавлены `CoverSlotLog.cs`, `CoverSlotPhase`, `CoverReservationReason`, `UnitActionLog.CoverState` и предупреждение о конфликте имён новых `CoverSlot*` с legacy-`CoverSlotLog`/`CoverSlotPhase`. Повторный (третий) проход не запускался.

**Дополнение 2026-12-24 (после ревью):** владелец добавил анимацию `Assets/Animations/New/Crouch_Hide.anim` (untracked, не подключена); ссылки/статус внесены в план и руководство (§9), в план добавлен §12 «Нагрузка и ленивость реализации» (главный риск — ghost-рендер 1/10/24; покоя не затрагивает). Ревью этого дополнения не запускалось.

## Блокеры

| # | Находка | Правка |
|---|---|---|
| B1 | §7.1 удалял файлы, в которых лежат общие символы для kept-кода: `CoverRegionId` (`LegacyCoverCandidate.cs`), `CoverCornerOrientation` (`CoverType.cs`), `CoverSpatialMath`/`CoverSurfaceMerge`/`CoverOpeningGeometry`/`CoverCornerGeometry` (нужны `ProtectionZoneGenerator`), `CoverPeekTypes` (`ICoverLeanExecutor`/`UnitSpineLeanExecutor`), `CoverMovementLeanContract` (`TacticalMovementOverlay`) | §7 переписан на **посимвольный аудит**: общие символы явно вынесены в kept/extract-список; удаление только candidate-only частей после переноса; общие файлы не удаляются целиком; чекпоинт «вынести общие символы до удаления» |
| B2 | Ложная посылка «legacy-кандидаты мертвы, зонный путь активен»; `UnitAIController` вызывает legacy-оверлеи в не-зонных состояниях, `CombatArena`/`EnemyAITestArena` имеют `EnableZoneTacticalIntegration=0`; `TacticalWorld.EnsureRuntime` создаёт старые доски; старый `TrySelectZone` выбирает ближайший `Wall` к текущей позиции, а не к концу маршрута; удаление legacy в этапе 3 ломает stage-4-зависимости | §1/§4/§7/§10: зафиксировано фактическое состояние (legacy не мёртв; зонный путь активен только в сценах с флагом и только для Enemy Attack/Defense; правило «конец маршрута» — новое требование, не старое поведение); удаление legacy и старого зонного/peek-слоя перенесено **в этап 4** одновременно с миграцией `UnitAIController`/`TacticalMovementOverlay`/всех сцен; в этапе 3 — только калибровка и (при наличии) удаление символов без потребителей |
| B3 | Модель слотов/Peek-Hide названа, но не определена геометрически (число слотов, Anchor/Peek/Hide, стойка/PeekKind, exposure, валидация, `HidePoseId`) | Добавлен §3.1: слоты 0..N по длине/ширине, `SlotOrdinal`, Anchor/Facing для Wall/Corner/Obstacle/Opening/Window, приоритет `PeekKind` (угол → боковой, окно/проём, `CrouchOver`, `OverTop` только стоя), `ObservationPoint`/`MuzzlePoint`, `HideState.Position/Stance/HidePoseId/Exposure=Hidden` без `PeekKind`, проверки NavMesh/clearance/скрытия, сторона угла/правая при равенстве, матрица тестов; `D-14` учтён |

## Major

| # | Находка | Правка |
|---|---|---|
| M1 | Не описан путь ПКМ/прибытия игрока (`RtsUnitSelectionManager`/`RtsUnitMember`/`GroupMoveSession`/`UnitClickToMove`; Player cover выключен; конфликты с move-preview/double-click/Shift/quick-rotate/route-меню) | §4.2: точки интеграции, отдельный `PlayerCoverOrderController`, приоритет укрытия, кэшированные `Preview`-слоты, сохранение прежних механик и тесты комбинаций; §6 этап 4 дополнен задачами |
| M2 | Призрак не специфицирован под экипированных/анимированных юнитов | §5: презентационный клон/пул только визуальных компонентов, отключение/удаление игровых компонентов до активации, исключение из выделения/зрения/физики, поза через параметры/пресет `PeekState` без игровых `Update`, пул по сигнатуре (модель+экипировка+оружие), PlayMode-тест двух юнитов с разным оружием |
| M3 | Неполный жизненный цикл cache/registry и перебейка (`GeometryVersion=1`, `ReplaceZones` не меняет версию) | §4.1: таблица состояний `Free/Preview/Reserved/Occupied` с TTL/сессиями/переходами; срок хранения committed-кэша; инвалидация; preview-сессия; §4/§10: монотонный `GeometryVersion`/инкремент при bake и сброс новых кэшей/резервов |
| M4 | Нет владельца/жизненного цикла новых сервисов, feature-flag, ленивости/hover-hook | §4/§5: владелец `TacticalWorld.EnsureRuntime`/`CoverSystemHost`, флаг `UseNewCoverSlots`, ленивое построение индекса, события из `RtsUnitSelectionManager`/InputSystem без нового `Update`, idle-тест |
| M5 | `CURRENT_STATE`/`SESSION_LOG` не отражали пересобранный план и `Q-04` | Обновлены после правок (см. ниже), `Q-04` закрыт в `OPEN_ITEMS` |
| M6 | Нет `HidePoseId` в контракте; `D-14` не перенесён | `HideState.HidePoseId` добавлен в §3/§3.1; `D-14` отражён в §3/§10/§9 (OverTop только стоя; low-cover Peek — Crouch aim, не Crouch_Overhead) |

## Minor

| # | Находка | Правка |
|---|---|---|
| m1 | Ссылки `Q-03`/`Q-05` на старые §2/§5; несогласованный гейт `Q-03` | `OPEN_ITEMS` ссылки → §3/§6/§9 и §6 (этап 5)/§9; гейт: владелец подтверждает Q-03 до калибровки машин, матрица — финальное подтверждение |
| m2 | Руководство/README/Roadmap отставали; `HideState` ошибочно имел `PeekKind`/точку экспозиции | `Level_Assembly_Guide.md` обновлён (§9, ссылки), README/Roadmap/Current/Session обновлены; `HideState` без `PeekKind`/экспозиции |
| m3 | Ложное утверждение, что тесты пинят 426 зон | §10 исправлено: тесты пинят количества `ArenaCoverPiece`/типы, а не 426; этап 3 добавляет контракт количества/типов зон |
| m4 | Не учтён `D-14` (`Crouch_Overhead` 0,848) | Отражено в §3/§10: `OverTop` только стоя; будущая overhead/слепая стрельба из приседа не решена до исправления `D-14` |
| m5 | Нет матрицы миграции тестов/инструментов при удалении | §7.1: матрица keep/port/delete тестов, `TacticalAiWiringInstaller`/`TacticalAiValidator`/`CoverTestArenaBuilder` (`CoverOccupancyBoard`-хосты), сцены/префабы |

## Проверки после правок
- `Tools/check-docs.ps1` — OK (будет перепроверено после обновления журналов/ревью); Unity/тесты не запускались (правки только документация).
