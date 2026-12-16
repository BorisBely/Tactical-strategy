using System;
using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(fileName = "NewGameDefaults", menuName = "Polygone/Profile/New Game Defaults", order = 33)]
public sealed class NewGameDefaults : ScriptableObject
{
	#region Serializable Types
	[Serializable]
	public sealed class UnitEntry
	{
		[SerializeField] private string m_Callsign;
		[SerializeField] private string m_TemplateId;
		[SerializeField] private UnitCombatRankDefinition m_Rank;
		[SerializeField] private int m_Gender;
		[SerializeField] private int m_SkinTone = 1;

		public string Callsign => m_Callsign;
		public string TemplateId => m_TemplateId;
		public UnitCombatRankDefinition Rank => m_Rank;
		public int Gender => m_Gender;
		public int SkinTone => m_SkinTone;

		public UnitEntry()
		{
		}

		public UnitEntry(
			string _callsign,
			string _templateId,
			UnitCombatRankDefinition _rank,
			int _gender = 0,
			int _skinTone = 1)
		{
			m_Callsign = _callsign;
			m_TemplateId = _templateId;
			m_Rank = _rank;
			m_Gender = _gender;
			m_SkinTone = _skinTone;
		}
	}

	[Serializable]
	public sealed class VehicleEntry
	{
		[SerializeField] private string m_ArchetypeId = "light_armored_car";
		[SerializeField] private GameObject m_Prefab;
		[SerializeField] private float m_MaxHealth = 500f;
		[SerializeField] private float m_CurrentHealth = 500f;
		[SerializeField] private bool m_IsDestroyed;

		public string ArchetypeId => m_ArchetypeId;
		public GameObject Prefab => m_Prefab;
		public float MaxHealth => m_MaxHealth;
		public float CurrentHealth => m_CurrentHealth;
		public bool IsDestroyed => m_IsDestroyed;

		public VehicleEntry()
		{
		}

		public VehicleEntry(
			string _archetypeId,
			GameObject _prefab,
			float _maxHealth = 500f,
			float _currentHealth = -1f,
			bool _isDestroyed = false)
		{
			m_ArchetypeId = _archetypeId;
			m_Prefab = _prefab;
			m_MaxHealth = Mathf.Max(1f, _maxHealth);
			m_CurrentHealth = _currentHealth < 0f ? m_MaxHealth : Mathf.Clamp(_currentHealth, 0f, m_MaxHealth);
			m_IsDestroyed = _isDestroyed;
		}
	}
	#endregion

	#region Serialized Fields
	[SerializeField] private string m_ProfileDisplayName = "Default Campaign";
	[SerializeField] private GameObject m_UnitPrefab;
	[SerializeField] private GameObject m_VehiclePrefab;
	[SerializeField] private EquipmentTemplateLibrary m_TemplateLibrary;
	[SerializeField] private AvailableEquipmentLibrary m_AvailableEquipmentLibrary;
	[SerializeField] private UnitCombatRankDefinition m_DefaultRank;
	[SerializeField] private List<UnitEntry> m_Units = new List<UnitEntry>();
	[SerializeField] private List<VehicleEntry> m_Vehicles = new List<VehicleEntry>();
	#endregion

	#region Public Properties
	public string ProfileDisplayName => m_ProfileDisplayName;
	public GameObject UnitPrefab => m_UnitPrefab;
	public GameObject VehiclePrefab => m_VehiclePrefab;
	public EquipmentTemplateLibrary TemplateLibrary => m_TemplateLibrary;
	public AvailableEquipmentLibrary AvailableEquipmentLibrary => m_AvailableEquipmentLibrary;
	public UnitCombatRankDefinition DefaultRank => m_DefaultRank;
	public IReadOnlyList<UnitEntry> Units => m_Units;
	public IReadOnlyList<VehicleEntry> Vehicles => m_Vehicles;
	#endregion

	#region Public Methods
#if UNITY_EDITOR
	public void EditorConfigure(
		string _profileDisplayName,
		GameObject _unitPrefab,
		GameObject _vehiclePrefab,
		EquipmentTemplateLibrary _templateLibrary,
		AvailableEquipmentLibrary _availableEquipmentLibrary,
		UnitCombatRankDefinition _defaultRank,
		List<UnitEntry> _units,
		List<VehicleEntry> _vehicles)
	{
		m_ProfileDisplayName = _profileDisplayName;
		m_UnitPrefab = _unitPrefab;
		m_VehiclePrefab = _vehiclePrefab;
		m_TemplateLibrary = _templateLibrary;
		m_AvailableEquipmentLibrary = _availableEquipmentLibrary;
		m_DefaultRank = _defaultRank;
		m_Units = _units ?? new List<UnitEntry>();
		m_Vehicles = _vehicles ?? new List<VehicleEntry>();
	}
#endif
	#endregion
}
