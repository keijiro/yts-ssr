using UnityEngine;

namespace SsrShort {

// Simple procedural motion for props: bounce, slide, and spin
public sealed class PropMotion : TimeAnimator
{
    [field:SerializeField] public Vector3 BasePosition { get; set; }
    [field:SerializeField] public Vector3 BaseEuler { get; set; }
    [field:SerializeField] public float Phase { get; set; }

    [field:SerializeField] public float BounceHeight { get; set; }
    [field:SerializeField] public float BouncePeriod { get; set; } = 1;
    [field:SerializeField] public float Squash { get; set; } = 0.15f;

    [field:SerializeField] public Vector3 SlideOffset { get; set; }
    [field:SerializeField] public float SlidePeriod { get; set; } = 2;

    [field:SerializeField] public Vector3 SpinAxis { get; set; } = Vector3.up;
    [field:SerializeField] public float SpinSpeed { get; set; }

    public override void Evaluate(float time)
    {
        var t = time + Phase;
        var pos = BasePosition;
        var scale = Vector3.one;

        if (BounceHeight > 0)
        {
            var h = Mathf.Repeat(t / BouncePeriod, 1);
            pos.y += BounceHeight * 4 * h * (1 - h);
            var contact = Mathf.Exp(-Mathf.Pow(Mathf.Min(h, 1 - h) / 0.06f, 2));
            var sy = 1 - Squash * contact;
            scale = new Vector3(1 / Mathf.Sqrt(sy), sy, 1 / Mathf.Sqrt(sy));
        }

        if (SlideOffset != Vector3.zero)
        {
            // Dash to the other end, rest, and dash back
            var x = Mathf.Repeat(t / SlidePeriod, 1);
            var u = x < 0.5f ? Ease.Smoother(x * 4) : 1 - Ease.Smoother((x - 0.5f) * 4);
            pos += SlideOffset * u;
        }

        var rot = Quaternion.Euler(BaseEuler);
        if (SpinSpeed != 0) rot = Quaternion.AngleAxis(SpinSpeed * t, SpinAxis) * rot;

        transform.localPosition = pos;
        transform.localRotation = rot;
        transform.localScale = Vector3.Scale(scale, _baseScale);
    }

    [SerializeField, HideInInspector] Vector3 _baseScale = Vector3.one;

    public void CaptureBase()
    {
        BasePosition = transform.localPosition;
        BaseEuler = transform.localEulerAngles;
        _baseScale = transform.localScale;
    }
}

} // namespace SsrShort
