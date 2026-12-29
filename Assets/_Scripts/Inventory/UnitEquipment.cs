using System;
using UnityEngine;
using UnityEngine.Serialization;

/// <summary>
/// Визуальное снаряжение на юните. Оружие — дочерний объект правой руки; цели IK рук берутся с префаба оружия.
/// Локальная поза оружия (relaxed/ready) — <see cref="UnitEquippedWeaponPose"/>.
/// </summary>
[DisallowMultipleComponent]
public class UnitEquipment : MonoBehaviour
{
	#region Events
	public event Action EquipmentChanged;
	#endregion

	#region Serialized Fields
	[Header("Правая рука (оружие)")]
	[Tooltip("Кость или пустой объект в правой кисти — родитель для Equipped Visual Prefab.")]
	[FormerlySerializedAs("m_MainHand")]
	[SerializeField] private Transform m_RightHand;

	#endregion

	#region Private Fields
	private GameObject m_MainWeaponInstance;
	private GameObject m_DetachedWeaponInstance;
	private ItemDefinition m_EquippedDefinition;
	private Transform m_LeftHandIkTarget;
	private Transform m_LeftHandIkTargetNotReady;
	private Transform m_RightHandIkTarget;
	private Transform m_RightHandIkTargetNotReady;
	private Transform m_GripLeftHandTarget;
	private bool m_UsesWeaponGripRig;
	private EquippedWeapon m_EquippedWeapon;
	private bool m_WeaponParentedToLeftHandForBoltCycle;
	private Transform m_BoltCycleOriginalWeaponParent;
	private Vector3 m_BoltCycleOriginalLocalPosition;
	private Quaternion m_BoltCycleOriginalLocalRotation = Quaternion.identity;
	private Vector3 m_BoltCycleOriginalLocalScale = Vector3.one;
	private Transform m_BoltCycleWeaponHoldAnchor;
	private bool m_WeaponHeldInLeftHandForBlindLeft;
	private Transform m_BlindLeftOriginalWeaponParent;
	private Vector3 m_BlindLeftOriginalLocalPosition;
	private Quaternion m_BlindLeftOriginalLocalRotation = Quaternion.identity;
	private Vector3 m_BlindLeftOriginalLocalScale = Vector3.one;
	private Transform m_CachedLeftHandAnchor;
	private EquippedWeapon m_TurretWeaponOverride;
	private ItemDefinition m_TurretWeaponDefinitionOverride;
	private bool m_PersonalWeaponHiddenForTurret;
	#endregion

	#region Public Properties
	/// <summary>Текущее экипированное оружие (тип). Null если слот пуст.</summary>
	public ItemDefinition EquippedDefinition =>
		m_TurretWeaponDefinitionOverride != null ? m_TurretWeaponDefinitionOverride : m_EquippedDefinition;

	/// <summary>Скрипт на инстансе экипированного оружия (ствол, позже патроны и т.д.). Null если на префабе нет компонента.</summary>
	public EquippedWeapon EquippedWeapon =>
		m_TurretWeaponOverride != null ? m_TurretWeaponOverride : m_EquippedWeapon;

	public bool IsOperatingVehicleTurret => m_TurretWeaponOverride != null;

	/// <summary>Left-hand IK target (high ready) on the weapon instance or foregrip.</summary>
	public Transform LeftHandIkTargetTransform => m_LeftHandIkTarget;

	/// <summary>Left-hand IK target (low ready / not ready) on the weapon instance or foregrip.</summary>
	public Transform LeftHandIkTargetNotReadyTransform => m_LeftHandIkTargetNotReady;

	/// <summary>Right‑hand IK target transform (high ready) on the weapon instance. Null otherwise.</summary>
	public Transform RightHandIkTargetTransform => m_RightHandIkTarget;

	/// <summary>Right‑hand IK target transform (low ready) on the weapon instance. Null otherwise.</summary>
	public Transform RightHandIkTargetNotReadyTransform => m_RightHandIkTargetNotReady;

	/// <summary>Cached left grip: ForeGrip LeftHandIK if attached, else WeaponGripRig.LeftHandIK.</summary>
	public Transform GripLeftHandTarget => m_GripLeftHandTarget;

	public bool UsesWeaponGripRig => m_UsesWeaponGripRig;

	/// <summary>Корень инстанса визуала в руке. Null если нет префаба или слот пуст.</summary>
	public Transform MainWeaponRoot => m_MainWeaponInstance != null ? m_MainWeaponInstance.transform : null;

	public bool IsMainWeaponVisualActive =>
		m_MainWeaponInstance != null && m_MainWeaponInstance.activeInHierarchy;

	public Transform EffectiveWeaponRoot
	{
		get
		{
			if (m_TurretWeaponOverride != null)
				return m_TurretWeaponOverride.transform;
			return m_MainWeaponInstance != null ? m_MainWeaponInstance.transform : null;
		}
	}

	/// <summary>Оружие отцеплено от руки, но остаётся экипированным в инвентаре.</summary>
	public bool HasDetachedWeaponVisual => m_DetachedWeaponInstance != null;

	/// <summary>Якорь правой руки (родитель визуала оружия).</summary>
	public Transform RightHandAnchor => m_RightHand;

	/// <summary>Рука, удерживающая оружие: Hand_L при BlindLeft-свопе, иначе Hand_R.</summary>
	public Transform WeaponHandAnchor
	{
		get
		{
			if (m_WeaponHeldInLeftHandForBlindLeft)
			{
				Transform leftHand = ResolveLeftHandAnchor();
				if (leftHand != null)
					return leftHand;
			}
			return m_RightHand;
		}
	}

	/// <summary>True, пока оружие временно удерживается стабильным якорем для болтового передёргивания.</summary>
	public bool IsWeaponHeldForBoltCycle => m_WeaponParentedToLeftHandForBoltCycle;

	/// <summary>Legacy alias for systems that only need to know that bolt-cycle hold owns weapon pose.</summary>
	public bool IsWeaponParentedToLeftHandForBoltCycle => IsWeaponHeldForBoltCycle;

	/// <summary>BlindLeft swap: the weapon visual is parented to Hand_L and right-hand IK grips it.</summary>
	public bool IsWeaponHeldInLeftHandForBlindLeft => m_WeaponHeldInLeftHandForBlindLeft;

	public Transform LeftHandAnchor => ResolveLeftHandAnchor();

	/// <summary>
	/// BlindLeft: move the weapon from Hand_R to Hand_L with the measured mirrored hand offset.
	/// Returns false if there is no weapon or left hand; never leaves partial swap state.
	/// </summary>
	public bool TryBeginBlindLeftHandSwap()
	{
		if (m_WeaponHeldInLeftHandForBlindLeft)
			return true;
		if (m_MainWeaponInstance == null || m_RightHand == null || m_TurretWeaponOverride != null)
			return false;

		Transform leftHand = ResolveLeftHandAnchor();
		if (leftHand == null || leftHand == m_RightHand)
			return false;

		if (m_WeaponParentedToLeftHandForBoltCycle)
			EndBoltCycleLeftHandGrip();

		Transform weaponTransform = m_MainWeaponInstance.transform;
		Transform originalParent = weaponTransform.parent;
		Vector3 originalLocalPosition = weaponTransform.localPosition;
		Quaternion originalLocalRotation = weaponTransform.localRotation;
		Vector3 originalLocalScale = weaponTransform.localScale;

		weaponTransform.SetParent(leftHand, false);
		weaponTransform.localPosition = Vector3.zero;
		weaponTransform.localRotation = CoverHidePose.BlindLeftWeaponLocalRotation;
		weaponTransform.localScale = CoverHidePose.BlindLeftWeaponLocalScale;

		m_BlindLeftOriginalWeaponParent = originalParent;
		m_BlindLeftOriginalLocalPosition = originalLocalPosition;
		m_BlindLeftOriginalLocalRotation = originalLocalRotation;
		m_BlindLeftOriginalLocalScale = originalLocalScale;
		m_WeaponHeldInLeftHandForBlindLeft = true;
		RefreshGripResolverCache();
		return true;
	}

	/// <summary>Restore the weapon to its original right-hand parent/local pose and clear BlindLeft swap state.</summary>
	public void EndBlindLeftHandSwap()
	{
		if (!m_WeaponHeldInLeftHandForBlindLeft)
			return;

		m_WeaponHeldInLeftHandForBlindLeft = false;
		if (m_MainWeaponInstance != null)
		{
			Transform weaponTransform = m_MainWeaponInstance.transform;
			Transform restoreParent = m_BlindLeftOriginalWeaponParent != null
				? m_BlindLeftOriginalWeaponParent
				: m_RightHand;
			if (restoreParent != null)
			{
				weaponTransform.SetParent(restoreParent, false);
				weaponTransform.localPosition = m_BlindLeftOriginalLocalPosition;
				weaponTransform.localRotation = m_BlindLeftOriginalLocalRotation;
				weaponTransform.localScale = m_BlindLeftOriginalLocalScale;
			}
		}

		ClearBlindLeftHoldState();
		RefreshGripResolverCache();
	}

	private Transform ResolveLeftHandAnchor()
	{
		if (m_CachedLeftHandAnchor != null)
			return m_CachedLeftHandAnchor;
		Animator animator = GetComponentInChildren<Animator>(true);
		if (animator == null)
			return null;
		m_CachedLeftHandAnchor = animator.GetBoneTransform(HumanBodyBones.LeftHand);
		return m_CachedLeftHandAnchor;
	}

	private void RefreshGripResolverCache()
	{
		WeaponGripResolver resolver = GetComponent<WeaponGripResolver>();
		if (resolver != null)
			resolver.RebuildCache();
	}

	private void ClearBlindLeftHoldState()
	{
		m_BlindLeftOriginalWeaponParent = null;
		m_BlindLeftOriginalLocalPosition = Vector3.zero;
		m_BlindLeftOriginalLocalRotation = Quaternion.identity;
		m_BlindLeftOriginalLocalScale = Vector3.one;
	}

	private void OnDisable()
	{
		if (m_WeaponHeldInLeftHandForBlindLeft)
			EndBlindLeftHandSwap();
	}

	private void OnDestroy()
	{
		m_WeaponHeldInLeftHandForBlindLeft = false;
		ClearBlindLeftHoldState();
	}

	/// <summary>
	/// Отвязать оружие от правой кисти на стабильный якорь (world pose сохраняется), чтобы правая могла крутить затвор.
	/// </summary>
	public bool TryBeginBoltCycleLeftHandGrip()
	{
		if (m_MainWeaponInstance == null || m_RightHand == null)
			return false;

		if (m_WeaponHeldInLeftHandForBlindLeft)
			EndBlindLeftHandSwap();

		if (m_WeaponParentedToLeftHandForBoltCycle && m_BoltCycleWeaponHoldAnchor != null)
			return true;

		Transform weaponTransform = m_MainWeaponInstance.transform;
		m_BoltCycleOriginalWeaponParent = weaponTransform.parent;
		m_BoltCycleOriginalLocalPosition = weaponTransform.localPosition;
		m_BoltCycleOriginalLocalRotation = weaponTransform.localRotation;
		m_BoltCycleOriginalLocalScale = weaponTransform.localScale;

		Vector3 worldPosition = weaponTransform.position;
		Quaternion worldRotation = weaponTransform.rotation;
		Vector3 worldScale = weaponTransform.lossyScale;

		m_BoltCycleWeaponHoldAnchor = CreateBoltCycleWeaponHoldAnchor(worldPosition, worldRotation);
		if (m_BoltCycleWeaponHoldAnchor == null)
			return false;

		weaponTransform.SetParent(m_BoltCycleWeaponHoldAnchor, true);
		weaponTransform.SetPositionAndRotation(worldPosition, worldRotation);
		PreserveWorldScaleAsLocal(weaponTransform, worldScale);

		m_WeaponParentedToLeftHandForBoltCycle = true;
		return true;
	}

	private Transform CreateBoltCycleWeaponHoldAnchor(Vector3 _worldPosition, Quaternion _worldRotation)
	{
		GameObject anchorObject = new GameObject("BoltCycleWeaponHoldAnchor");
		Transform anchorTransform = anchorObject.transform;
		anchorTransform.SetPositionAndRotation(_worldPosition, _worldRotation);
		anchorTransform.SetParent(transform, true);
		return anchorTransform;
	}

	private static void PreserveWorldScaleAsLocal(Transform _transform, Vector3 _worldScale)
	{
		if (_transform == null)
			return;

		Transform parent = _transform.parent;
		if (parent == null)
		{
			_transform.localScale = _worldScale;
			return;
		}

		Vector3 parentLossy = parent.lossyScale;
		_transform.localScale = new Vector3(
			ApproximatelyZero(parentLossy.x) ? _worldScale.x : _worldScale.x / parentLossy.x,
			ApproximatelyZero(parentLossy.y) ? _worldScale.y : _worldScale.y / parentLossy.y,
			ApproximatelyZero(parentLossy.z) ? _worldScale.z : _worldScale.z / parentLossy.z);
	}

	private static bool ApproximatelyZero(float _value)
	{
		return Mathf.Abs(_value) < 1e-8f;
	}

	/// <summary>Вернуть оружие к исходному родителю и локальной позе до болтового цикла.</summary>
	public void EndBoltCycleLeftHandGrip()
	{
		if (!m_WeaponParentedToLeftHandForBoltCycle)
			return;

		m_WeaponParentedToLeftHandForBoltCycle = false;
		if (m_MainWeaponInstance == null)
		{
			ClearBoltCycleHoldState();
			return;
		}

		Transform weaponTransform = m_MainWeaponInstance.transform;
		Transform restoreParent = m_BoltCycleOriginalWeaponParent != null ? m_BoltCycleOriginalWeaponParent : m_RightHand;
		if (restoreParent == null)
		{
			ClearBoltCycleHoldState();
			return;
		}

		weaponTransform.SetParent(restoreParent, false);
		weaponTransform.localPosition = m_BoltCycleOriginalLocalPosition;
		weaponTransform.localRotation = m_BoltCycleOriginalLocalRotation;
		weaponTransform.localScale = m_BoltCycleOriginalLocalScale;

		ClearBoltCycleHoldState();
	}
	#endregion

	#region Public Methods
	/// <summary>
	/// Временно подменить источник огня/IK на орудие турели без изменения инвентаря юнита.
	/// </summary>
	public void SetTurretWeaponOverride(EquippedWeapon _weapon, ItemDefinition _definition)
	{
		if (m_WeaponHeldInLeftHandForBlindLeft)
			EndBlindLeftHandSwap();
		m_TurretWeaponOverride = _weapon;
		m_TurretWeaponDefinitionOverride = _definition;
		if (m_MainWeaponInstance != null && m_MainWeaponInstance.activeSelf)
		{
			m_MainWeaponInstance.SetActive(false);
			m_PersonalWeaponHiddenForTurret = true;
		}

		RefreshHandIkTargetsFromOverride();
		NotifyEquipmentChanged();
	}

	public void ClearTurretWeaponOverride()
	{
		m_TurretWeaponOverride = null;
		m_TurretWeaponDefinitionOverride = null;
		if (m_PersonalWeaponHiddenForTurret && m_MainWeaponInstance != null)
			m_MainWeaponInstance.SetActive(true);
		m_PersonalWeaponHiddenForTurret = false;
		RefreshHandIkTargets();
		NotifyEquipmentChanged();
	}

	private void RefreshHandIkTargetsFromOverride()
	{
		if (m_TurretWeaponOverride == null)
		{
			RefreshHandIkTargets();
			return;
		}

		const string leftReady = "LeftHandIkTarget";
		const string leftNotReady = "LeftHandIkTarget_NotReady";
		const string rightReady = "RightHandIkTarget";
		const string rightNotReady = "RightHandIkTarget_NotReady";

		Transform pitch = m_TurretWeaponOverride.transform;
		m_LeftHandIkTarget = ResolveTurretHandIkTarget(pitch, m_TurretWeaponOverride, leftReady, true);
		m_LeftHandIkTargetNotReady = ResolveTurretHandIkTarget(pitch, m_TurretWeaponOverride, leftNotReady, true);
		m_RightHandIkTarget = ResolveTurretHandIkTarget(pitch, m_TurretWeaponOverride, rightReady, false);
		m_RightHandIkTargetNotReady = ResolveTurretHandIkTarget(pitch, m_TurretWeaponOverride, rightNotReady, false);
	}

	private static Transform ResolveTurretHandIkTarget(
		Transform _pitch,
		EquippedWeapon _weapon,
		string _childName,
		bool _leftHand)
	{
		if (_pitch == null || string.IsNullOrWhiteSpace(_childName))
			return null;

		Transform fromWeapon = _leftHand
			? _weapon.ResolveLeftHandIkTargetTransform(_childName)
			: _weapon.ResolveRightHandIkTargetTransform(_childName);
		if (fromWeapon != null)
			return fromWeapon;

		Transform direct = _pitch.Find(_childName);
		if (direct != null)
			return direct;

		Transform[] all = _pitch.GetComponentsInChildren<Transform>(true);
		for (int i = 0; i < all.Length; i++)
		{
			if (all[i] != null && all[i].name == _childName)
				return all[i];
		}

		return null;
	}

	public void ClearMainWeapon()
	{
		ClearMainWeaponInternal(true);
	}

	/// <summary>Экипировать предмет. Для General возвращает false. Предмет уже должен быть снят из списка инвентаря вызывающим кодом.</summary>
	public bool TryEquip(ItemDefinition _item)
	{
		if (_item == null || !_item.IsEquipment)
			return false;

		if (m_RightHand == null)
		{
			Debug.LogWarning($"{nameof(UnitEquipment)}: не задан якорь правой руки.", this);
			return false;
		}

		ClearMainWeaponInternal(false);
		m_EquippedDefinition = _item;

		GameObject prefab = _item.EquippedVisualPrefab;
		if (prefab == null)
		{
			NotifyEquipmentChanged();
			return true;
		}

		// The weapon prefab owns its pivot/model offset; keep the authored local TRS.
		m_MainWeaponInstance = Instantiate(prefab, m_RightHand);
		DisablePhysicsOnEquippedVisual(m_MainWeaponInstance);

		m_EquippedWeapon = m_MainWeaponInstance.GetComponentInChildren<EquippedWeapon>(true);

		RefreshHandIkTargets();

		NotifyEquipmentChanged();
		return true;
	}

	public void ClearAllEquipment()
	{
		ClearMainWeapon();
	}

	public void SetMainWeaponVisualActive(bool _active)
	{
		if (m_MainWeaponInstance == null)
			return;

		m_MainWeaponInstance.SetActive(_active);
	}

	/// <summary>
	/// Пересчитать цели IK обеих рук (например после установки/снятия рукоятки).
	/// </summary>
	public void RefreshHandIkTargets()
	{
		RefreshLeftHandIkTarget();
		RefreshRightHandIkTarget();
		ResolveGripTargets();
		WeaponGripResolver resolver = GetComponent<WeaponGripResolver>();
		if (resolver != null)
			resolver.RebuildCache();
	}

	/// <summary>
	/// Cache GripRig / ForeGrip hand targets. Call on equip and after attachment visual refresh.
	/// Targets are authored in prefabs; missing rigs are not generated at runtime.
	/// </summary>
	public void ResolveGripTargets()
	{
		m_GripLeftHandTarget = null;
		m_UsesWeaponGripRig = false;

		if (m_TurretWeaponOverride != null)
			return;

		if (m_MainWeaponInstance == null)
			return;

		WeaponGripRig gripRig = m_MainWeaponInstance.GetComponentInChildren<WeaponGripRig>(true);
		if (gripRig == null)
			return;

		gripRig.BuildCache();
		m_UsesWeaponGripRig = gripRig.HasLeftHandIk;

		Transform foregripRoot = m_EquippedWeapon != null ? m_EquippedWeapon.UnderBarrelForegripVisualRoot : null;
		if (foregripRoot != null)
		{
			WeaponForeGrip foreGrip = foregripRoot.GetComponent<WeaponForeGrip>();
			if (foreGrip == null)
				foreGrip = foregripRoot.GetComponentInChildren<WeaponForeGrip>(true);
			if (foreGrip != null && foreGrip.LeftHandGrip != null)
			{
				m_GripLeftHandTarget = foreGrip.LeftHandGrip;
				return;
			}
		}

		m_GripLeftHandTarget = gripRig.LeftHandIk;
	}

	/// <summary>
	/// Пересчитать цель IK левой руки (например после установки/снятия рукоятки).
	/// </summary>
	public void RefreshLeftHandIkTarget()
	{
		if (m_TurretWeaponOverride != null)
		{
			RefreshHandIkTargetsFromOverride();
			return;
		}

		if (m_MainWeaponInstance == null)
		{
			m_LeftHandIkTarget = null;
			m_LeftHandIkTargetNotReady = null;
			return;
		}

		const string readyName = "LeftHandIkTarget";
		const string notReadyName = "LeftHandIkTarget_NotReady";
		if (m_EquippedWeapon != null)
			m_LeftHandIkTarget = m_EquippedWeapon.ResolveLeftHandIkTargetTransform(readyName);
		else
			m_LeftHandIkTarget = FindChildRecursive(m_MainWeaponInstance.transform, readyName);

		if (m_EquippedWeapon != null)
			m_LeftHandIkTargetNotReady = m_EquippedWeapon.ResolveLeftHandIkTargetTransform(notReadyName);
		else
			m_LeftHandIkTargetNotReady = FindChildRecursive(m_MainWeaponInstance.transform, notReadyName);
	}

	/// <summary>Refresh right‑hand IK targets (high ready / low ready).</summary>
	public void RefreshRightHandIkTarget()
	{
		if (m_TurretWeaponOverride != null)
		{
			RefreshHandIkTargetsFromOverride();
			return;
		}

		if (m_MainWeaponInstance == null)
		{
			m_RightHandIkTarget = null;
			m_RightHandIkTargetNotReady = null;
			return;
		}

		const string readyName = "RightHandIkTarget";
		const string notReadyName = "RightHandIkTarget_NotReady";
		if (m_EquippedWeapon != null)
			m_RightHandIkTarget = m_EquippedWeapon.ResolveRightHandIkTargetTransform(readyName);
		else
			m_RightHandIkTarget = FindChildRecursive(m_MainWeaponInstance.transform, readyName);

		if (m_EquippedWeapon != null)
			m_RightHandIkTargetNotReady = m_EquippedWeapon.ResolveRightHandIkTargetTransform(notReadyName);
		else
			m_RightHandIkTargetNotReady = FindChildRecursive(m_MainWeaponInstance.transform, notReadyName);
	}

	/// <summary>
	/// Отцепляет визуал оружия от руки и оставляет его в мире с физикой.
	/// Слот инвентаря и <see cref="EquippedDefinition"/> не меняются.
	/// </summary>
	public bool TryDetachMainWeaponToWorld(Vector3 _worldPosition, Quaternion _worldRotation, Vector3 _impulse)
	{
		if (m_MainWeaponInstance == null || m_EquippedDefinition == null || m_DetachedWeaponInstance != null)
			return false;

		if (m_WeaponHeldInLeftHandForBlindLeft)
			EndBlindLeftHandSwap();
		m_DetachedWeaponInstance = m_MainWeaponInstance;
		m_MainWeaponInstance = null;
		m_EquippedWeapon = m_DetachedWeaponInstance.GetComponentInChildren<EquippedWeapon>(true);
		m_LeftHandIkTarget = null;
		m_LeftHandIkTargetNotReady = null;
		m_RightHandIkTarget = null;
		m_RightHandIkTargetNotReady = null;

		Transform detachedTransform = m_DetachedWeaponInstance.transform;
		detachedTransform.SetParent(null, true);
		detachedTransform.SetPositionAndRotation(_worldPosition, _worldRotation);

		EnablePhysicsOnDetachedWeapon(m_DetachedWeaponInstance, _impulse);
		return true;
	}

	/// <summary>Возвращает отцеплённый визуал обратно в правую руку.</summary>
	public void RestoreDetachedMainWeaponToHand()
	{
		if (m_DetachedWeaponInstance != null)
		{
			Destroy(m_DetachedWeaponInstance);
			m_DetachedWeaponInstance = null;
			m_EquippedWeapon = null;
		}

		if (m_EquippedDefinition == null || m_RightHand == null || m_MainWeaponInstance != null)
			return;

		m_WeaponHeldInLeftHandForBlindLeft = false;
		ClearBlindLeftHoldState();
		GameObject prefab = m_EquippedDefinition.EquippedVisualPrefab;
		if (prefab == null)
			return;

		// The weapon prefab owns its pivot/model offset; keep the authored local TRS.
		m_MainWeaponInstance = Instantiate(prefab, m_RightHand);
		DisablePhysicsOnEquippedVisual(m_MainWeaponInstance);
		m_EquippedWeapon = m_MainWeaponInstance.GetComponentInChildren<EquippedWeapon>(true);
		RefreshHandIkTargets();
		NotifyEquipmentChanged();
	}
	#endregion

	#region Private Methods
	private void ClearMainWeaponInternal(bool _notifyChanged)
	{
		if (m_WeaponHeldInLeftHandForBlindLeft)
			EndBlindLeftHandSwap();
		else
			ClearBlindLeftHoldState();
		m_WeaponParentedToLeftHandForBoltCycle = false;
		ClearBoltCycleHoldState();

		if (m_DetachedWeaponInstance != null)
		{
			Destroy(m_DetachedWeaponInstance);
			m_DetachedWeaponInstance = null;
		}

		m_EquippedDefinition = null;
		m_LeftHandIkTarget = null;
		m_LeftHandIkTargetNotReady = null;
		m_RightHandIkTarget = null;
		m_RightHandIkTargetNotReady = null;
		m_GripLeftHandTarget = null;
		m_UsesWeaponGripRig = false;
		m_EquippedWeapon = null;
		if (m_MainWeaponInstance != null)
		{
			Destroy(m_MainWeaponInstance);
			m_MainWeaponInstance = null;
		}

		if (_notifyChanged)
			NotifyEquipmentChanged();
	}

	private void NotifyEquipmentChanged()
	{
		EquipmentChanged?.Invoke();
	}

	private void ClearBoltCycleHoldState()
	{
		m_BoltCycleOriginalWeaponParent = null;
		m_BoltCycleOriginalLocalPosition = Vector3.zero;
		m_BoltCycleOriginalLocalRotation = Quaternion.identity;
		m_BoltCycleOriginalLocalScale = Vector3.one;

		if (m_BoltCycleWeaponHoldAnchor != null)
		{
			Destroy(m_BoltCycleWeaponHoldAnchor.gameObject);
			m_BoltCycleWeaponHoldAnchor = null;
		}
	}

	private static void DisablePhysicsOnEquippedVisual(GameObject _root)
	{
		Rigidbody[] bodies = _root.GetComponentsInChildren<Rigidbody>(true);
		for (int i = 0; i < bodies.Length; i++)
		{
			bodies[i].isKinematic = true;
			bodies[i].detectCollisions = false;
		}

		Collider[] colliders = _root.GetComponentsInChildren<Collider>(true);
		for (int i = 0; i < colliders.Length; i++)
			colliders[i].enabled = false;

		WorldPickupItem[] pickups = _root.GetComponentsInChildren<WorldPickupItem>(true);
		for (int i = 0; i < pickups.Length; i++)
			pickups[i].enabled = false;
	}

	private static void EnablePhysicsOnDetachedWeapon(GameObject _root, Vector3 _impulse)
	{
		if (_root == null)
			return;

		if (!_root.TryGetComponent(out Rigidbody body))
		{
			body = _root.AddComponent<Rigidbody>();
			body.mass = 3f;
		}

		if (!WeaponVisualBoundsUtility.FitBoxCollider(_root))
			Debug.LogWarning("[UnitEquipment] Detached weapon has no visible mesh for collider fit.");

		body.isKinematic = false;
		body.useGravity = true;
		body.detectCollisions = true;
		body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
		body.linearVelocity = Vector3.zero;
		body.angularVelocity = Vector3.zero;

		if (_impulse.sqrMagnitude > 0.0001f)
			body.AddForce(_impulse, ForceMode.Impulse);
	}

	public void SyncForeGripIkTargetsFromAsset()
	{
		// ForeGrip IK coords no longer live on ItemDefinition; GripRig / WeaponForeGrip own the targets.
	}

	private static Transform FindChildRecursive(Transform _root, string _name)
	{
		foreach (Transform t in _root.GetComponentsInChildren<Transform>(true))
		{
			if (t != _root && t.name == _name)
				return t;
		}

		return null;
	}
	#endregion
}
