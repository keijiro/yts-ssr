using UnityEngine;

namespace SsrShort {

// A floating coin that flips over at regular intervals with a small hop.
// The coin lies flat with its front face toward +Y.
public sealed class CoinFlip : TimeAnimator
{
    [field:SerializeField] public Transform Target { get; set; }
    [field:SerializeField] public Vector3 Position { get; set; }
    [field:SerializeField] public float Yaw { get; set; }
    [field:SerializeField] public float YawSpeed { get; set; } = 6;
    [field:SerializeField] public float Bob { get; set; } = 0.03f;
    [field:SerializeField] public float BobRate { get; set; } = 0.6f;
    [field:SerializeField] public float FirstFlip { get; set; } = 0.8f;
    [field:SerializeField] public float Interval { get; set; } = 1.6f;
    [field:SerializeField] public float FlipDuration { get; set; } = 0.55f;
    [field:SerializeField] public float HopHeight { get; set; } = 0.3f;

    public override void Evaluate(float time)
    {
        var angle = 0f;
        var hop = 0f;
        if (time >= FirstFlip)
        {
            var k = Mathf.FloorToInt((time - FirstFlip) / Interval);
            var x = (time - FirstFlip - k * Interval) / FlipDuration;
            angle = 180 * (k + Ease.Smoother(x));
            if (x < 1) hop = HopHeight * 4 * x * (1 - x);
        }
        var bob = Bob * Mathf.Sin(2 * Mathf.PI * BobRate * time);
        Target.localPosition = Position + Vector3.up * (bob + hop);
        Target.localRotation = Quaternion.Euler(0, Yaw + YawSpeed * time, 0) * Quaternion.Euler(angle, 0, 0);
    }
}

} // namespace SsrShort
