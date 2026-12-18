using NUnit.Framework;

public sealed class InventoryScrollCullMathTests
{
	[TestCase(0f, 100f, 0f, 100f, 0f, true)]
	[TestCase(-200f, -100f, 0f, 100f, 0f, false)]
	[TestCase(200f, 300f, 0f, 100f, 0f, false)]
	[TestCase(-100f, 0f, 0f, 100f, 0f, true)]
	[TestCase(100f, 200f, 0f, 100f, 0f, true)]
	[TestCase(-150f, -100f, 0f, 100f, 0f, false)]
	[TestCase(-150f, -100f, 0f, 100f, 50f, false)]
	[TestCase(-100f, -40f, 0f, 100f, 50f, true)]
	[TestCase(200f, 250f, 0f, 100f, 50f, false)]
	[TestCase(120f, 180f, 0f, 100f, 50f, true)]
	[TestCase(100f, 200f, 0f, 100f, 0f, true)]
	[TestCase(101f, 200f, 0f, 100f, 0f, false)]
	[TestCase(-200f, -101f, 0f, 100f, 0f, false)]
	[TestCase(50f, -50f, 0f, 100f, 0f, true)]
	[TestCase(0f, 100f, 100f, 0f, 0f, true)]
	[TestCase(-200f, -110f, 0f, 100f, -50f, false)]
	public void IntersectsVerticalWindow_ChecksBoundsAndBuffer(
		float _itemMinY,
		float _itemMaxY,
		float _windowMinY,
		float _windowMaxY,
		float _buffer,
		bool _expected)
	{
		bool actual = InventoryScrollCullMath.IntersectsVerticalWindow(
			_itemMinY,
			_itemMaxY,
			_windowMinY,
			_windowMaxY,
			_buffer);
		Assert.That(actual, Is.EqualTo(_expected));
	}
}
