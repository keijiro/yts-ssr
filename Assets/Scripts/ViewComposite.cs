using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace SsrShort {

// Parameters of the final view composite (Hidden/SsrShort/Composite)
public struct CompositeParams
{
    // Displayed part of the source (uv, bottom-left origin): xy = min, zw = size
    public Vector4 ViewRect;

    // Size of the displayed view relative to the screen (black outside)
    public float Shrink;

    // 1 = crisp texels when magnified (point sampling with antialiased
    // texel edges), 0 = smooth (trilinear) sampling
    public float Sharp;

    // Spotlight (rounded rectangle in source uv: center xy, half size zw),
    // corner radius and edge softness in source pixels, and the amount of
    // darkening outside
    public Vector4 Spot;
    public float SpotRadius;
    public float SpotSoftness;
    public float SpotDim;

    public static CompositeParams Default => new CompositeParams
    {
        ViewRect = new Vector4(0, 0, 1, 1),
        Shrink = 1,
        Sharp = 1,
        Spot = new Vector4(0.5f, 0.5f, 1, 1),
        SpotRadius = 0,
        SpotSoftness = 1,
        SpotDim = 0
    };

    // Maps a source uv to the screen uv
    public Vector2 SourceToScreen(Vector2 s)
    {
        var v = new Vector2((s.x - ViewRect.x) / ViewRect.z, (s.y - ViewRect.y) / ViewRect.w);
        return (v - Vector2.one * 0.5f) * Shrink + Vector2.one * 0.5f;
    }

    // View rect of a zoom toward a target. The zoom goes from 1 to zoomMax
    // while the target moves from its place to the anchor (screen uv).
    public static Vector4 ZoomRect(Vector2 target, float zoom, float zoomMax, Vector2 anchor)
    {
        var k = zoomMax > 1 ? (1 - 1 / zoom) / (1 - 1 / zoomMax) : 0;
        var onScreen = Vector2.Lerp(target, anchor, k);
        var min = target - onScreen / zoom;
        return new Vector4(min.x, min.y, 1 / zoom, 1 / zoom);
    }
}

// Renders the final view (zoom, shrink, spotlight) into a screen-sized
// texture that the compositor UI displays.
public sealed class CompositeTarget : IDisposable
{
    public RenderTexture Texture => _rt;

    public RenderTexture Render(Texture source, Vector2Int size,
                                in CompositeParams p, Material material)
    {
        if (_rt == null || _rt.width != size.x || _rt.height != size.y)
        {
            ViewRenderer.DestroyTarget(_rt);
            _rt = ViewRenderer.CreateTarget(size, 0, "Composite");
        }

        _props.SetTexture(IDs.SourceTex, source);
        _props.SetVector(IDs.SourceSize, new Vector4(source.width, source.height,
                                                     1f / source.width, 1f / source.height));
        _props.SetVector(IDs.ViewRect, p.ViewRect);
        _props.SetFloat(IDs.Shrink, p.Shrink);
        _props.SetFloat(IDs.Sharp, p.Sharp);
        _props.SetVector(IDs.Spot, p.Spot);
        _props.SetVector(IDs.SpotParams, new Vector4(p.SpotRadius, Mathf.Max(1, p.SpotSoftness), p.SpotDim, 0));

        _cmd.Clear();
        _cmd.SetRenderTarget(_rt);
        _cmd.DrawProcedural(Matrix4x4.identity, material, 0, MeshTopology.Triangles, 3, 1, _props);
        Graphics.ExecuteCommandBuffer(_cmd);
        return _rt;
    }

    public void Dispose()
    {
        ViewRenderer.DestroyTarget(_rt);
        _rt = null;
        _cmd.Release();
    }

    static class IDs
    {
        public static readonly int SourceTex = Shader.PropertyToID("_SourceTex");
        public static readonly int SourceSize = Shader.PropertyToID("_SourceSize");
        public static readonly int ViewRect = Shader.PropertyToID("_ViewRect");
        public static readonly int Shrink = Shader.PropertyToID("_Shrink");
        public static readonly int Sharp = Shader.PropertyToID("_Sharp");
        public static readonly int Spot = Shader.PropertyToID("_Spot");
        public static readonly int SpotParams = Shader.PropertyToID("_SpotParams");
    }

    RenderTexture _rt;
    readonly CommandBuffer _cmd = new CommandBuffer { name = "Composite" };
    readonly MaterialPropertyBlock _props = new MaterialPropertyBlock();
}

} // namespace SsrShort
