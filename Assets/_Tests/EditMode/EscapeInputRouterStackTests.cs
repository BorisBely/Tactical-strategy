using NUnit.Framework;

public sealed class EscapeInputRouterStackTests
{
	private int m_FirstCalls;
	private int m_SecondCalls;

	[SetUp]
	public void SetUp()
	{
		EscapeInputRouter.ClearLayersForTests();
		m_FirstCalls = 0;
		m_SecondCalls = 0;
	}

	[TearDown]
	public void TearDown()
	{
		EscapeInputRouter.ClearLayersForTests();
	}

	[Test]
	public void TopLayer_CancelsBeforeLowerLayer()
	{
		object first = new object();
		object second = new object();

		EscapeInputRouter.Push(first, () =>
		{
			m_FirstCalls++;
			return true;
		});
		EscapeInputRouter.Push(second, () =>
		{
			m_SecondCalls++;
			return true;
		});

		Assert.That(EscapeInputRouter.TryHandleTopLayer(), Is.True);
		Assert.That(m_SecondCalls, Is.EqualTo(1));
		Assert.That(m_FirstCalls, Is.EqualTo(0));
		Assert.That(EscapeInputRouter.LayerCount, Is.EqualTo(2));
	}

	[Test]
	public void InactiveTopLayer_FallsThroughToNextLayer()
	{
		object first = new object();
		object second = new object();

		EscapeInputRouter.Push(first, () =>
		{
			m_FirstCalls++;
			return true;
		});
		EscapeInputRouter.Push(second, () =>
		{
			m_SecondCalls++;
			return false;
		});

		Assert.That(EscapeInputRouter.TryHandleTopLayer(), Is.True);
		Assert.That(m_SecondCalls, Is.EqualTo(1));
		Assert.That(m_FirstCalls, Is.EqualTo(1));
		Assert.That(EscapeInputRouter.LayerCount, Is.EqualTo(1));
	}

	[Test]
	public void HandlerRemovedDuringHandling_IsNotLeftInStack()
	{
		object owner = new object();

		EscapeInputRouter.Push(owner, () =>
		{
			EscapeInputRouter.Remove(owner);
			return true;
		});

		Assert.That(EscapeInputRouter.TryHandleTopLayer(), Is.True);
		Assert.That(EscapeInputRouter.LayerCount, Is.EqualTo(0));
		Assert.That(EscapeInputRouter.IsLayerActive(owner), Is.False);
	}

	[Test]
	public void RePush_SameOwnerMovesToTop()
	{
		object first = new object();
		object second = new object();
		int firstVersion = 0;
		int secondVersion = 0;

		EscapeInputRouter.Push(first, () =>
		{
			firstVersion = 1;
			return true;
		});
		EscapeInputRouter.Push(second, () =>
		{
			secondVersion = 1;
			return true;
		});
		EscapeInputRouter.Push(first, () =>
		{
			firstVersion = 2;
			return true;
		});

		Assert.That(EscapeInputRouter.LayerCount, Is.EqualTo(2));
		Assert.That(EscapeInputRouter.TryHandleTopLayer(), Is.True);
		Assert.That(firstVersion, Is.EqualTo(2));
		Assert.That(secondVersion, Is.EqualTo(0));
	}

	[Test]
	public void EmptyStack_ReturnsFalse()
	{
		Assert.That(EscapeInputRouter.TryHandleTopLayer(), Is.False);
	}

	[Test]
	public void PushNullOwnerOrHandler_IsIgnored()
	{
		EscapeInputRouter.Push(null, () => true);
		EscapeInputRouter.Push(new object(), null);

		Assert.That(EscapeInputRouter.LayerCount, Is.EqualTo(0));
	}
}
