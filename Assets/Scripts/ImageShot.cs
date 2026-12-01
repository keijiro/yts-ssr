using System;
using UnityEngine;

namespace SsrShort {

// A still image (e.g. a web page capture) with a slow zoom
public sealed class ImageShot : Shot
{
    // Public properties

    [field:SerializeField] public Texture Image { get; set; }

    // Zoom target (image uv, bottom-left origin)
    [field:SerializeField] public Vector2 Focus { get; set; } = new Vector2(0.5f, 0.5f);
    [field:SerializeField] public float ZoomFrom { get; set; } = 1;
    [field:SerializeField] public float ZoomTo { get; set; } = 1.3f;

    // Shot implementation

    public override void Render(double time, ShotContext context)
    {
        if (Image == null) return;

        // Slow and steady: ease in at the start, constant speed afterwards
        var x = Mathf.Clamp01((float)time / Duration);
        var e = x < 0.25f ? 2 * x * x : x - 0.125f;
        e /= 0.875f;
        var zoom = Mathf.Exp(Mathf.Lerp(Mathf.Log(ZoomFrom), Mathf.Log(ZoomTo), e));

        var rect = CompositeParams.ZoomRect(Focus, zoom, ZoomTo, Vector2.one * 0.5f);
        // Keep the view inside the image.
        rect.x = Mathf.Clamp(rect.x, 0, 1 - rect.z);
        rect.y = Mathf.Clamp(rect.y, 0, 1 - rect.w);

        var param = CompositeParams.Default;
        param.ViewRect = rect;
        param.Sharp = 0;

        _composite ??= new CompositeTarget();
        var output = _composite.Render(Image, context.ScreenSize, param, context.CompositeMaterial);
        context.Compositor.ShowView(output);
    }

    public override void ReleaseResources()
    {
        _composite?.Dispose();
        _composite = null;
    }

    [NonSerialized] CompositeTarget _composite;
}

} // namespace SsrShort
