using UnityEngine;

namespace SsrShort {

// Camera on an orbit around a pivot. Each parameter can be animated with a
// linear rate and an additive curve (empty curves evaluate to zero).
public sealed class OrbitCamera : TimeAnimator
{
    [field:SerializeField] public Transform[] Targets { get; set; }
    [field:SerializeField] public Vector3 Pivot { get; set; } = new Vector3(0, 0.5f, 0);
    [field:SerializeField] public float Distance { get; set; } = 5;
    [field:SerializeField] public float Pitch { get; set; } = 20;
    [field:SerializeField] public float Yaw { get; set; }

    // Extra tilt applied after positioning (positive = look down, which
    // moves the subject up in the frame)
    [field:SerializeField] public float PitchOffset { get; set; }

    [field:SerializeField] public float YawSpeed { get; set; }
    [field:SerializeField] public float PushIn { get; set; }      // m/s
    [field:SerializeField] public float RiseSpeed { get; set; }   // m/s (pivot height)

    [field:SerializeField] public AnimationCurve YawCurve { get; set; } = new AnimationCurve();
    [field:SerializeField] public AnimationCurve PitchCurve { get; set; } = new AnimationCurve();
    [field:SerializeField] public AnimationCurve TiltCurve { get; set; } = new AnimationCurve();
    [field:SerializeField] public AnimationCurve DistanceCurve { get; set; } = new AnimationCurve();

    public override void Evaluate(float time)
    {
        var yaw = Yaw + YawSpeed * time + Eval(YawCurve, time);
        var pitch = Pitch + Eval(PitchCurve, time);
        var dist = Distance - PushIn * time + Eval(DistanceCurve, time);
        var pivot = Pivot + Vector3.up * RiseSpeed * time;
        var rot = Quaternion.Euler(pitch, yaw, 0);
        var pos = pivot - rot * Vector3.forward * dist;
        var aim = Quaternion.Euler(pitch + PitchOffset + Eval(TiltCurve, time), yaw, 0);
        foreach (var t in Targets) t.SetPositionAndRotation(pos, aim);
    }

    static float Eval(AnimationCurve curve, float time)
      => curve != null && curve.length > 0 ? curve.Evaluate(time) : 0;
}

} // namespace SsrShort
