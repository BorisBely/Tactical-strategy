using UnityEngine;

[DisallowMultipleComponent]
public sealed class CoverShowcaseStationSpec : MonoBehaviour
{
	#region Serialized Fields
	[SerializeField] private string m_Number = "1";
	[SerializeField] private string m_Title = "Укрытие";
	[SerializeField] private string m_CoverInfo = "";
	[SerializeField] private string m_PeekInfo = "";
	[SerializeField] private string m_HideInfo = "";
	[SerializeField] private string m_Note = "";
	[SerializeField] private Transform m_Anchor;
	[SerializeField] private Transform m_LabelAnchor;
	[SerializeField] private ProtectionZoneType m_ZoneType = ProtectionZoneType.Wall;
	[SerializeField] private bool m_RestrictZoneType = true;
	[SerializeField] private CoverPeekKind m_PeekKindFilter = CoverPeekKind.None;
	[SerializeField] private float m_SlotSearchPadding = 0.6f;
	[SerializeField] private float m_ZoneCenterTolerance = -1f;
	[SerializeField] private float m_BayMinX;
	[SerializeField] private float m_BayMaxX;
	[SerializeField] private bool m_RestrictPeekSide;
	[SerializeField] private bool m_FixedPeekEnabled;
	[SerializeField] private float m_FixedPeekRightOffset;
	[SerializeField] private float m_FixedPeekForwardOffset;
	[SerializeField] private int m_FixedPeekLeanLevel;
	[SerializeField] private int m_FixedPeekLeanSide;
	[SerializeField] private Vector3 m_TargetOrbitCenter;
	[SerializeField] private float m_TargetOrbitRadius = 6f;
	[SerializeField] private float m_TargetAngleDegrees;
	[SerializeField] private bool m_TargetSliderEnabled = true;
	[SerializeField] private float m_TargetSliderMinAngleDegrees;
	[SerializeField] private float m_TargetSliderMaxAngleDegrees = 360f;
	[SerializeField] private Vector3 m_HidePositionOffset;
	#endregion

	#region Public Properties
	public string Number => m_Number;
	public string Title => m_Title;
	public string CoverInfo => m_CoverInfo;
	public string PeekInfo => m_PeekInfo;
	public string HideInfo => m_HideInfo;
	public string Note => m_Note;
	public Transform Anchor => m_Anchor;
	public Transform LabelAnchor => m_LabelAnchor;
	public ProtectionZoneType ZoneType => m_ZoneType;
	public bool RestrictZoneType => m_RestrictZoneType;
	public CoverPeekKind PeekKindFilter => m_PeekKindFilter;
	public float SlotSearchPadding => m_SlotSearchPadding;
	public float ZoneCenterTolerance => m_ZoneCenterTolerance;
	public float BayMinX => m_BayMinX;
	public float BayMaxX => m_BayMaxX;
	public bool RestrictPeekSide => m_RestrictPeekSide;
	public bool FixedPeekEnabled => m_FixedPeekEnabled;
	public float FixedPeekRightOffset => m_FixedPeekRightOffset;
	public float FixedPeekForwardOffset => m_FixedPeekForwardOffset;
	public int FixedPeekLeanLevel => m_FixedPeekLeanLevel;
	public int FixedPeekLeanSide => m_FixedPeekLeanSide;
	public Vector3 TargetOrbitCenter => m_TargetOrbitCenter;
	public float TargetOrbitRadius => m_TargetOrbitRadius;
	public float TargetAngleDegrees => m_TargetAngleDegrees;
	public bool TargetSliderEnabled => m_TargetSliderEnabled;
	public float TargetSliderMinAngleDegrees => m_TargetSliderMinAngleDegrees;
	public float TargetSliderMaxAngleDegrees => m_TargetSliderMaxAngleDegrees;
	public Vector3 HidePositionOffset => m_HidePositionOffset;
	#endregion

	#region Public Methods
	public void SetBayBounds(float _minX, float _maxX)
	{
		m_BayMinX = _minX;
		m_BayMaxX = _maxX;
	}

	public void Configure(
		string _number,
		string _title,
		string _coverInfo,
		string _peekInfo,
		string _hideInfo,
		string _note,
		Transform _anchor,
		Transform _labelAnchor,
		ProtectionZoneType _zoneType,
		bool _restrictZoneType,
		CoverPeekKind _peekKindFilter,
		float _slotSearchPadding,
		float _zoneCenterTolerance)
	{
		m_Number = _number;
		m_Title = _title;
		m_CoverInfo = _coverInfo;
		m_PeekInfo = _peekInfo;
		m_HideInfo = _hideInfo;
		m_Note = _note;
		m_Anchor = _anchor;
		m_LabelAnchor = _labelAnchor;
		m_ZoneType = _zoneType;
		m_RestrictZoneType = _restrictZoneType;
		m_PeekKindFilter = _peekKindFilter;
		m_SlotSearchPadding = Mathf.Max(0.05f, _slotSearchPadding);
		m_ZoneCenterTolerance = _zoneCenterTolerance;
	}

	public void ConfigureFixedPeek(
		float _rightOffset,
		float _forwardOffset,
		int _leanLevel,
		int _leanSide)
	{
		m_RestrictPeekSide = true;
		m_FixedPeekEnabled = true;
		m_FixedPeekRightOffset = _rightOffset;
		m_FixedPeekForwardOffset = _forwardOffset;
		m_FixedPeekLeanLevel = Mathf.Max(0, _leanLevel);
		m_FixedPeekLeanSide = Mathf.Clamp(_leanSide, -1, 1);
	}

	public void ConfigureTargetOrbit(
		Vector3 _center,
		float _radiusMeters,
		float _startAngleDegrees,
		float _sliderMinDegrees = 0f,
		float _sliderMaxDegrees = 360f)
	{
		m_TargetOrbitCenter = _center;
		m_TargetOrbitCenter.y = 0f;
		m_TargetOrbitRadius = Mathf.Max(0.5f, _radiusMeters);
		m_TargetAngleDegrees = _startAngleDegrees;
		m_TargetSliderEnabled = true;
		m_TargetSliderMinAngleDegrees = _sliderMinDegrees;
		m_TargetSliderMaxAngleDegrees = _sliderMaxDegrees;
	}

	public void SetHidePositionOffset(Vector3 _offset)
	{
		m_HidePositionOffset = _offset;
	}

	public bool AcceptsPeekKind(CoverPeekKind _kind)
	{
		if (m_PeekKindFilter == CoverPeekKind.None)
			return true;
		if (m_PeekKindFilter == CoverPeekKind.SideLeft || m_PeekKindFilter == CoverPeekKind.SideRight)
		{
			if (m_RestrictPeekSide)
				return _kind == m_PeekKindFilter;
			return _kind == CoverPeekKind.SideLeft || _kind == CoverPeekKind.SideRight;
		}

		return _kind == m_PeekKindFilter;
	}
	#endregion
}
