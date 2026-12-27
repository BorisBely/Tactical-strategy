using System;
using UnityEngine;

[Serializable]
public struct UnitRagdollJointToneProfile
{
	public string BoneName;
	public Vector3 NeutralEulerDegrees;
	public float Spring;
	public float Damper;
	public float MaxTorque;
	public float DeadbandDegrees;
	public float LowTwistSoftDegrees;
	public float HighTwistSoftDegrees;
	public float LimitSpring;
	public float LimitDamper;
	public float LimitMaxTorque;
}

public static class UnitRagdollToneDefaults
{
	public static UnitRagdollJointToneProfile[] CreateJointProfiles()
	{
		return new[]
		{
			Profile("Spine_01", new Vector3(0f, 0f, 4f), 2f, 0.3f, 0.6f, 2f, 0f, 0f, 0f, 0f, 0f),
			Profile("Spine_02", new Vector3(0f, 0f, 4f), 2f, 0.3f, 0.6f, 2f, 0f, 0f, 0f, 0f, 0f),
			Profile("Spine_03", new Vector3(0f, 0f, 4f), 1.5f, 0.25f, 0.45f, 2f, 0f, 0f, 0f, 0f, 0f),
			Profile("Neck", Vector3.zero, 1.2f, 0.2f, 0.25f, 1.5f, 0f, 0f, 0f, 0f, 0f),
			Profile("Head", new Vector3(6f, 0f, 0f), 1f, 0.15f, 0.25f, 2f, 0f, 0f, 0f, 0f, 0f),
			Profile("Shoulder_L", new Vector3(0f, 45f, 45f), 1.5f, 0.25f, 0.4f, 3f, 0f, 0f, 0f, 0f, 0f),
			Profile("Shoulder_R", new Vector3(0f, 45f, 45f), 1.5f, 0.25f, 0.4f, 3f, 0f, 0f, 0f, 0f, 0f),
			Profile("Elbow_L", new Vector3(0f, 0f, -25f), 2f, 0.25f, 0.3f, 3f, 20f, 1.5f, 10f, 1.2f, 0.8f),
			Profile("Elbow_R", new Vector3(0f, 0f, -25f), 2f, 0.25f, 0.3f, 3f, 20f, 1.5f, 10f, 1.2f, 0.8f),
			Profile("Hand_L", Vector3.zero, 0f, 0f, 0f, 2f, 0f, 0f, 0f, 0f, 0f),
			Profile("Hand_R", Vector3.zero, 0f, 0f, 0f, 2f, 0f, 0f, 0f, 0f, 0f),
			Profile("UpperLeg_L", new Vector3(0f, -8f, 0f), 2.5f, 0.35f, 0.5f, 2f, 0f, 0f, 0f, 0f, 0f),
			Profile("UpperLeg_R", new Vector3(0f, -8f, 0f), 2.5f, 0.35f, 0.5f, 2f, 0f, 0f, 0f, 0f, 0f),
			Profile("LowerLeg_L", new Vector3(0f, 0f, -15f), 2.5f, 0.35f, 0.45f, 3f, 18f, 1.5f, 10f, 1.2f, 0.8f),
			Profile("LowerLeg_R", new Vector3(0f, 0f, -15f), 2.5f, 0.35f, 0.45f, 3f, 18f, 1.5f, 10f, 1.2f, 0.8f)
		};
	}

	private static UnitRagdollJointToneProfile Profile(
		string _boneName,
		Vector3 _neutralEulerDegrees,
		float _spring,
		float _damper,
		float _maxTorque,
		float _deadbandDegrees,
		float _lowTwistSoftDegrees,
		float _highTwistSoftDegrees,
		float _limitSpring,
		float _limitDamper,
		float _limitMaxTorque)
	{
		return new UnitRagdollJointToneProfile
		{
			BoneName = _boneName,
			NeutralEulerDegrees = _neutralEulerDegrees,
			Spring = _spring,
			Damper = _damper,
			MaxTorque = _maxTorque,
			DeadbandDegrees = _deadbandDegrees,
			LowTwistSoftDegrees = _lowTwistSoftDegrees,
			HighTwistSoftDegrees = _highTwistSoftDegrees,
			LimitSpring = _limitSpring,
			LimitDamper = _limitDamper,
			LimitMaxTorque = _limitMaxTorque
		};
	}
}

public static class UnitRagdollLimitMath
{
	public static Vector3 ComputeAngularImpulse(Rigidbody _body, Vector3 _worldAxis, float _deltaAngularSpeed)
	{
		if (_body == null || _worldAxis.sqrMagnitude < 0.000001f || Mathf.Abs(_deltaAngularSpeed) < 0.00001f)
			return Vector3.zero;

		Vector3 axis = _worldAxis.normalized;
		Quaternion inertiaFrame = _body.rotation * _body.inertiaTensorRotation;
		Vector3 localAxis = Quaternion.Inverse(inertiaFrame) * axis;
		Vector3 localAngularMomentum = Vector3.Scale(_body.inertiaTensor, localAxis) * _deltaAngularSpeed;
		return inertiaFrame * localAngularMomentum;
	}

	public static float ExtractTwistDegrees(Quaternion _deltaLocal, Vector3 _twistAxisLocal)
	{
		float axisLengthSq = _twistAxisLocal.sqrMagnitude;
		if (axisLengthSq < 0.0001f)
			return 0f;

		Vector3 axis = _twistAxisLocal / Mathf.Sqrt(axisLengthSq);
		float sinHalf = _deltaLocal.x * axis.x + _deltaLocal.y * axis.y + _deltaLocal.z * axis.z;
		float degrees = 2f * Mathf.Atan2(sinHalf, _deltaLocal.w) * Mathf.Rad2Deg;
		if (degrees > 180f)
			degrees -= 360f;
		else if (degrees < -180f)
			degrees += 360f;
		return degrees;
	}

	public static float ComputeSoftLimitTorque(
		float _jointTwistDegrees,
		float _lowTwistLimitDegrees,
		float _highTwistLimitDegrees,
		float _lowSoftZoneDegrees,
		float _highSoftZoneDegrees,
		float _limitSpring,
		float _limitDamper,
		float _twistOmega,
		float _maxTorque)
	{
		if (_maxTorque <= 0f || _limitSpring <= 0f)
			return 0f;

		float torque = 0f;
		bool insideSoftZone = false;
		if (_lowSoftZoneDegrees > 0f)
		{
			float lowZoneStart = _lowTwistLimitDegrees + _lowSoftZoneDegrees;
			if (_jointTwistDegrees < lowZoneStart)
			{
				float overlapDegrees = Mathf.Min(lowZoneStart - _jointTwistDegrees, _lowSoftZoneDegrees);
				torque -= _limitSpring * overlapDegrees * Mathf.Deg2Rad;
				insideSoftZone = true;
			}
		}

		if (_highSoftZoneDegrees > 0f)
		{
			float highZoneStart = _highTwistLimitDegrees - _highSoftZoneDegrees;
			if (_jointTwistDegrees > highZoneStart)
			{
				float overlapDegrees = Mathf.Min(_jointTwistDegrees - highZoneStart, _highSoftZoneDegrees);
				torque += _limitSpring * overlapDegrees * Mathf.Deg2Rad;
				insideSoftZone = true;
			}
		}

		if (insideSoftZone && _limitDamper > 0f)
			torque -= _limitDamper * _twistOmega;

		if (!float.IsFinite(torque))
			return 0f;
		return Mathf.Clamp(torque, -_maxTorque, _maxTorque);
	}
}
