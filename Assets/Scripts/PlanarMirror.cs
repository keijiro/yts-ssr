using UnityEngine;
using UnityEngine.Rendering;

namespace SsrShort {

// Exact planar reflection for a mirror: renders the scene from the camera
// mirrored about the mirror plane into a texture that the mirror surface
// (SsrShort/Mirror shader) samples with the matching projection.
//
// The mirrored view flips the triangle winding. Instead of inverting the
// culling, the projection is also flipped horizontally, which restores the
// winding; the mirror shader samples with the same flipped projection, so the
// image comes out the right way round.
//
// The reflection uses a regular projection, not an oblique near plane on the
// mirror. Screen space effects (SSAO) reconstruct the view depth assuming a
// regular projection; with an oblique one, SSAO computes wrong, noisy
// occlusion that flickers as the camera moves. Instead, the near plane is put
// just in front of the nearest point of the glass, and the parts right behind
// the glass (its backing) are hidden while rendering the reflection.
public sealed class PlanarMirror : MonoBehaviour
{
    // Public properties

    [field:SerializeField] public Camera ReflectionCamera { get; set; }

    // Renderers behind the glass that would block the reflection
    [field:SerializeField] public Renderer[] HiddenInReflection { get; set; }

    // The mirror surface faces -Z of this transform (the Disc mesh).
    [field:SerializeField] public float ClipOffset { get; set; } = 0.01f;

    // Public methods

    public void RenderReflection(Camera main, Vector2Int size)
    {
        if (ReflectionCamera == null) return;

        if (_rt == null || _rt.width != size.x || _rt.height != size.y)
        {
            ViewRenderer.DestroyTarget(_rt);
            _rt = ViewRenderer.CreateTarget(size, 24, "Mirror");
        }

        var normal = -transform.forward;
        var point = transform.position;
        var plane = new Vector4(normal.x, normal.y, normal.z, -Vector3.Dot(normal, point));
        var reflection = ReflectionMatrix(plane);
        var view = main.worldToCameraMatrix * reflection;
        var flip = Matrix4x4.Scale(new Vector3(-1, 1, 1));

        // Near plane just in front of the nearest point of the glass
        var near = Mathf.Max(main.nearClipPlane, NearestDepth(view) - ClipOffset);
        var far = main.farClipPlane;
        var proj = flip * Matrix4x4.Perspective(main.fieldOfView, main.aspect, near, far);

        var cam = ReflectionCamera;
        cam.transform.SetPositionAndRotation(reflection.MultiplyPoint(main.transform.position),
                                             main.transform.rotation);
        cam.aspect = main.aspect;
        cam.fieldOfView = main.fieldOfView;
        // The clip planes must match the projection: URP derives the depth
        // linearization parameters (_ZBufferParams) from them.
        cam.nearClipPlane = near;
        cam.farClipPlane = far;
        cam.worldToCameraMatrix = view;
        cam.projectionMatrix = proj;

        SetHidden(true);
        RenderPipeline.SubmitRenderRequest(cam, new RenderPipeline.StandardRequest { destination = _rt });
        SetHidden(false);

        Shader.SetGlobalTexture(MirrorTexID, _rt);
        Shader.SetGlobalMatrix(MirrorMatrixID, proj * view);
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
    ShadowCastingMode[] _modes;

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

    // Hidden renderers keep casting shadows (shadows only).
    void SetHidden(bool hidden)
    {
        if (HiddenInReflection == null) return;
        if (_modes == null || _modes.Length != HiddenInReflection.Length)
            _modes = new ShadowCastingMode[HiddenInReflection.Length];
        for (var i = 0; i < HiddenInReflection.Length; i++)
        {
            var r = HiddenInReflection[i];
            if (r == null) continue;
            if (hidden) (_modes[i], r.shadowCastingMode) = (r.shadowCastingMode, ShadowCastingMode.ShadowsOnly);
            else r.shadowCastingMode = _modes[i];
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
