# Навигация «задача → что читать»

**Назначение:** таблица маршрутизации; правила входа — `AGENTS.md` §1; карта документации — `_Docs/README.md`.

| Задача | Читать в первую очередь |
|---|---|
| Зрение, восприятие, `VisionService`, LOS, динамические препятствия | `_Docs/design/VisionService_Contract_2026-12-18.md`; `_Docs/plans/VisionService_Plan_2026-12-18.md`; `_Docs/plans/VisionService_Closure_Plan_2026-12-21.md` (остаток 3.1); код `Assets/_Scripts/Unit/Vision/`, тесты `Vision*Tests` |
| Укрытия, узкие места, `CoverTestArena`, слоты `Peek`/`Hide`, призрак (включая все перемещения), `ПКМ-клик`/`ПКМ+drag`, fallback, выбор/занятие/позиционирование, машины как укрытия | **Сначала контракт** `_Docs/design/CoverSlot_Orders_Contract_2026-12-24.md`; решения `ADR-0017` (`_Docs/DECISIONS.md`); `_Docs/plans/NarrowPlaces_Cover_Plan_2026-12-23.md` (пересобран 2026-12-24; §4.2, §6, §12; ревью `_Docs/reviews/CoverPlan-review-2026-12-24.md`); `_Docs/design/Level_Assembly_Guide.md` (§7, §9); `_Docs/OPEN_ITEMS.md` (`Q-03`/`Q-04` closed, `Q-05`, `D-14`); `_Docs/reports/CoverArena-Report.md`; `_Docs/Metrics/CoverArena/CoverArena-measurements-pose-heights.md`; код `Assets/_Scripts/Unit/AI/Tactical/` (`Cover/`, `ZonePosition/`, `World/`), `Assets/_Scripts/Editor/CoverTestArenaBuilder.cs`, `Assets/_Scripts/Unit/RtsUnitSelectionManager*.cs`; тесты `CoverTestArena*`, `ArenaCoverSpecTests` |
| AI юнитов: восприятие, укрытия, роли, ранги, выбор оружия, состояние/приказы | `_Docs/plans/Roadmap_2026-12-12.md`; архив: `_Docs/plans/archive/3_Combat_Chain_Rework_Plan_2026-12-10.md`, `_Docs/plans/archive/Vision_LOD_FOV_Peripheral_Plan_2026-12-02.md`; код `Assets/_Scripts/Unit/` |
| Отряды, формации, движение, маршруты, поворот/поза оружия | `_Docs/plans/archive/WorkPlan_2026-12-04_GroupMovement_FormationLayout_Rework.md`, `_Docs/plans/archive/WorkPlan_2026-12-04_Facing_Continuous_Arbitration.md`, `_Docs/plans/archive/WorkPlan_2026-12-03_WeaponHold_Layer_Suppression.md`; тесты `GroupFormation*Tests`, `Squad*Tests`, `AIUnit*Tests` |
| Камера (RTS/fly/лагерь) | `Assets/_Scripts/Camera/`, `Assets/_Scripts/Camp/CampCinematicCameraController.cs`; `RtsCameraRigTests`, `CampCinematicCameraPlayModeTests` |
| BaseCamp, профиль, инвентарь, подготовка миссии | `_Docs/plans/BaseCamp_Profile_Concept_Plan_2026-12-14.md`; код `Assets/_Scripts/Camp/`, `Profile/`, `Inventory/`, `UI/` |
| Оружие, дальности, урон, баланс | `_Docs/plans/Weapon_Range_Report_System_Plan_2026-12-14.md`; `Tools/*combat*balance*.py`, `Tools/weapon_range_catalog.py`; код `Assets/_Scripts/Shooting/`, `Combat/`, `Unit/` |
| Здоровье, взрывы, техника, аудио (история и контракты) | `_Docs/plans/archive/Health_Damage_Rework_Plan_2026-12-13.md`, `_Docs/plans/archive/Combat_Audio_Silence_Fix_Plan_2026-12-13.md`, `_Docs/plans/archive/AI_Weapon_Choice_Grenades_TestArena_Plan_2026-12-13.md`; код `Health/`, `Vehicle/`, `VehiclePhysics/`, `Audio/` |
| Проверки, gate, лок, производительность | `AGENTS.md` §3–§4; `_Docs/process/TestTierPolicy.md`; `_Docs/process/ProjectCoordination.md`; `_Docs/process/PerformancePolicy.md`; `_Docs/Metrics/README.md` |
| Аудит механик, замеры, узкие места, `PerfBench` | `_Docs/PERFORMANCE_AUDIT.md`; `_Docs/plans/PerformanceAudit_Plan_2026-12-22.md`; `_Docs/process/PerformancePolicy.md`; `Tools/perf-audit.ps1` (`-Check`); код `Assets/_Scripts/Perf/PerfBenchRunner.cs`, `Assets/_Scripts/Unit/Debug/PerfDiag*` |
| Новая идея/механика | `_Docs/ideas/ideas.md` → после обсуждения переносится в `_Docs/plans/` или контракт в `_Docs/design/` |
| История, доказательства, факты | `_Docs/plans/archive/`, `_Docs/reports/`, `_Docs/reviews/`, `_Docs/Metrics/` |
| Открытые вопросы, долги, замеры | `_Docs/OPEN_ITEMS.md`; текущий снимок — `_Docs/CURRENT_STATE.md` |
