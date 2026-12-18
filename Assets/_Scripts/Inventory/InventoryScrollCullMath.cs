/// <summary>
/// Чистая математика вертикального окна видимости для culling списков UI.
/// </summary>
public static class InventoryScrollCullMath
{
	public static bool IntersectsVerticalWindow(
		float _itemMinY,
		float _itemMaxY,
		float _windowMinY,
		float _windowMaxY,
		float _buffer)
	{
		if (_itemMinY > _itemMaxY)
		{
			float swap = _itemMinY;
			_itemMinY = _itemMaxY;
			_itemMaxY = swap;
		}

		if (_windowMinY > _windowMaxY)
		{
			float swap = _windowMinY;
			_windowMinY = _windowMaxY;
			_windowMaxY = swap;
		}

		float buffer = _buffer < 0f ? 0f : _buffer;
		return _itemMaxY >= _windowMinY - buffer &&
		       _itemMinY <= _windowMaxY + buffer;
	}
}
