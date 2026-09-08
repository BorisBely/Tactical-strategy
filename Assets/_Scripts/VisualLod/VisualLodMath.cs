using UnityEngine;

/// <summary>
/// Чистая математика скрытия визуала по дистанции. Без камеры и без MonoBehaviour.
/// </summary>
public static class VisualLodMath
{
	#region Constants
	public const float DefaultShowHysteresis = 1.15f;
	#endregion

	#region Public Methods
	public static bool ShouldBeVisible(
		float _distanceMeters,
		float _hideDistanceMeters,
		bool _currentlyVisible,
		float _showHysteresis = DefaultShowHysteresis)
	{
		if (_hideDistanceMeters <= 0f)
			return true;

		float hide = Mathf.Max(0f, _hideDistanceMeters);
		float show = hide * Mathf.Max(1f, _showHysteresis);
		if (_currentlyVisible)
			return _distanceMeters <= show;

		return _distanceMeters <= hide;
	}

	public static float MagPouchHideMeters(float _standardHideMeters, float _twelveGaugeHideMeters, bool _isTwelveGauge)
	{
		return _isTwelveGauge ? _twelveGaugeHideMeters : _standardHideMeters;
	}

	public static float ChestDecorationHideMeters(float _radioHideMeters, float _walkieHideMeters, bool _isWalkieTalkie)
	{
		return _isWalkieTalkie ? _walkieHideMeters : _radioHideMeters;
	}

	public static bool ApplyGameObject(
		GameObject _instance,
		float _distanceMeters,
		float _hideDistanceMeters,
		bool _currentlyVisible,
		float _showHysteresis,
		bool _forceVisible)
	{
		if (_instance == null)
			return _currentlyVisible;

		bool visible = _forceVisible ||
		               ShouldBeVisible(_distanceMeters, _hideDistanceMeters, _currentlyVisible, _showHysteresis);
		if (_instance.activeSelf != visible)
			_instance.SetActive(visible);

		return visible;
	}
	#endregion
}
