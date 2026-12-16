using System;
using UnityEngine;

public enum TemplateItemStateKind
{
	None = 0,
	Weapon = 1,
	Magazine = 2,
	Ammo = 3,
	Medkit = 4,
	RocketLauncher = 5
}

[Serializable]
public sealed class TemplateMagazineState
{
	#region Serialized Fields
	[SerializeField] private MagazineDefinition m_Definition;
	[SerializeField] private AmmoDefinition m_LoadedAmmo;
	[SerializeField] private int m_CurrentAmmoCount;
	#endregion

	#region Public Properties
	public MagazineDefinition Definition => m_Definition;
	public AmmoDefinition LoadedAmmo => m_LoadedAmmo;
	public int CurrentAmmoCount => m_CurrentAmmoCount;
	public bool HasState => m_Definition != null;
	#endregion

	#region Public Methods
	public TemplateMagazineState()
	{
	}

	public static TemplateMagazineState Capture(MagazineRuntimeState _state)
	{
		if (_state == null || _state.Definition == null)
			return null;

		return new TemplateMagazineState
		{
			m_Definition = _state.Definition,
			m_LoadedAmmo = _state.LoadedAmmoDefinition,
			m_CurrentAmmoCount = _state.CurrentAmmoCount
		};
	}

	public MagazineRuntimeState CreateRuntimeState()
	{
		if (m_Definition == null)
			return null;

		var state = new MagazineRuntimeState();
		state.Configure(m_Definition, m_LoadedAmmo, m_CurrentAmmoCount);
		return state;
	}
	#endregion
}

[Serializable]
public sealed class TemplateWeaponState
{
	#region Serialized Fields
	[SerializeField] private WeaponDefinition m_WeaponDefinition;
	[SerializeField] private WeaponFireMode m_SelectedFireMode = WeaponFireMode.Auto;
	[SerializeField] private TemplateMagazineState m_PrimaryMagazine;
	[SerializeField] private ItemDefinition m_PrimaryMagazineItem;
	[SerializeField] private TemplateMagazineState m_SecondaryMagazine;
	[SerializeField] private ItemDefinition m_SecondaryMagazineItem;
	[SerializeField] private float m_Wear01;
	[SerializeField] private float m_Fouling01;
	[SerializeField] private WeaponAttachmentDefinition[] m_EquippedAttachments;
	[SerializeField] private ItemDefinition[] m_EquippedAttachmentItems;
	[SerializeField] private bool m_IsTerminallyBroken;
	[SerializeField] private bool m_HasRoundInChamber;
	[SerializeField] private AmmoDefinition m_ChamberedAmmo;
	#endregion

	#region Public Properties
	public WeaponDefinition WeaponDefinition => m_WeaponDefinition;
	public bool HasState => m_WeaponDefinition != null;
	#endregion

	#region Public Methods
	public TemplateWeaponState()
	{
	}

	public static TemplateWeaponState Capture(WeaponRuntimeState _state)
	{
		if (_state == null || _state.WeaponDefinition == null)
			return null;

		InventorySlotRuntimeData secondaryMagazine = _state.CurrentSecondaryMagazineItem;
		return new TemplateWeaponState
		{
			m_WeaponDefinition = _state.WeaponDefinition,
			m_SelectedFireMode = _state.SelectedFireMode,
			m_PrimaryMagazine = TemplateMagazineState.Capture(_state.CurrentMagazine),
			m_PrimaryMagazineItem = _state.InsertedMagazineDefinition,
			m_SecondaryMagazine = TemplateMagazineState.Capture(_state.CurrentSecondaryMagazine),
			m_SecondaryMagazineItem = secondaryMagazine.IsEmpty ? null : secondaryMagazine.Definition,
			m_Wear01 = _state.Wear01,
			m_Fouling01 = _state.Fouling01,
			m_EquippedAttachments = _state.EquippedAttachments != null
				? (WeaponAttachmentDefinition[])_state.EquippedAttachments.Clone()
				: null,
			m_EquippedAttachmentItems = _state.EquippedAttachmentItems != null
				? (ItemDefinition[])_state.EquippedAttachmentItems.Clone()
				: null,
			m_IsTerminallyBroken = _state.IsTerminallyBroken,
			m_HasRoundInChamber = _state.HasRoundInChamber,
			m_ChamberedAmmo = _state.ChamberedAmmoDefinition
		};
	}

	public WeaponRuntimeState CreateRuntimeState()
	{
		var state = new WeaponRuntimeState();
		state.SetWeaponDefinition(m_WeaponDefinition);
		state.SetSelectedFireMode(m_SelectedFireMode);
		state.SetWear(m_Wear01);
		state.SetFouling(m_Fouling01);
		state.SetTerminallyBroken(m_IsTerminallyBroken);
		state.SetEquippedAttachmentSlotItems(m_EquippedAttachments, m_EquippedAttachmentItems);

		bool hasPrimary = false;
		if (m_PrimaryMagazine != null && m_PrimaryMagazine.HasState)
			hasPrimary = TryInsertMagazine(state, m_PrimaryMagazine, m_PrimaryMagazineItem, 0);

		if (!hasPrimary && m_SecondaryMagazine != null && m_SecondaryMagazine.HasState)
			TryInsertMagazine(state, m_SecondaryMagazine, m_SecondaryMagazineItem, 1);

		state.RestoreChamber(m_HasRoundInChamber ? m_ChamberedAmmo : null);
		return state;
	}
	#endregion

	#region Private Methods
	private static bool TryInsertMagazine(
		WeaponRuntimeState _weapon,
		TemplateMagazineState _magazine,
		ItemDefinition _magazineItem,
		int _slotIndex)
	{
		if (_magazineItem != null)
		{
			InventorySlotRuntimeData slot = InventorySlotRuntimeData.FromDefinition(_magazineItem);
			slot.InstanceState = ItemInstanceState.CreateMagazineSlotOwner(_magazine.CreateRuntimeState());
			return _weapon.TryInsertMagazine(slot, _slotIndex);
		}

		if (_slotIndex != WeaponRuntimeState.PrimaryMagazineSlotIndex)
			return false;

		return _weapon.TryInsertBuiltInMagazine(
			_magazine.Definition,
			_magazine.LoadedAmmo,
			_magazine.CurrentAmmoCount);
	}
	#endregion
}

[Serializable]
public sealed class TemplateItemState
{
	#region Serialized Fields
	[SerializeField] private TemplateItemStateKind m_Kind;
	[SerializeField] private TemplateWeaponState m_Weapon;
	[SerializeField] private TemplateMagazineState m_Magazine;
	[SerializeField] private AmmoDefinition m_AmmoDefinition;
	[SerializeField] private int m_AmmoCount;
	[SerializeField] private MedkitDefinition m_MedkitDefinition;
	[SerializeField] private int m_MedkitResource;
	[SerializeField] private bool m_RocketLoaded;
	[SerializeField] private ItemDefinition m_LoadedRocket;
	#endregion

	#region Public Properties
	public TemplateItemStateKind Kind => m_Kind;
	#endregion

	#region Public Methods
	public TemplateItemState()
	{
	}

	public static TemplateItemState Capture(InventorySlotRuntimeData _slot)
	{
		if (_slot.InstanceState == null)
			return new TemplateItemState();

		ItemInstanceState state = _slot.InstanceState;
		if (state.WeaponState != null)
		{
			return new TemplateItemState
			{
				m_Kind = TemplateItemStateKind.Weapon,
				m_Weapon = TemplateWeaponState.Capture(state.WeaponState)
			};
		}

		if (state.MagazineState != null)
		{
			return new TemplateItemState
			{
				m_Kind = TemplateItemStateKind.Magazine,
				m_Magazine = TemplateMagazineState.Capture(state.MagazineState)
			};
		}

		if (state.AmmoContainerState != null)
		{
			return new TemplateItemState
			{
				m_Kind = TemplateItemStateKind.Ammo,
				m_AmmoDefinition = state.AmmoContainerState.AmmoDefinition,
				m_AmmoCount = state.AmmoContainerState.CurrentAmmoCount
			};
		}

		if (state.MedkitState != null)
		{
			return new TemplateItemState
			{
				m_Kind = TemplateItemStateKind.Medkit,
				m_MedkitDefinition = state.MedkitState.Definition,
				m_MedkitResource = state.MedkitState.CurrentResourcePoints
			};
		}

		if (state.RocketLauncherState != null)
		{
			return new TemplateItemState
			{
				m_Kind = TemplateItemStateKind.RocketLauncher,
				m_RocketLoaded = state.RocketLauncherState.IsLoaded,
				m_LoadedRocket = state.RocketLauncherState.LoadedRocketDefinition
			};
		}

		return new TemplateItemState();
	}

	public ItemInstanceState CreateInstanceState(ItemDefinition _item)
	{
		if (_item == null)
			return null;

		ItemInstanceState state = ItemInstanceState.CreateForDefinition(_item);
		switch (m_Kind)
		{
			case TemplateItemStateKind.Weapon:
				if (m_Weapon != null && m_Weapon.HasState)
					state.RestoreWeaponState(m_Weapon.CreateRuntimeState());
				break;

			case TemplateItemStateKind.Magazine:
				if (m_Magazine != null && m_Magazine.HasState && state.MagazineState != null)
					state.MagazineState.Configure(m_Magazine.Definition, m_Magazine.LoadedAmmo, m_Magazine.CurrentAmmoCount);
				break;

			case TemplateItemStateKind.Ammo:
				if (state.AmmoContainerState != null)
					state.AmmoContainerState.Configure(m_AmmoDefinition, m_AmmoCount);
				break;

			case TemplateItemStateKind.Medkit:
				if (state.MedkitState != null && m_MedkitDefinition != null)
					state.MedkitState.Configure(m_MedkitDefinition, m_MedkitResource);
				break;

			case TemplateItemStateKind.RocketLauncher:
				if (state.RocketLauncherState != null)
				{
					if (m_LoadedRocket != null)
					{
						InventorySlotRuntimeData rocket = InventorySlotRuntimeData.FromDefinition(m_LoadedRocket);
						state.RocketLauncherState.SetLoadedRocket(rocket);
					}
					else
					{
						state.RocketLauncherState.SetLoaded(m_RocketLoaded);
					}
				}
				break;
		}

		return state;
	}
	#endregion
}
