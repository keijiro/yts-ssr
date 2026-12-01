using UnityEngine;

namespace SsrShort {

// Procedural dance on the beat: a hop on every beat with squash and
// stretch, side steps with a body tilt, turns, and a spin every few bars.
public sealed class CharacterDance : TimeAnimator
{
    [field:SerializeField] public Transform Target { get; set; }
    [field:SerializeField] public Vector3 Position { get; set; }
    [field:SerializeField] public float Yaw { get; set; }
    [field:SerializeField] public float Bpm { get; set; } = 110;
    [field:SerializeField] public float Phase { get; set; }          // beats
    [field:SerializeField] public float HopHeight { get; set; } = 0.07f;
    [field:SerializeField] public float Squash { get; set; } = 0.1f;
    [field:SerializeField] public float StepWidth { get; set; } = 0.16f;
    [field:SerializeField] public float TiltAngle { get; set; } = 9;
    [field:SerializeField] public float TurnAngle { get; set; } = 22;
    [field:SerializeField] public int SpinEvery { get; set; } = 8;     // beats (0 = no spin)
    [field:SerializeField] public float SpinHeight { get; set; } = 0.22f;

    public override void Evaluate(float time)
    {
        var beat = time * Bpm / 60 + Phase;
        var b = Mathf.Repeat(beat, 1);

        // Hop on every beat
        var arc = 4 * b * (1 - b);
        var lift = HopHeight;
        var spin = 0f;

        // Spin: the last two beats of every SpinEvery beats merge into one
        // high jump with a full turn.
        if (SpinEvery >= 4)
        {
            var k = Mathf.FloorToInt(beat);
            var m = ((k % SpinEvery) + SpinEvery) % SpinEvery;
            if (m >= SpinEvery - 2)
            {
                var x = (m - (SpinEvery - 2) + b) / 2;
                arc = 4 * x * (1 - x);
                lift = SpinHeight;
                spin = 360 * Ease.Smoother(x);
                b = x;
            }
        }

        var height = lift * arc;
        var contact = Mathf.Exp(-Mathf.Pow(Mathf.Min(b, 1 - b) / 0.1f, 2));
        var sy = 1 - Squash * contact + Squash * 0.4f * arc;
        var sxz = 1 / Mathf.Sqrt(sy);

        // Side steps (two beats each side) with a tilt toward the step
        var side = Mathf.Sin(Mathf.PI * beat * 0.5f);
        var step = StepWidth * Mathf.Clamp(side * 1.6f, -1, 1);
        var tilt = -TiltAngle * Mathf.Cos(Mathf.PI * beat * 0.5f);
        var turn = TurnAngle * Mathf.Sin(Mathf.PI * beat * 0.25f);

        var rot = Quaternion.Euler(0, Yaw, 0);
        Target.localPosition = Position + rot * new Vector3(step, height, 0);
        Target.localRotation = Quaternion.Euler(0, Yaw + turn + spin, 0) * Quaternion.Euler(0, 0, tilt);
        Target.localScale = new Vector3(sxz, sy, sxz);
    }
}

} // namespace SsrShort
