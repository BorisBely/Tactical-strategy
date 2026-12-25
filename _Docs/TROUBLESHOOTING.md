# Журнал ошибок и ловушек (`TROUBLESHOOTING`)

> Append-only. Каждый нетривиальный баг/ловушка: симптом → причина → фикс → тест-фиксатор, чтобы не наступить повторно.

## Формат записи

```markdown
## YYYY-MM-DD — Краткое имя

- **Симптом:**
- **Причина:**
- **Фикс:**
- **Тест-фиксатор / доказательство:**
- **Статус:** open | closed
```

---

## 2026-12-17 — `opencode.json` отсутствовал в репозитории

- **Симптом:** конфигурация opencode (инструкции, права на опасные git-команды, MCP Unity) не воспроизводилась на другой машине; файла `opencode.json` в корне не было.
- **Причина:** путь `/opencode.json` был указан в `.gitignore`.
- **Фикс:** строка `/opencode.json` удалена из `.gitignore`; `opencode.json` создан и версионируется (ADR-0001, ADR-0003).
- **Доказательство:** `opencode.json`, `.gitignore`, `Tools/check-docs.ps1`.
- **Статус:** closed

## 2026-12-17 — `Tools/gate.ps1` не запускается при открытом Unity Editor

- **Симптом:** `Tools/gate.ps1` запускает `Unity.exe -batchmode`, но процесс сразу завершается с кодом 1, `test result XML not found` (`summary.json` с `success=false`).
- **Причина:** открытый Unity Editor на этом же проекте держит блокировку проекта; второй batchmode-инстанс не запускается.
- **Фикс:** закрыть Unity Editor перед запуском gate; EditMode и PlayMode запускать последовательно, артефакты проверять по XML/`summary.json`.
- **Тест-фиксатор:** повторный запуск `Tools/gate.ps1` при закрытом редакторе — см. `_Docs/CURRENT_STATE.md`.
- **Статус:** closed

## 2026-12-17 — Рантайм-логи редакторских утилит в `Assets/_Docs/Logs`

- **Симптом:** после переноса планов и источников из `Assets/_Docs` папка `Assets/_Docs` остаётся нужной проекту.
- **Причина:** редакторские утилиты пишут логи и отчёты в `Assets/_Docs/Logs/...` (константы в `PlayVerificationRunner`, `RecoilPlayBaselineProtocol`, `WeaponBalanceReportEditor`, `WeaponRecoilContractReportEditor` и др.); путь закрыт в `.gitignore` (`/Assets/_Docs/Logs/`).
- **Фикс:** `Assets/_Docs/Logs/` не удалять и не коммитить; документация проекта живёт в корневом `_Docs/`; `Assets/_Docs.meta` оставлен, чтобы Unity не создавал новый GUID папки.
- **Тест-фиксатор / доказательство:** `.gitignore` (`/Assets/_Docs/Logs/`, `/Assets/_Docs/Logs.meta`); `_Docs/README.md` §6.
- **Статус:** closed

## 2026-12-17 — `gate.ps1`: `changedTestFiles` пуст при изменённых тестах

- **Симптом:** полный `Tools/gate.ps1` (`20261217-133653`) при модифицированных тест-файлах WIP напечатал `Changed test files vs HEAD: none`, в `summary.json` — `changedTestFiles: []`.
- **Причина:** в `Tools/gate.ps1` стоит `$ErrorActionPreference = "Stop"`, а `git diff` в этом проекте пишет в stderr предупреждения `LF will be replaced by CRLF`; Windows PowerShell 5.1 превращает такой stderr в terminating error, его глотал `catch { }`, и список оставался пустым. В исходном voxel-проекте предупреждений не было, дефект проявился после адаптации.
- **Фикс:** в блоке сбора изменённых тестов и в `Tools/check-docs.ps1` (блок `git status`) локально включается `ErrorActionPreference = "Continue"` с восстановлением в `finally`; из вывода git берутся только строки (`-is [string]`), пустые отбрасываются.
- **Тест-фиксатор / доказательство:** `Tools/gate.ps1 -EditModeOnly -Filter GroupFormationLayoutTests` — `TestResults/gate/20261217-143355/summary.json`: `changedTestFiles` = `Assets/_Tests/EditMode/BaseCampSceneTests.cs`, `Assets/_Tests/PlayMode/CampCinematicCameraPlayModeTests.cs` (WIP владельца), EditMode 19/19 passed, exit 0.
- **Статус:** closed

## 2026-12-17 — Полный PlayMode gate долгий и оставляет большой XML/лог

- **Симптом:** полный `Tools/gate.ps1` (`20261217-133653`) шёл ~54 минуты (PlayMode 13:37:51–14:31:12); `playmode.xml` ~10.8 МБ, `playmode.log` ~15 МБ; EditMode при этом прошёл за ~1 минуту.
- **Причина:** PlayMode-тесты `FacingBoneMatrixDiagnosticsTests`/`FacingContinuityTests` долгие и пишут много диагностических логов (в XML попадает вывод тестов), плюс параллельный Unity-прогон на другом проекте отнимал CPU.
- **Фикс/обход:** закладывать время на полный PlayMode gate; не запускать параллельно с другими тяжёлыми Unity-прогонами; для быстрых проверок использовать `-Filter` или `-EditModeOnly`; артефакты не коммитить целиком (baseline XML — в `_Docs/Metrics/baseline/`, логи — в `TestResults/`, gitignored).
- **Тест-фиксатор / доказательство:** `TestResults/gate/20261217-133653/summary.json`; копии XML — `_Docs/Metrics/baseline/`.
- **Статус:** closed (документированная ловушка)

## 2026-12-18 — `AnimationClip` muscle-кривые: переиспользование `Keyframe` и `SetKey*TangentMode(Free)` пересчитывает наклоны

- **Симптом:** после переработки `Run_F.anim`/`SprintFwdLoop.anim` через `AnimationUtility.SetEditorCurve` записанные в/из наклоны ключей не совпадали (изломы до 10.8/с сохранялись), хотя в коде `inTangent = outTangent = slope`; при чтении `GetKeyLeftTangentMode` показывал `Free`.
- **Причина:** `Keyframe[]` из `curve.keys` унаследовал внутренний `tangentMode` исходных кривых; `AnimationUtility.SetKeyLeft/RightTangentMode(curve, i, Free)` на таком массиве пересчитывает наклоны по авто-правилам (tangentMode в YAML становился 1, авто-наклоны). Свежие `new Keyframe(time, value, inTangent, outTangent)` без вызова `SetKey*TangentMode` сохраняют заданные наклоны (tangentMode 0, inSlope == outSlope при чтении и после импорта).
- **Фикс:** в `Assets/_Scripts/Editor/RunSprintLoopClipRework.cs` кривые собираются только из новых `Keyframe(time, value, inTangent, outTangent)`; `SetKeyLeft/RightTangentMode` не вызываются.
- **Тест-фиксатор / доказательство:** `RunSprintClipAuditTests.CyclicCurves_HaveNoTangentKinksOrSeamBreaks` (макс. излом 0.000/с после фикса), `TestResults/gate/p3-run-sprint-audit2/editmode.xml` 5/5.
- **Статус:** closed

## 2026-12-18 — Параллельный batchmode Unity на том же проекте выходит с exit=1 и обрезанным логом

- **Симптом:** запуск `Tools/gate.ps1` или прямого `Unity.exe -batchmode -runTests ...` завершается за 2–3 с с кодом 1; `editmode.log` ~1 КБ, обрывается на «Successfully changed project path… Exiting without the bug reporter».
- **Причина:** в этот момент на том же проекте уже работал другой batchmode-инстанс Unity (параллельная задача/агент); второй экземпляр не получает проект и выходит до инициализации. Похоже на ловушку с открытым Editor, но процесс Editor может отсутствовать — виден только короткоживущий `Unity.exe`.
- **Фикс:** перед запуском убедиться, что процессов `Unity.exe` нет (подождать 3–5 с стабильного отсутствия), не запускать два прогона параллельно; ошибочный ранний выход распознавать по размеру лога/отсутствию XML.
- **Тест-фиксатор / доказательство:** артефакты `TestResults/gate/p2-run-sprint-probe`, `p3-run-sprint-probe`, `p3-run-sprint-audit2` (успешные после ожидания) и `TestResults/gate/20261218-001737/summary.json` (полный gate после освобождения проекта).
- **Статус:** closed (документированная ловушка)

## 2026-12-18 — `InventoryPanelView.RepaintFromSlotList`: переактивация заголовков групп на каждый repaint даёт ~135 КБ аллокаций

- **Симптом:** после снятия пагинации и кэша каталога repaint 106 предметов всё равно давал ~135 КБ heap-delta на вызов (`GC.GetTotalMemory(false)`, `MissionPrepAvailableEquipmentPerformanceTests`), хотя `SetItem` по слотам и `RebuildContentLayout` давали 0 B.
- **Причина:** `ApplyAvailableEquipmentGroupHeaders` перед каждым repaint вызывал `HideAvailableGroupHeaders` (`SetActive(false)` всем заголовкам), а затем `InventoryPanelSectionHeader.Ensure` снова делал `SetActive(true)`; для ~20 TMP-заголовков это запускало `OnDisable`/`OnEnable` (подписки и перестройка TMP) на каждый repaint.
- **Фикс:** не скрывать активные заголовки группами; кэшировать `InventoryPanelSectionHeader` по индексу enum в `m_GroupHeaders`/`m_GroupHeaderUsed`, активировать только недостающие и деактивировать только ставшие ненужными; в `Ensure` пропускать `Configure`/`SetActive`, если заголовок уже активен с тем же ключом и меткой.
- **Тест-фиксатор / доказательство:** `MissionPrepAvailableEquipmentPerformanceTests.AvailableList_FullCatalogRepaintMeasurements` — alloc/repaint 135 КБ → 9 420–9 830 B (`TestResults/gate/20261217-231850`, `232053`, `232228`, `20261218-210812`); `InventoryPanelView.cs`, `InventoryPanelSectionHeader.cs`.
- **Статус:** closed (документированная ловушка)

## 2026-12-18 — `InventoryPanelView.RepaintFromSlotList`: слот из пула сохраняет старый sibling index и ломает порядок списка

- **Симптом:** после смены фильтра `Mods → off` (рост списка 39 → 106) порядок определений в `AvailableEquipmentPanel.Slots` не совпадал с порядком каталога, заголовки групп вставали не к своим группам; тест порядка падал (`Expected: same as Item_... But was: ...`).
- **Причина:** `TakeFromPool()` возвращает неактивный слот, который остался ребёнком `Content`; `SetParent(m_SlotsContainer, false)` в того же родителя не переносит его в конец, слот реактивируется на старом sibling-индексе (в пул он попадал в обратном порядке из цикла рециклинга). `RefreshSlotsFromHierarchy()` строит `m_Slots` по иерархии, поэтому порядок данных (`m_SpawnedSlots`) и отображаемый порядок расходились.
- **Фикс:** в `RepaintFromSlotList` для каждого активного слота в порядке данных вызывается `cell.transform.SetAsLastSibling()` до `RefreshSlotsFromHierarchy()`; заголовки/слоты далее упорядочиваются `ApplyAvailableEquipmentGroupHeaders`.
- **Тест-фиксатор / доказательство:** `MissionPrepAvailableEquipmentPerformanceTests.AvailableList_FilterSwitch_ReusesPooledSlots` сравнивает `Slots[i].Data.Definition` с ожидаемым порядком `BuildSlotList`/`FilterInPlace`; `MissionPrepSquadBoardPlayModeTests.AvailableColumn_FilterUsesSharedChromeAndFullListWithoutPager` проверяет точный список/порядок активных `AvailGroup_*`. Красный `TestResults/gate/20261218-210633` (0/1, mutation без `SetAsLastSibling`) → зелёный `20261218-210718` (5/5) и полный gate `20261218-210812`.
- **Статус:** closed (документированная ловушка)

## 2026-12-19 — Выброс одноразового гранатомёта: на земле остаётся только `polySurface801`

- **Симптом:** после выстрела/выброса одноразового визуал трубы пропадает, виден только один маленький элемент; на РПГ-7 поведение ракеты в трубе при этом нормальное.
- **Причина:** fallback `RocketLauncherVisualUtility.ApplyLoadedRocketVisual()` искал подстроки `Rocket`/`Missile` в именах дочерних объектов. У `Equipped_DisposableLauncher.prefab` нет `RocketSocket`, а меши называются `SM_Wep_RocketLauncher_01`, `SM_Wep_RocketLauncher_Handle_01`, `SM_Wep_RocketLauncher_Handle_02` — при `ApplyLoadedRocketVisual(..., false)` в `UnitDisposableLauncherHandler.DiscardLauncherVisual()` и сразу после выстрела в `UnitRocketLauncherOrderController.TrySpawnProjectile()` скрывались все три, оставался только `polySurface801`. Тот же substring-поиск был в редакторском `RocketLauncherEquippedIkSetup.EnsureRocketSocket()`.
- **Фикс:** `RocketLauncherVisualUtility.IsRocketPartName()`/`ContainsStandaloneToken()` — `Rocket`/`Missile` матчатся только как отдельный токен (границы — не буквы/цифры); общий helper используется runtime-fallback и редакторским setup. `SM_Wep_RPG_Rocket_01` по-прежнему скрывается без заряда, `SM_Wep_RocketLauncher_*` — нет; префабы не менялись. Дополнительно `UnitDisposableLauncherHandler.DiscardLauncherVisual()` активирует корень перед отвязкой/физикой: `ApplyVisualLod` мог выключить hand-визуал по дистанции, и без этого выброшенная труба оставалась бы неактивной (невидимой, `Rigidbody` не симулируется).
- **Тест-фиксатор / доказательство:** `RocketLauncherVisualUtilityTests.Disposable_ApplyUnloaded_KeepsAllLauncherMeshPartsVisible` и `Rpg7_ApplyLoadedState_TogglesRocketSocketAndKeepsBodyVisible`, `RocketLauncherAlignmentPlayModeTests.Disposable_PointOrderFiresOnceAndAlwaysRemovesLauncher` (полный визуал `activeInHierarchy` + `Rigidbody`); красный `TestResults/gate/20261219-002847` → зелёный `20261219-003237`, targeted зоны `20261219-003430` (12/12, long=6), ревью-правки красный `20261219-014209` → зелёный `20261219-014340` → полный gate `20261219-014722` (842/842, 360/360, long=145).
- **Статус:** closed (документированная ловушка)

## 2026-12-25 — Выброс/лут оружия: коллайдер не совпадал с визуалом

- **Симптом:** выброшенный после выстрела одноразовый гранатомёт при падении выглядит наполовину проваленным в землю; похожие проблемы у лут-префабов остального оружия.
- **Причина:** `UnitDisposableLauncherHandler.EnablePhysics` добавлял ручной `BoxCollider` `0.25×0.25×0.9` с центром `(0,0,0.2)`, а модель имеет локальные габариты ~`0.24×0.34×1.44` со смещённым центром — хвост трубы и нижняя рукоятка оказывались вне коллайдера. `UnitEquipment.EnsureDetachedWeaponCollider` переносил мировой AABB в локальный бокс (ломается на повёрнутом корне). В лут-префабах 22 из 24 стрелковых моделей использовали шаблонный бокс `0.22×0.12×0.28` от магазина, у RPG-7/одноразового габариты были заданы вручную и тоже не совпадали.
- **Фикс:** `WeaponVisualBoundsUtility` считает локальные габариты активных `MeshRenderer`/`SkinnedMeshRenderer` по `Renderer.localBounds` в пространстве корня и подгоняет единственный корневой `BoxCollider` (`FitBoxCollider`, padding 0.01). На него переведены `UnitDisposableLauncherHandler`, `UnitEquipment`, билдеры лут-префабов (`AkPlatformWeaponsBuilder`, `M4PlatformWeaponsBuilder`, `StandaloneWeaponsBuilder`, `Ak47PreparedContentBuilder`, `SvdSniperContentBuilder`, `RocketLauncherContentBuilder`, `WorldPickupPrefabBuilder`, `AkPlatformContentBuilder`) и `EquipToLootVisualSync`. Привязанные `DropWorldPrefab` пересчитаны штатным проходом `WeaponDropColliderMaintenance.FitAllWeaponDropPrefabs` (меню `Tools/Polygone/Prefabs/Fit Weapon Drop Colliders`); меши, пивоты, позы и ссылки не менялись.
- **Тест-фиксатор / доказательство:** `WeaponDropColliderTests` проверяет все привязанные `DropWorldPrefab` оружия на охват видимых мешей, совпадение центра и отсутствие заглушек; `WeaponDropPhysicsPlayModeTests` проверяет реальный выброс одноразового и падение лут-дропа AK/M4/RPG/одноразового без клиппинга. Targeted `TestResults/gate/20261225-125902`: EditMode 2/2, PlayMode 2/2; существующие `RocketLauncher` targeted `20261225-130127`: EditMode 2/2, PlayMode 14/14.
- **Статус:** closed (документированная ловушка)

## 2026-12-25 — Наведение выкручивает оружие в кисти (ствол уходит назад)

- **Симптом:** при наведении живого юнита на цель ствол/оружие в кисти выкручивалось вплоть до направления назад, особенно при беге, наклоне и высоких углах; визуал оружия переставал соответствовать позе и линии огня.
- **Причина:** `UnitWeaponAiming` при on-screen наведении писал `weaponRoot.localRotation` по `LookRotation` на цель поверх анимационного хвата — получался скрученный грип; `AnimatorHandIk` дополнительно вызывал коррекцию на IK-проходе; спина ориентировалась на цель без учёта фактического ствола, а `AimPitchTorso` анимации складывался с процедурным наклоном. При скиновом reset/`AlwaysAnimate` restore и замер были нестабильны.
- **Фикс:** `weaponRoot.localRotation` — authored-инвариант на экране (не пишется); анимация (`Aim_Point_U90-D90`, `AimPitchTorso`, `WeaponHold`) задаёт только позу/хват, `AimPitchTorso` для инфантерии отключён. `UnitWeaponAiming` измеряет фактический ствол (`EquippedWeapon.AimForward`) и считает intent/гейты; `UnitSpineHorizontalAim` в `LateUpdate` после анимации/IK доворачивает корпус (Q по `Spine_01/02/03`, clamped yaw 35°/pitch 70°, lean-first, restore pre-base при отсутствии reset, `NaturalBarrelYawOffsetDegrees` в `CombatBarrel`); рука — только ограниченный shortest-arc residual (`Hand_R`, ≤10°, min 2°, сглаживание 0.05 с). Offscreen fallback: если все рендереры невидимы и `Animator.cullingMode != AlwaysAnimate`, временно применяется старая look-at поправка к `weaponRoot.localRotation`; в PlayMode-тестах со спавном оружия выставлять `AlwaysAnimate`.
- **Тест-фиксатор / доказательство:** `SquadCombatTests.Aim_WeaponLocalInvariant_WithLean_AndBoundedWristResidual`, `AimSplitTorso_BarrelConverges_OnElevatedTarget`, `HipFire_UsesAimingSplitTorsoPitch`, `StationarySideTarget_TorsoTracksWithoutForcedPresentation`, `StationaryNormalLod_TorsoSmoothingDoesNotSkipFrames`; `FacingContinuityTests` (обновлённые torso-layer ожидания). Targeted PlayMode: `SquadCombatTests` 11/11 (`20261225-143341`), смешанный aim/facing/cover 31/31 (`20261225-143440`), rocket/suppression/SquadCombat 21/21 (`20261225-143726`), `FacingContinuityTests` 61/61 (`20261225-144318`); ручная приёмка и полный gate не проверялись (`D-20`).
- **Статус:** closed (код/тесты; ручная визуальная приёмка — `D-20`)
