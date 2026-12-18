# Навигация «задача → что читать»

**Назначение:** полная таблица маршрутизации, краткая версия — `AGENTS.md` §3. Правила входа — `AGENTS.md`; карта документации — `_Docs/README.md`; процесс — `_Docs/process/PlanExecutionPolicy.md`.

| Задача | Читать в первую очередь |
|---|---|
| Зрение, восприятие, `VisionService`, LOS, динамические препятствия | `_Docs/design/VisionService_Contract_2026-12-18.md`; `_Docs/plans/VisionService_Plan_2026-12-18.md`; код `Assets/_Scripts/Unit/Vision/`, тесты `Vision*Tests` |
| AI юнитов: восприятие, укрытия, роли, ранги, выбор оружия, состояние/приказы | `_Docs/plans/Roadmap_2026-12-12.md`; архив: `_Docs/plans/archive/3_Combat_Chain_Rework_Plan_2026-12-10.md`, `_Docs/plans/archive/Vision_LOD_FOV_Peripheral_Plan_2026-12-02.md`; код `Assets/_Scripts/Unit/` |
| Отряды, формации, движение, маршруты, поворот/поза оружия | `_Docs/plans/archive/WorkPlan_2026-12-04_GroupMovement_FormationLayout_Rework.md`, `_Docs/plans/archive/WorkPlan_2026-12-04_Facing_Continuous_Arbitration.md`, `_Docs/plans/archive/WorkPlan_2026-12-03_WeaponHold_Layer_Suppression.md`; тесты `GroupFormation*Tests`, `Squad*Tests`, `AIUnit*Tests` |
| Камера (RTS/fly/лагерь) | `_Docs/plans/FreeFly_Camera_Rework_Plan_2026-12-14.md`; `Assets/_Scripts/Camera/`, `Assets/_Scripts/Camp/CampCinematicCameraController.cs`; `RtsCameraRigTests`, `CampCinematicCameraPlayModeTests` |
| BaseCamp, профиль, инвентарь, подготовка миссии | `_Docs/plans/BaseCamp_Profile_Concept_Plan_2026-12-14.md`; код `Assets/_Scripts/Camp/`, `Profile/`, `Inventory/`, `UI/` |
| Оружие, дальности, урон, баланс | `_Docs/plans/Weapon_Range_Report_System_Plan_2026-12-14.md`; `Tools/*combat*balance*.py`, `Tools/weapon_range_catalog.py`; код `Assets/_Scripts/Shooting/`, `Combat/`, `Unit/` |
| Здоровье, взрывы, техника, аудио (история и контракты) | `_Docs/plans/archive/Health_Damage_Rework_Plan_2026-12-13.md`, `_Docs/plans/archive/Combat_Audio_Silence_Fix_Plan_2026-12-13.md`, `_Docs/plans/archive/AI_Weapon_Choice_Grenades_TestArena_Plan_2026-12-13.md`; код `Health/`, `Vehicle/`, `VehiclePhysics/`, `Audio/` |
| Планирование, выполнение, ревью, приёмка пакета | `_Docs/process/PlanExecutionPolicy.md`; тиры тестов, каденция full и gate — `_Docs/process/TestTierPolicy.md` |
| Координация двух проектов, общий лок, heavy/light | `_Docs/process/ProjectCoordination.md`; `AGENTS.md` §2 |
| Производительность, оптимизация, бюджеты, метрики | `_Docs/process/PerformancePolicy.md`, `_Docs/Metrics/README.md`, `_Docs/PERF_LOG.md` |
| Новая идея/механика | `_Docs/ideas/ideas.md` → после обсуждения переносится в `_Docs/plans/` или контракт в `_Docs/design/` |
| История, доказательства, факты | `_Docs/plans/archive/`, `_Docs/reports/`, `_Docs/reviews/`, `_Docs/Metrics/` |
| Ведение документации, свежесть, аудит | `_Docs/README.md`; `_Docs/process/Navigation.md` |
| Стиль C#/Unity | `AGENTS.md` §11 |
| Открытые вопросы, долги, недостающие замеры | `_Docs/OPEN_ITEMS.md`; последний снимок — `_Docs/CURRENT_STATE.md` |
