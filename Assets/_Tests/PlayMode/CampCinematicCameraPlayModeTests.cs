using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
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

	[UnityTest]
	public IEnumerator Camera_TransitionWithinOneSecond_AndQERotatesAroundTarget()
	{
		var input = new InputTestFixture();
		input.Setup();
		var cameraObject = new GameObject("CampCinematicManualOrbitTestCamera");
		cameraObject.transform.position = new Vector3(0f, 18f, -28f);
		cameraObject.transform.LookAt(new Vector3(0f, 1f, 4f));
		var camera = cameraObject.AddComponent<Camera>();
		camera.fieldOfView = 60f;
		cameraObject.AddComponent<RtsSceneFlyCameraController>();
		var cinematic = cameraObject.AddComponent<CampCinematicCameraController>();
		var target = new GameObject("CampCinematicManualOrbitTestTarget");
		target.transform.position = Vector3.zero;
		target.transform.rotation = Quaternion.identity;
		Keyboard keyboard = InputSystem.AddDevice<Keyboard>();

		try
		{
			FieldInfo firstDuration = typeof(CampCinematicCameraController).GetField(
				"m_FirstTransitionDuration",
				BindingFlags.Instance | BindingFlags.NonPublic);
			FieldInfo switchDuration = typeof(CampCinematicCameraController).GetField(
				"m_SwitchTransitionDuration",
				BindingFlags.Instance | BindingFlags.NonPublic);
			Assert.That(firstDuration, Is.Not.Null);
			Assert.That(switchDuration, Is.Not.Null);
			Assert.That((float)firstDuration.GetValue(cinematic), Is.LessThanOrEqualTo(1f));
			Assert.That((float)switchDuration.GetValue(cinematic), Is.LessThanOrEqualTo(1f));

			SetPrivateField(cinematic, "m_OrbitDegrees", 0f);
			cinematic.SetTarget(target);
			yield return new WaitForSecondsRealtime(1.05f);

			FieldInfo phaseField = typeof(CampCinematicCameraController).GetField(
				"m_Phase",
				BindingFlags.Instance | BindingFlags.NonPublic);
			Assert.That(phaseField, Is.Not.Null);
			Assert.That(phaseField.GetValue(cinematic).ToString(), Is.Not.EqualTo("Transition"));

			Vector3 anchor = target.transform.position + Vector3.up * 1.45f;
			Vector3 before = cameraObject.transform.position;
			input.Press(keyboard.qKey);
			yield return new WaitForSecondsRealtime(0.35f);
			input.Release(keyboard.qKey);
			yield return null;

			Vector3 after = cameraObject.transform.position;
			Vector3 beforeDir = before - anchor;
			Vector3 afterDir = after - anchor;
			beforeDir.y = 0f;
			afterDir.y = 0f;
			Assert.That(Vector3.Angle(beforeDir, afterDir), Is.GreaterThan(3f));
			Assert.That(
				Mathf.Abs(Vector3.Distance(before, anchor) - Vector3.Distance(after, anchor)),
				Is.LessThan(0.25f));
			cinematic.Deactivate();
		}
		finally
		{
			Object.Destroy(target);
			Object.Destroy(cameraObject);
			input.TearDown();
		}
	}

	[UnityTest]
	public IEnumerator Camera_AvoidsNeighborUnit_AndKeepsFrontFraming()
	{
		var cameraObject = new GameObject("CampCinematicNeighborTestCamera");
		cameraObject.transform.position = new Vector3(0f, 18f, -28f);
		cameraObject.transform.LookAt(new Vector3(0f, 1f, 4f));
		var camera = cameraObject.AddComponent<Camera>();
		camera.fieldOfView = 60f;
		cameraObject.AddComponent<RtsSceneFlyCameraController>();
		var cinematic = cameraObject.AddComponent<CampCinematicCameraController>();

		var target = new GameObject("CampCinematicNeighborTestTarget");
		target.transform.position = Vector3.zero;
		target.transform.rotation = Quaternion.identity;

		GameObject neighbor = GameObject.CreatePrimitive(PrimitiveType.Capsule);
		neighbor.name = "CampCinematicNeighborUnit";
		neighbor.layer = 7;
		neighbor.transform.position = new Vector3(0f, 0.9f, 3.6f);
		neighbor.transform.localScale = new Vector3(0.7f, 0.9f, 0.7f);
		Collider neighborCollider = neighbor.GetComponent<Collider>();

		try
		{
			cinematic.SetTarget(target);
			yield return new WaitForSecondsRealtime(1.2f);

			Vector3 anchor = target.transform.position + Vector3.up * 1.45f;
			Vector3 cameraPosition = cameraObject.transform.position;
			Assert.That(Vector3.Distance(cameraPosition, anchor), Is.GreaterThanOrEqualTo(2.5f - 0.01f));
			Assert.That(
				Vector3.Dot(cameraPosition - target.transform.position, target.transform.forward),
				Is.GreaterThan(0f),
				"Camera must stay on the front side of the target.");
			Assert.That(
				Vector3.Distance(cameraPosition, neighborCollider.ClosestPoint(cameraPosition)),
				Is.GreaterThan(0.2f),
				"Camera must not sit inside or against a neighboring unit.");
			Assert.That(
				Physics.CheckSphere(cameraPosition, 0.2f, 1 << 7, QueryTriggerInteraction.Ignore),
				Is.False);

			Vector3 viewport = camera.WorldToViewportPoint(anchor);
			Assert.That(viewport.x, Is.InRange(0.78f, 0.94f));
			Assert.That(viewport.y, Is.InRange(0.42f, 0.62f));

			cinematic.Deactivate();
		}
		finally
		{
			Object.Destroy(neighbor);
			Object.Destroy(target);
			Object.Destroy(cameraObject);
		}
	}

	[UnityTest]
	public IEnumerator Camera_KeepsMinimumDistance_AndHidesBlockerInFront()
	{
		var cameraObject = new GameObject("CampCinematicBlockerTestCamera");
		cameraObject.transform.position = new Vector3(0f, 18f, -28f);
		cameraObject.transform.LookAt(new Vector3(0f, 1f, 4f));
		var camera = cameraObject.AddComponent<Camera>();
		camera.fieldOfView = 60f;
		cameraObject.AddComponent<RtsSceneFlyCameraController>();
		var cinematic = cameraObject.AddComponent<CampCinematicCameraController>();

		var target = new GameObject("CampCinematicBlockerTestTarget");
		target.transform.position = Vector3.zero;
		target.transform.rotation = Quaternion.identity;

		GameObject wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
		wall.name = "CampCinematicBlockerWall";
		wall.transform.position = new Vector3(0f, 4f, 0.9f);
		wall.transform.localScale = new Vector3(20f, 10f, 0.2f);
		Renderer wallRenderer = wall.GetComponent<Renderer>();

		try
		{
			cinematic.SetTarget(target);
			yield return new WaitForSecondsRealtime(1.2f);

			Vector3 anchor = target.transform.position + Vector3.up * 1.45f;
			Vector3 cameraPosition = cameraObject.transform.position;
			Assert.That(
				Vector3.Distance(cameraPosition, anchor),
				Is.GreaterThanOrEqualTo(2.5f - 0.01f),
				"Camera must never collapse closer than the framing minimum distance.");
			Assert.That(
				cameraPosition.z,
				Is.GreaterThan(3.5f),
				"When no clear angle exists, the camera must keep the central front angle.");
			Assert.That(Mathf.Abs(cameraPosition.x), Is.LessThan(0.5f));
			Assert.That(
				wallRenderer.forceRenderingOff,
				Is.True,
				"The mesh blocking the line between the camera and the target must be hidden.");

			Vector3 viewport = camera.WorldToViewportPoint(anchor);
			Assert.That(viewport.x, Is.InRange(0.78f, 0.94f));
			Assert.That(viewport.y, Is.InRange(0.42f, 0.62f));

			cinematic.Deactivate();
			Assert.That(
				wallRenderer.forceRenderingOff,
				Is.False,
				"Hidden occluders must be restored when the cinematic camera is deactivated.");
		}
		finally
		{
			Object.Destroy(wall);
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
