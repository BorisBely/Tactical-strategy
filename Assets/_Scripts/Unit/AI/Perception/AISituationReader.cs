/// <summary>
/// ARCH.2.9.2: thin read-only adapter over <see cref="AIPerceptionSensor"/> / <see cref="IPerceivedContactRegistry"/>.
/// Prefers sensor cache (Perception contour owns rebuild). Registry-only build is for EditMode tests without sensor.
/// </summary>
public sealed class AISituationReader : IAISituationReader
{
	#region Private Fields
	private AIPerceptionSensor m_Sensor;
	private IPerceivedContactRegistry m_Registry;
	private readonly AIPerceptionFrameScratch m_Scratch = new AIPerceptionFrameScratch();
	#endregion

	#region Public Methods
	public void Bind(AIPerceptionSensor _sensor, IPerceivedContactRegistry _registry)
	{
		m_Sensor = _sensor;
		m_Registry = _registry;
	}

	public AIPerceptionFrame Read()
	{
		PerfDiagWork.AiPerceptionReads++;
		if (m_Sensor != null)
			return m_Sensor.CurrentFrame;

		if (m_Registry != null)
			return AIPerceptionFrameBuilder.Build(m_Registry, m_Scratch);

		return AIPerceptionFrame.Empty;
	}
	#endregion
}
