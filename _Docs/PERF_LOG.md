# Журнал попыток оптимизации (`PERF_LOG`)

> Append-only. Записывается **каждая** попытка оптимизации, включая откатанные: чтобы следующая сессия/агент не повторяла мёртвые идеи.
> Правила замеров и полосы риска — `_Docs/process/PerformancePolicy.md`.
> Нейтральный результат (в пределах шума) = откат. Ухудшение или красный тест = откат.

## Формат записи

| Дата | Пакет / идея | Метрика и сценарий (конфиг, машина, сборка) | Baseline → результат | Вердикт | Почему / ссылка |
|---|---|---|---|---|---|

## Записи

| Дата | Пакет / идея | Метрика и сценарий | Baseline → результат | Вердикт | Почему / ссылка |
|---|---|---|---|---|---|
| 2026-12-17 | Review-fix `219d079d`: предвычисленные маршруты `UnitPoseResolver` и безстрочные переходы `UnitAnimatorWeaponMode` (убраны интерполяция qualified path, `Animator.StringToHash` по строке, `Substring`, debug-интерполяция при выключенном логе) | EditMode batchmode `-nographics`, `UnitPoseResolverTests.ResolveBasePose_RepeatedInputs_DoesNotAllocate`: 1000 вызовов `ResolveBasePose` с чередованием 5 входов, замер `GC.GetTotalMemory(false)` вокруг цикла (прогрев 100 вызовов до замера) | 94 208 B → 0 B (красный прогон `TestResults/gate/20261217-195828`, зелёный `20261217-195942`/`20261217-200256`) | keep | Аллокации на смене позы убраны; поведение и хэши маршрутов покрыты тестами; `UnitPoseResolver.cs`, `UnitAnimatorWeaponMode.cs` |
| 2026-12-17 | Review-fix `219d079d`: стабильный idle и переходы `UnitAnimatorWeaponMode` на реальном Animator | PlayMode batchmode `-force-d3d11`, TestArena, armed-юнит: 60 idle-кадров без смены позы; 1000 повторных `ReplayLocomotionIdleCrossfade`; 200 переключений `WeaponStandIdle` с `ReplayLocomotionIdleCrossfade`; замер `GC.GetTotalMemory(false)` вокруг синхронных циклов; счётчик `CrossFadeRequestCount` | Idle: crossfades=0, 1000 повторов = 0 B; переходы: 200 вызовов → requests=100, allocated=0 B (`TestResults/gate/20261217-200428`) | keep | Idle- и аллокационное доказательство hot-path; `UnitAnimatorWeaponModePerformanceTests.cs`; baseline по переходам отдельно не снимался — до фикса аллокации подтверждены красным EditMode-тестом resolver |
