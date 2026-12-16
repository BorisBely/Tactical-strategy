using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class CampCinematicCameraPlayModeTests
{
	[UnityTest]
	public IEnumerator Camera_FramesTargetInRightViewport_AndKeepsPoseForRts()
	{
		var cameraObject = new GameObject("CampCinematicTestCamera");
		cameraObject.transform.position = new Vector3(0f, 18f, -28f);
		cameraObject.transform.LookAt(new Vector3(0f, 1f, 4f));
		var camera = cameraObject.AddComponent<Camera>();
		camera.fieldOfView = 60f;
		var rts = cameraObject.AddComponent<RtsSceneFlyCameraController>();
		var cinematic = cameraObject.AddComponent<CampCinematicCameraController>();

		var target = new GameObject("CampCinematicTestTarget");
		target.transform.position = Vector3.zero;
		target.transform.rotation = Quaternion.identity;

		Vector3 rtsPosition = cameraObject.transform.position;
		Quaternion rtsRotation = cameraObject.transform.rotation;

		try
		{
			cinematic.SetTarget(target);
			Assert.That(cinematic.IsActive, Is.True);
			Assert.That(cinematic.Target, Is.SameAs(target));
			Assert.That(rts.enabled, Is.False);

			yield return new WaitForSecondsRealtime(2.4f);

			Vector3 anchor = target.transform.position + Vector3.up * 1.45f;
			Vector3 viewport = camera.WorldToViewportPoint(anchor);
			Assert.That(viewport.z, Is.GreaterThan(0f));
			Assert.That(viewport.x, Is.InRange(0.78f, 0.94f));
			Assert.That(viewport.y, Is.InRange(0.42f, 0.62f));
			Assert.That(cameraObject.transform.position.z, Is.GreaterThan(1.5f));

			Vector3 cinematicPosition = cameraObject.transform.position;
			Quaternion cinematicRotation = cameraObject.transform.rotation;
			cinematic.Deactivate();
			Assert.That(cinematic.IsActive, Is.False);
			Assert.That(rts.enabled, Is.True);
			Assert.That(Vector3.Distance(cameraObject.transform.position, cinematicPosition), Is.LessThan(0.01f));
			Assert.That(Quaternion.Angle(cameraObject.transform.rotation, cinematicRotation), Is.LessThan(0.5f));

			yield return null;
			Assert.That(Vector3.Distance(cameraObject.transform.position, rtsPosition), Is.GreaterThan(1f));
			Assert.That(Quaternion.Angle(cameraObject.transform.rotation, rtsRotation), Is.GreaterThan(1f));
		}
		finally
		{
			Object.Destroy(target);
			Object.Destroy(cameraObject);
		}
	}

	[UnityTest]
	public IEnumerator Camera_OrbitIsSlow_AndStopsAtConfiguredAngle()
	{
		var cameraObject = new GameObject("CampCinematicSlowOrbitTestCamera");
		cameraObject.transform.position = new Vector3(0f, 18f, -28f);
		cameraObject.transform.LookAt(new Vector3(0f, 1f, 4f));
		var camera = cameraObject.AddComponent<Camera>();
		camera.fieldOfView = 60f;
		cameraObject.AddComponent<RtsSceneFlyCameraController>();
		var cinematic = cameraObject.AddComponent<CampCinematicCameraController>();

		var target = new GameObject("CampCinematicSlowOrbitTestTarget");
		target.transform.position = Vector3.zero;
		target.transform.rotation = Quaternion.identity;

		try
		{
			FieldInfo orbitDuration = typeof(CampCinematicCameraController).GetField(
				"m_OrbitDuration",
				BindingFlags.Instance | BindingFlags.NonPublic);
			FieldInfo orbitDegrees = typeof(CampCinematicCameraController).GetField(
				"m_OrbitDegrees",
				BindingFlags.Instance | BindingFlags.NonPublic);
			Assert.That(orbitDuration, Is.Not.Null);
			Assert.That(orbitDegrees, Is.Not.Null);
			Assert.That((float)orbitDuration.GetValue(cinematic), Is.EqualTo(30f).Within(0.01f));
			Assert.That((float)orbitDegrees.GetValue(cinematic), Is.EqualTo(10f).Within(0.01f));

			SetPrivateField(cinematic, "m_FirstTransitionDuration", 0.05f);
			SetPrivateField(cinematic, "m_SwitchTransitionDuration", 0.05f);
			SetPrivateField(cinematic, "m_OrbitDuration", 0.3f);
			SetPrivateField(cinematic, "m_OrbitDegrees", 10f);

			cinematic.SetTarget(target);
			yield return new WaitForSecondsRealtime(0.25f);
			Quaternion orbitRotation = cameraObject.transform.rotation;
			yield return new WaitForSecondsRealtime(0.45f);
			Quaternion settledRotation = cameraObject.transform.rotation;
			Assert.That(Quaternion.Angle(orbitRotation, settledRotation), Is.GreaterThan(0.1f));

			yield return new WaitForSecondsRealtime(0.3f);
			Quaternion heldRotation = cameraObject.transform.rotation;
			Assert.That(Quaternion.Angle(settledRotation, heldRotation), Is.LessThan(0.02f),
				"Camera must stop after completing the configured orbit angle.");

			cinematic.Deactivate();
		}
		finally
		{
			Object.Destroy(target);
			Object.Destroy(cameraObject);
		}
	}

	private static void SetPrivateField<T>(object _target, string _fieldName, T _value)
	{
		FieldInfo field = _target.GetType().GetField(_fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
		Assert.That(field, Is.Not.Null, $"Field '{_fieldName}' not found.");
		field.SetValue(_target, _value);
	}
}
