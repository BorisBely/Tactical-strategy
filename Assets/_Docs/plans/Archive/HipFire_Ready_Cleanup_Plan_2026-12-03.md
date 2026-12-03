# HipFire Ready Cleanup Plan — 2026-12-03

## Решения

- Старые hip-walk клипы тела удаляем как мёртвые.
- Визуальная доводка ствола в HipFire — полная, как в Aiming.
- `WeaponHold_HipFire` и схема «aim-тело + правая рука из WeaponHold» остаются.
- Геймплей не меняем: разброс, урон, направление hitscan и пороги огня остаются прежними.

## 1. Аниматор и старые hip-walk данные

- Удалить `Assets/_Scripts/Editor/UnitAnimControllerHipFireCrouchPatch.cs` и `.meta` — это автопатч при входе в Play.
- Удалить `Assets/_Scripts/Editor/UnitAnimControllerHipWalkSetup.cs` и `.meta` — старый ручной тул под ту же схему.
- Почистить `Assets/Animations/UnitAnimController.controller`:
  - убрать из `Base Layer / AnyStateTransitions` ссылки `773000017` и `773000018` (строки ~4443-4444);
  - удалить сами переходы `HipFire_RifleCrouch_Move` и `HipFire_RifleCrouch_Move_Pistol`;
  - удалить осиротевшие стейты `CrouchWalk_Hip` и `Walk_F_Hip_Loop` вместе с их transition-субассетами.
  - Безопаснее сделать это одноразовым editor-cleanup скриптом через `AssetDatabase.LoadAllAssetsAtPath`, затем скрипт удалить.
- Удалить старые клипы и `.meta`:
  - `Assets/Animations/Rifle/Crouch/CrouchWalk_Hip.anim`;
  - `Assets/Animations/Rifle/Stand/Walk_F_Hip_Loop.anim`.
  - Их копии уже лежат в `Assets/Animations_Used_Sorted/99_NOT_USED...`, так что источник не теряется.
- Проверить, что в контроллере не осталось ссылок на GUID этих клипов.

## 2. Мёртвый код в аниматоре

В `Assets/_Scripts/Unit/UnitAnimatorWeaponMode.cs`:

- убрать вызов `TickRelaxedReadyWalkSnap()` и сами методы `TickRelaxedReadyWalkSnap`, `ShouldSnapHipFireWalkClips`, `IsTunerHipFireWalkBody`, `IsHipFireWalkActive`;
- убрать `c_HipFireWalkCrossFadeMinSeconds`, `m_RelaxedReadyWalkCrossFadeSeconds`;
- в `SnapBaseLayerToWeaponBranch` оставить только `navSpeed >= threshold` без tuner-ветки;
- убрать из лога переходов проверки имён `HipFire_CrouchWalk`, `HipFire_CrouchWalk_Pistol`, `HipFire_MoveToCrouchWalk`;
- обновить комментарии класса: `WeaponStandIdle=0` — все боевые позы, `=1` — только NotReady.

Заодно убрать явные легаси-хвосты:

- `UnitWeaponAiming`: убрать `ShouldLogHighReadyToPreAim` и мёртвые лог-ветки, обновить tooltip/комментарии про PreAim/PointAim.
- `UnitWeaponReadyHandsLayer`: обновить комментарии, переименовать `IsSilentPreAimAimingBlend` в нейтральное `IsSilentCombatPoseBlend`, убрать мёртвый лог `[HR→PreAim ANIM]`.
- `UnitWeaponFireController`: удалить неиспользуемые поля `m_MaxBarrelAimErrorDegreesPointAim*` (строки 80-84) и обновить комментарий.
- `UnitEquippedWeaponPose`: убрать `ShouldLogHighReadyToPreAim` / `ShouldLogStandingPoseSwitch`, если после чистки ссылок не останется.
- `UnitRocketLauncherOrderController`: убрать дублирующееся `_pose == NotReady || _pose == NotReady`.

## 3. UI-хвосты

В `Assets/_Scripts/UI/ActionPanelController.cs`:

- удалить debug-кнопки `Patrol`, `Pre-aim`, `Point aim`;
- удалить методы `OnClickDebugNotReadyPatrol`, `OnClickDebugPreAim`, `OnClickDebugPointAim`;
- обновить индексы: debug-кнопки станут 19..26, `LeanLeft/LeanRight` — 25/26 вместо 28/29;
- упростить `FormatNonCombatButtonLabel` до `"Не готов"`, убрать условие `&& false`;
- проверить, что в сценах/префабах нет сериализованных ссылок на удалённые методы — по поиску их нет.

## 4. Визуальная доводка ствола в HipFire

В `Assets/_Scripts/Inventory/UnitWeaponAiming.cs`:

- разделить два разных флага:
  - `PoseWantsAimPointOverlay` — только `Aiming` (aim-слой/pitch);
  - новый `PoseWantsWeaponVisualAim` — `Aiming || HipFire`.
- в `ApplyWeaponVisualAimCorrection` переключить условие на `PoseWantsWeaponVisualAim(ResolveAimPointPose())`, чтобы в HipFire ствол доворачивался в точку прицела так же, как в Aiming;
- сохранить текущую логику восстановления authored-поворота при выходе в NotReady/LowReady/HighReady и при отсутствии видимой цели;
- оптимизация:
  - кэшировать постоянный relative-поворот `visual → weapon root` при экипировке (`m_WeaponVisualLocalToRoot`) вместо пересчёта `Quaternion.Inverse` каждый проход;
  - early-out по позе/цели до любых вычислений;
  - не писать `localRotation`, если дельта угла меньше порога;
  - при желании кэшировать aim point на кадр, чтобы LateUpdate-пайплайн не дёргал `TargetSelector` лишний раз.
- добавить отдельный serialized-тумблер `m_ApplyWeaponVisualAimInHipFire = true` и debug-поля (active/угол), чтобы можно было отключить без отката кода;
- не менять `UnitWeaponHitscanShooting`, разброс, урон и пороги огня.

Важный риск: оружие висит на `Hand_R`, поэтому полная доводка вращает модель оружия относительно кисти. На больших углах может выглядеть неестественно; проверяем на цели выше/ниже уровня. Если будет плохо — добавим мягкий лимит позже, но по текущему решению делаем полную доводку.

## 5. Тесты и проверка

- EditMode:
  - расширить `WeaponHoldStateMappingTests`: проверить, что в Base Layer нет стейтов `CrouchWalk_Hip` / `Walk_F_Hip_Loop` и нет AnyState-переходов с `HipFire_*` или `WeaponStandIdle == Relaxed + WeaponReady`.
- PlayMode:
  - добавить тест `HipFire_VisualAimAlignsBarrel_ToTarget`: спавн пары, принудительная презентация, включить HipFire, выбрать цель выше уровня, подождать кадры, вызвать `ApplyWeaponVisualAimCorrection(true)`, проверить угол между `equipped.AimForward` и направлением на цель (< 3°) и успешный выстрел с включённым barrel-гейтом;
  - проверить, что в LowReady/NotReady доводка не применяется.
- Прогнать Unity EditMode и PlayMode тесты батчем, плюс вручную:
  - Animator: нет старых transition/state, `WeaponHold` weight=1 в HipFire;
  - E-цикл: LowReady → HighReady → Aiming → HipFire → LowReady;
  - NotReady, бег/спринт, перезарядка, vehicle/rocket не сломаны;
  - в HipFire ствол/лазер смотрят в точку прицела.

## 6. Порядок работ и страховка

1. Сначала чистка контроллера и удаление editor-патчей.
2. Потом dead code + UI.
3. Потом визуальная доводка HipFire.
4. Потом тесты и ручная проверка.

В рабочем дереве уже много несвязанных изменений, поэтому трогаем только перечисленные файлы и не коммитим без отдельной команды.
