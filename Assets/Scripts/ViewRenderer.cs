using System;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace SsrShort {

// Renders a (disabled) camera into a texture on demand: evaluates the scene
// at the given time, runs the optional pre-render step (e.g. a planar
// reflection), then submits a render request. Anti-aliasing is URP's MSAA.
public sealed class ViewRenderer : IDisposable
{
    // Public members

    public RenderTexture Texture => _rt;

    public FilterMode FilterMode { get; set; } = FilterMode.Bilinear;

    public void Render(Camera camera, Vector2Int size, double time,
                       Action<double> evaluate,
                       Action<Camera, Vector2Int> preRender = null)
    {
        // Skip when the same image is already in the texture (still frames,
        // or Edit Mode showing the same time).
        if (_rt != null && _key == (time, size)) return;

        if (_rt == null || _rt.width != size.x || _rt.height != size.y)
        {
            DestroyTarget(_rt);
            _rt = CreateTarget(size, 24, "View");
        }
        _rt.filterMode = FilterMode;

        evaluate(time);
        camera.aspect = (float)size.x / size.y;
        preRender?.Invoke(camera, size);
        RenderPipeline.SubmitRenderRequest(camera, new RenderPipeline.StandardRequest { destination = _rt });

        _key = (time, size);
    }

    public void Dispose()
    {
        DestroyTarget(_rt);
        _rt = null;
    }

    // Render target helpers

    public static RenderTexture CreateTarget(Vector2Int size, int depth, string name)
    {
        var rt = new RenderTexture(size.x, size.y, depth, GraphicsFormat.R16G16B16A16_SFloat);
        rt.name = name;
        rt.hideFlags = HideFlags.DontSave;
        rt.Create();
        return rt;
    }

    public static void DestroyTarget(RenderTexture rt)
    {
        if (rt == null) return;
        rt.Release();
        if (Application.isPlaying) UnityEngine.Object.Destroy(rt);
        else UnityEngine.Object.DestroyImmediate(rt);
    }

    // Private members

    RenderTexture _rt;
    (double, Vector2Int) _key;
}

} // namespace SsrShort
