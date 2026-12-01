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
public sealed class PlanarMirror : MonoBehaviour
{
    // Public properties

    [field:SerializeField] public Camera ReflectionCamera { get; set; }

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

        var cam = ReflectionCamera;
        cam.transform.SetPositionAndRotation(reflection.MultiplyPoint(main.transform.position),
                                             main.transform.rotation);
        cam.aspect = main.aspect;
        cam.fieldOfView = main.fieldOfView;
        cam.worldToCameraMatrix = view;

        // Oblique near plane on the mirror so that nothing behind it renders
        cam.projectionMatrix = main.projectionMatrix;
        var clip = CameraSpacePlane(view, point, normal);
        cam.projectionMatrix = flip * cam.CalculateObliqueMatrix(clip);

        RenderPipeline.SubmitRenderRequest(cam, new RenderPipeline.StandardRequest { destination = _rt });

        Shader.SetGlobalTexture(MirrorTexID, _rt);
        Shader.SetGlobalMatrix(MirrorMatrixID, flip * main.projectionMatrix * view);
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

    void OnDisable() => ReleaseResources();

    Vector4 CameraSpacePlane(Matrix4x4 worldToCamera, Vector3 point, Vector3 normal)
    {
        var p = worldToCamera.MultiplyPoint(point + normal * ClipOffset);
        var n = worldToCamera.MultiplyVector(normal).normalized;
        return new Vector4(n.x, n.y, n.z, -Vector3.Dot(p, n));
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
