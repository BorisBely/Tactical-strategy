/// <summary>Глобально уникальные идентификаторы выстрелов/взрывов для агрегации урона.</summary>
public static class DamageBatchIds
{
	private static long s_NextId;

	public static long Next()
	{
		s_NextId++;
		if (s_NextId <= 0L)
			s_NextId = 1L;
		return s_NextId;
	}
}
