using UnityEngine;

namespace SsrShort {

// Standing character with a gentle sway, head tilt, forward lean, and breath
public sealed class CharacterIdle : TimeAnimator
{
    [field:SerializeField] public Transform Target { get; set; }
    [field:SerializeField] public Vector3 Position { get; set; }
    [field:SerializeField] public float Yaw { get; set; }
    [field:SerializeField] public float SwayAngle { get; set; } = 8;
    [field:SerializeField] public float SwayRate { get; set; } = 0.3f;
    [field:SerializeField] public float BreathRate { get; set; } = 0.9f;
    [field:SerializeField] public float BreathAmount { get; set; } = 0.025f;
    [field:SerializeField] public float TiltAngle { get; set; } = 5;
    [field:SerializeField] public float TiltRate { get; set; } = 0.21f;
    [field:SerializeField] public float LeanAngle { get; set; }
    [field:SerializeField] public float LeanSwing { get; set; }

    // Half the width of the feet. The tilt rolls the body about the root,
    // which sinks one foot into the floor; this lifts the root to keep that
    // foot on the floor (0 = no lift).
    [field:SerializeField] public float FootSpan { get; set; }

    public override void Evaluate(float time)
    {
        var yaw = Yaw + SwayAngle * Mathf.Sin(2 * Mathf.PI * SwayRate * time);
        var tilt = TiltAngle * Mathf.Sin(2 * Mathf.PI * TiltRate * time + 1);
        var lean = LeanAngle + LeanSwing * Mathf.Sin(2 * Mathf.PI * TiltRate * 0.5f * time + 2);
        var breath = Mathf.Sin(2 * Mathf.PI * BreathRate * time);
        var sy = 1 + BreathAmount * breath;

        var lift = FootSpan * Mathf.Abs(Mathf.Sin(tilt * Mathf.Deg2Rad));
        Target.localPosition = Position + Vector3.up * lift;
        Target.localRotation = Quaternion.Euler(0, yaw, 0) * Quaternion.Euler(lean, 0, tilt);
        Target.localScale = new Vector3(1 / Mathf.Sqrt(sy), sy, 1 / Mathf.Sqrt(sy));
    }
}

} // namespace SsrShort
