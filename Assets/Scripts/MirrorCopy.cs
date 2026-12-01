using UnityEngine;

namespace SsrShort {

// The classic planar reflection trick, animated: a copy of the character
// slides out, flips upside down about the floor (scale y: 1 -> -1), and
// slides back under the original, where it follows the original's motion as
// its mirror image.
public sealed class MirrorCopy : TimeAnimator
{
    [field:SerializeField] public TimeAnimator Source { get; set; }
    [field:SerializeField] public Transform Original { get; set; }
    [field:SerializeField] public Transform Copy { get; set; }
    [field:SerializeField] public float FloorY { get; set; }
    [field:SerializeField] public Vector3 SideOffset { get; set; } = new Vector3(1.1f, 0, 0);

    // Pushed slightly away from the camera while overlapping the original
    [field:SerializeField] public Vector3 DepthOffset { get; set; } = new Vector3(0, 0, 0.04f);

    [field:SerializeField] public float OutStart { get; set; } = 0.6f;
    [field:SerializeField] public float OutDuration { get; set; } = 0.7f;
    [field:SerializeField] public float FlipStart { get; set; } = 1.5f;
    [field:SerializeField] public float FlipDuration { get; set; } = 0.8f;
    [field:SerializeField] public float BackStart { get; set; } = 2.6f;
    [field:SerializeField] public float BackDuration { get; set; } = 0.8f;
    [field:SerializeField] public float HopHeight { get; set; } = 0.12f;

    // Sinks during the first half of the flip (keeps the squashed copy
    // under the floor surface) and rises back while sliding under the
    // original
    [field:SerializeField] public float SinkDepth { get; set; }

    public override void Evaluate(float time)
    {
        Source?.Evaluate(time);

        var visible = time >= OutStart;
        if (Copy.gameObject.activeSelf != visible) Copy.gameObject.SetActive(visible);
        if (!visible) return;

        var o = Ease.Smoother((time - OutStart) / OutDuration);
        var f = Ease.Smoother((time - FlipStart) / FlipDuration);
        var b = Ease.Smoother((time - BackStart) / BackDuration);
        var flip = 1 - 2 * f;

        // The sink leads the flip: fully down by the time the copy is flat
        var k = Ease.Smoother((time - FlipStart) / (FlipDuration * 0.5f));

        // Small hops while sliding (sells the "moving copy")
        var hop = HopHeight * (Arc((time - OutStart) / OutDuration) +
                               Arc((time - BackStart) / BackDuration));

        var offset = SideOffset * (o - b) + DepthOffset * (1 - o) +
                     Vector3.down * (SinkDepth * (k - b));

        var p = Original.position;
        var y = FloorY + flip * (p.y - FloorY + hop);
        Copy.position = new Vector3(p.x, y, p.z) + offset;

        // Mirrored about a horizontal plane: S R = R' S with R' = S R S,
        // which flips the x and z components of the quaternion.
        var q = Original.rotation;
        Copy.rotation = flip < 0 ? new Quaternion(-q.x, q.y, -q.z, q.w) : q;
        var s = Original.localScale;
        Copy.localScale = new Vector3(s.x, s.y * flip, s.z);
    }

    static float Arc(float x) => x > 0 && x < 1 ? 4 * x * (1 - x) : 0;
}

} // namespace SsrShort
