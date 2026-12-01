using System;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SsrShort {

// Renders a (disabled) camera into a texture on demand: evaluates the scene
// at the given time, runs the optional pre-render step (e.g. a planar
// reflection), then submits a render request. Anti-aliasing is URP's MSAA.
//
// When rendering into a texture, URP takes the MSAA sample count from the
// texture, not from the URP asset. A multisampled camera therefore renders
// into a multisampled target (MsaaTarget, shared by all views since they
// render one at a time), and the result is resolved into the view's own
// texture.
public sealed class ViewRenderer : IDisposable
{
    // Public members

    public RenderTexture Texture => _rt;

    public FilterMode FilterMode { get; set; } = FilterMode.Bilinear;

    public void Render(Camera camera, Vector2Int size, double time,
                       Action<double> evaluate,
                       Action<Camera, Vector2Int> preRender = null,
                       MsaaTarget msaa = null)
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

        var samples = SampleCount(camera);
        if (msaa != null && samples > 1)
        {
            var target = msaa.Get(size, samples);
            RenderPipeline.SubmitRenderRequest(camera, new RenderPipeline.StandardRequest { destination = target });
            target.ResolveAntiAliasedSurface(_rt);
        }
        else
        {
            RenderPipeline.SubmitRenderRequest(camera, new RenderPipeline.StandardRequest { destination = _rt });
        }

        _key = (time, size);
    }

    public void Dispose()
    {
        DestroyTarget(_rt);
        _rt = null;
    }

    // Render target helpers

    // MSAA sample count of the URP asset, or 1 when the camera disallows MSAA
    public static int SampleCount(Camera camera)
      => camera.allowMSAA && GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp
           ? urp.msaaSampleCount : 1;

    public static RenderTexture CreateTarget(Vector2Int size, int depth, string name, int samples = 1)
    {
        var rt = new RenderTexture(size.x, size.y, depth, GraphicsFormat.R16G16B16A16_SFloat);
        rt.name = name;
        rt.hideFlags = HideFlags.DontSave;
        rt.antiAliasing = samples;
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

// Multisampled render target shared by the views
public sealed class MsaaTarget : IDisposable
{
    public RenderTexture Get(Vector2Int size, int samples)
    {
        if (_rt == null || _rt.width != size.x || _rt.height != size.y || _rt.antiAliasing != samples)
        {
            ViewRenderer.DestroyTarget(_rt);
            _rt = ViewRenderer.CreateTarget(size, 24, "View MSAA", samples);
        }
        return _rt;
    }

    public void Dispose()
    {
        ViewRenderer.DestroyTarget(_rt);
        _rt = null;
    }

    RenderTexture _rt;
}

} // namespace SsrShort
