using System;
using UnityEngine;

namespace SsrShort {

// A full-screen camera view, composited (zoom, shrink, spotlight) by an
// optional view director.
public sealed class LiveShot : Shot
{
    // Public properties

    [field:SerializeField] public Camera Camera { get; set; }

    // Fixed low render resolution shown with crisp pixels (pixel art). Zero
    // renders at the screen resolution.
    [field:SerializeField] public Vector2Int PixelSize { get; set; }

    [field:SerializeField] public PlanarMirror Mirror { get; set; }
    [field:SerializeField] public ViewDirector Director { get; set; }

    // Shot implementation

    public override void Render(double time, ShotContext context)
    {
        ApplyLook();

        var pixel = PixelSize.x > 0;
        var size = pixel ? PixelSize : context.ScreenSize;

        _view ??= new ViewRenderer();
        _view.FilterMode = pixel ? FilterMode.Point : FilterMode.Bilinear;
        _view.Render(Camera, size, SceneTime(time), EvaluateScene,
                     Mirror != null ? Mirror.RenderReflection : null,
                     context.MsaaTarget);

        var param = CompositeParams.Default;
        if (Director != null)
            param = Director.Compute(this, time, size, context.Compositor);

        _composite ??= new CompositeTarget();
        var output = _composite.Render(_view.Texture, context.ScreenSize,
                                       param, context.CompositeMaterial);
        context.Compositor.ShowView(output);
    }

    public override void ReleaseResources()
    {
        _view?.Dispose();
        _composite?.Dispose();
        Mirror?.ReleaseResources();
        (_view, _composite) = (null, null);
    }

    // Private members

    [NonSerialized] ViewRenderer _view;
    [NonSerialized] CompositeTarget _composite;
}

} // namespace SsrShort
