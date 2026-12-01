using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SsrShort {

// Exact planar reflection for a mirror: renders the scene from the camera
// mirrored about the mirror plane into a texture that the mirror surface
// (SsrShort/Mirror shader) samples with the matching projection.
//
// The view mirrored about the plane is left-handed. Flipping it horizontally
// turns it back into a regular rigid camera pose, so the reflection is
// rendered by an ordinary camera at the mirrored position, with no matrix
// overrides. Its image is the reflection flipped horizontally; the mirror
// shader samples it with the same view-projection, so it comes out the right
// way round on the glass. URP's SSAO (GTAO) assumes a regular camera: with a
// mirrored view matrix and a flipped projection, it computes far too much
// occlusion (dark, hard shading on every object in the reflection).
//
// The near plane is a regular one (an oblique near plane on the mirror also
// breaks SSAO), put just in front of the nearest point of the glass. The
// parts right behind the glass (its backing) are hidden while rendering the
// reflection.
//
// Renderers can be kept from casting shadows in the reflection. The reflected
// character faces the camera, and its self shadows (under the chin, faint
// bands on the face) visibly step through the shadow map texels as it moves.
public sealed class PlanarMirror : MonoBehaviour
{
    // Public properties

    [field:SerializeField] public Camera ReflectionCamera { get; set; }

    // Renderers behind the glass that would block the reflection
    [field:SerializeField] public Renderer[] HiddenInReflection { get; set; }

    // The mirror surface faces -Z of this transform (the Disc mesh).
    [field:SerializeField] public float ClipOffset { get; set; } = 0.01f;

    // Renderers that cast no shadows in the reflection
    [field:SerializeField] public Renderer[] ShadowlessInReflection { get; set; }

    // Public methods

    public void RenderReflection(Camera main, Vector2Int size)
    {
        if (ReflectionCamera == null) return;

        // Multisampled like the main view (URP takes the sample count from
        // the target). The mirror shader samples the resolved image.
        var samples = ViewRenderer.SampleCount(ReflectionCamera);
        if (_rt == null || _rt.width != size.x || _rt.height != size.y || _rt.antiAliasing != samples)
        {
            ViewRenderer.DestroyTarget(_rt);
            _rt = ViewRenderer.CreateTarget(size, 24, "Mirror", samples);
        }

        var normal = -transform.forward;
        var point = transform.position;
        var plane = new Vector4(normal.x, normal.y, normal.z, -Vector3.Dot(normal, point));
        var flip = Matrix4x4.Scale(new Vector3(-1, 1, 1));
        var view = flip * main.worldToCameraMatrix * ReflectionMatrix(plane);

        // Camera pose of the view (Unity cameras look down -Z)
        var pose = (Matrix4x4.Scale(new Vector3(1, 1, -1)) * view).inverse;

        // Near plane just in front of the nearest point of the glass
        var near = Mathf.Max(main.nearClipPlane, NearestDepth(view) - ClipOffset);

        var cam = ReflectionCamera;
        cam.ResetWorldToCameraMatrix();
        cam.ResetProjectionMatrix();
        cam.transform.SetPositionAndRotation(pose.GetColumn(3),
            Quaternion.LookRotation(pose.GetColumn(2), pose.GetColumn(1)));
        cam.fieldOfView = main.fieldOfView;
        cam.aspect = main.aspect;
        cam.nearClipPlane = near;
        cam.farClipPlane = main.farClipPlane;

        // Hidden renderers keep casting shadows (shadows only).
        OverrideShadows(HiddenInReflection, ShadowCastingMode.ShadowsOnly);
        OverrideShadows(ShadowlessInReflection, ShadowCastingMode.Off);
        try
        {
            RenderPipeline.SubmitRenderRequest(cam, new RenderPipeline.StandardRequest { destination = _rt });
        }
        finally
        {
            foreach (var (r, mode) in _overridden) r.shadowCastingMode = mode;
            _overridden.Clear();
        }

        Shader.SetGlobalTexture(MirrorTexID, _rt);
        Shader.SetGlobalMatrix(MirrorMatrixID, cam.projectionMatrix * cam.worldToCameraMatrix);
    }

    public void ReleaseResources()
    {
        ViewRenderer.DestroyTarget(_rt);
        _rt = null;
    }

    // Private members

    static readonly int MirrorTexID = Shader.PropertyToID("_MirrorTex");
    static readonly int MirrorMatrixID = Shader.PropertyToID("_MirrorMatrix");

    RenderTexture _rt;
    Vector3[] _vertices;
    readonly List<(Renderer, ShadowCastingMode)> _overridden = new();

    void OnDisable() => ReleaseResources();

    // Smallest view depth of the glass mesh
    float NearestDepth(Matrix4x4 worldToCamera)
    {
        _vertices ??= GetComponent<MeshFilter>().sharedMesh.vertices;
        var m = worldToCamera * transform.localToWorldMatrix;
        var depth = float.MaxValue;
        foreach (var v in _vertices) depth = Mathf.Min(depth, -m.MultiplyPoint3x4(v).z);
        return depth;
    }

    // Sets the shadow casting mode for the reflection render (restored after)
    void OverrideShadows(Renderer[] renderers, ShadowCastingMode mode)
    {
        if (renderers == null) return;
        foreach (var r in renderers)
        {
            if (r == null) continue;
            _overridden.Add((r, r.shadowCastingMode));
            r.shadowCastingMode = mode;
        }
    }

    static Matrix4x4 ReflectionMatrix(Vector4 p)
    {
        var m = Matrix4x4.identity;
        m.m00 = 1 - 2 * p.x * p.x; m.m01 = -2 * p.x * p.y; m.m02 = -2 * p.x * p.z; m.m03 = -2 * p.w * p.x;
        m.m10 = -2 * p.y * p.x; m.m11 = 1 - 2 * p.y * p.y; m.m12 = -2 * p.y * p.z; m.m13 = -2 * p.w * p.y;
        m.m20 = -2 * p.z * p.x; m.m21 = -2 * p.z * p.y; m.m22 = 1 - 2 * p.z * p.z; m.m23 = -2 * p.w * p.z;
        return m;
    }
}

} // namespace SsrShort
