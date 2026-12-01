using UnityEngine;

namespace SsrShort {

// Slow horizontal drift snapped to the pixel grid (clouds on the 2D stage)
public sealed class PixelDrift : TimeAnimator
{
    [field:SerializeField] public Vector3 Origin { get; set; }
    [field:SerializeField] public float Speed { get; set; } = 3;      // pixels per second
    [field:SerializeField] public float WrapWidth { get; set; } = 200;
    [field:SerializeField] public float WrapMin { get; set; } = -40;
    [field:SerializeField] public float BobAmount { get; set; }
    [field:SerializeField] public float BobRate { get; set; } = 1;

    public override void Evaluate(float time)
    {
        var x = Origin.x + Speed * time;
        if (WrapWidth > 0) x = WrapMin + Mathf.Repeat(x - WrapMin, WrapWidth);
        var y = Origin.y + BobAmount * Mathf.Sin(2 * Mathf.PI * BobRate * time);
        // Sprites are centered; keep the corners on the grid for any size.
        var s = transform.localScale;
        var fx = (s.x % 2) * 0.5f;
        var fy = (s.y % 2) * 0.5f;
        transform.localPosition = new Vector3(Mathf.Round(x - fx) + fx, Mathf.Round(y - fy) + fy, Origin.z);
    }
}

} // namespace SsrShort
