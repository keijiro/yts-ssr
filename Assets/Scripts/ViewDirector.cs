using System;
using UnityEngine;

namespace SsrShort {

// Moves the spotlight to the real image or to its reflection on the floor
[Serializable]
public struct SpotKey
{
    public float Time;    // local time at which the spotlight starts moving here
    public bool Mirror;   // true = the reflection (mirrored about y = 0)
}

// Explanatory effects over a live view, as functions of the shot's local
// time: a close-up with pixel markers, a shrinking view, and a spotlight.
public sealed class ViewDirector : MonoBehaviour
{
    // Close-up: zooms toward a pixel pair (a point on the subject and its
    // reflection on the floor plane y = 0) projected at FocusTime.

    [field:SerializeField] public float ZoomFactor { get; set; } = 1;
    [field:SerializeField] public float ZoomInStart { get; set; } = -1;
    [field:SerializeField] public float ZoomInDuration { get; set; } = 1;
    [field:SerializeField] public float ZoomOutStart { get; set; } = -1;
    [field:SerializeField] public float ZoomOutDuration { get; set; } = 1;
    [field:SerializeField] public bool StartZoomed { get; set; }

    [field:SerializeField] public Transform TargetSpace { get; set; }
    [field:SerializeField] public Vector3 TargetLocal { get; set; }
    [field:SerializeField] public float FocusTime { get; set; }  // scene time

    // Where the pixel pair ends up on the screen (uv, bottom-left origin),
    // above the caption band
    [field:SerializeField] public Vector2 FocusAnchor { get; set; } = new Vector2(0.5f, 0.6f);

    // Markers: a circle on the real pixel, an arrow to the reflected pixel,
    // and a circle on the reflected pixel (negative times = already shown)
    [field:SerializeField] public bool ShowMarkers { get; set; }
    [field:SerializeField] public float RealCircleTime { get; set; }
    [field:SerializeField] public float ArrowStart { get; set; }
    [field:SerializeField] public float ArrowDuration { get; set; } = 0.6f;
    [field:SerializeField] public float ReflectionCircleTime { get; set; }
    [field:SerializeField] public float MarkersOutTime { get; set; } = -1;
    [field:SerializeField] public float CircleRadius { get; set; } = 2.2f; // source pixels

    // Shrinking view
    [field:SerializeField] public float ShrinkFrom { get; set; } = 1;
    [field:SerializeField] public float ShrinkTo { get; set; } = 1;
    [field:SerializeField] public float ShrinkStart { get; set; }
    [field:SerializeField] public float ShrinkDuration { get; set; }

    // Spotlight on the bounds of the given renderers
    [field:SerializeField] public Renderer[] SpotTargets { get; set; }
    [field:SerializeField] public SpotKey[] Spots { get; set; }
    [field:SerializeField] public float SpotOn { get; set; } = -1;
    [field:SerializeField] public float SpotOff { get; set; } = -1;
    [field:SerializeField] public float SpotDim { get; set; } = 0.62f;
    [field:SerializeField] public float SpotPadding { get; set; } = 40;  // source pixels
    [field:SerializeField] public float SpotFade { get; set; } = 0.4f;
    [field:SerializeField] public float SpotMove { get; set; } = 0.5f;

    // Public methods

    public CompositeParams Compute(LiveShot shot, double time,
                                   Vector2Int size, Compositor compositor)
    {
        var t = (float)time;
        var p = CompositeParams.Default;

        // Shrink
        if (ShrinkDuration > 0 || ShrinkFrom != 1 || ShrinkTo != 1)
        {
            var x = ShrinkDuration > 0 ? (t - ShrinkStart) / ShrinkDuration : 1;
            p.Shrink = Mathf.Lerp(ShrinkFrom, ShrinkTo, EaseInOut(x));
        }

        // Close-up
        if (ZoomFactor > 1 && TargetSpace != null)
        {
            var (real, mirror) = TargetPixels(shot, size);
            var zoomIn = ZoomInStart < 0 ? (StartZoomed ? 1 : 0)
                         : EaseInOut((t - ZoomInStart) / ZoomInDuration);
            if (StartZoomed) zoomIn = 1;
            var zoomOut = ZoomOutStart < 0 ? 0 : EaseInOut((t - ZoomOutStart) / ZoomOutDuration);
            var amount = zoomIn * (1 - zoomOut);
            var zoom = Mathf.Exp(Mathf.Log(ZoomFactor) * amount);
            var focus = (real + mirror) * 0.5f;
            p.ViewRect = CompositeParams.ZoomRect(focus, zoom, ZoomFactor, FocusAnchor);
            UpdateMarkers(compositor, p, t, real, mirror, zoom, size);
        }

        // Spotlight
        if (SpotOn >= 0 && Spots != null && Spots.Length > 0 && SpotTargets != null)
        {
            var fade = Smooth((t - SpotOn) / SpotFade) *
                       (SpotOff < 0 ? 1 : Smooth((SpotOff - t) / SpotFade));
            if (fade > 0)
            {
                shot.EvaluateScene(shot.SceneTime(time));
                PrepareCamera(shot.Camera, size);
                var rect = SpotRect(shot.Camera, t, size);
                p.Spot = rect;
                p.SpotRadius = 48;
                p.SpotSoftness = 36;
                p.SpotDim = SpotDim * fade;
            }
        }

        return p;
    }

    // Private methods

    static float Smooth(float x) => Ease.Smoother(x);

    static float EaseInOut(float x) => Ease.Smoother(x);

    // Overshooting pop-in (0 -> 1 with a small bounce)
    static float Pop(float x)
    {
        x = Mathf.Clamp01(x);
        const float c = 2.2f;
        var u = x - 1;
        return 1 + (c + 1) * u * u * u + c * u * u;
    }

    static void PrepareCamera(Camera camera, Vector2Int size)
    {
        camera.ResetProjectionMatrix();
        camera.aspect = (float)size.x / size.y;
    }

    (Vector2 real, Vector2 mirror) TargetPixels(LiveShot shot, Vector2Int size)
    {
        shot.EvaluateScene(FocusTime);
        PrepareCamera(shot.Camera, size);
        var point = TargetSpace.TransformPoint(TargetLocal);
        var image = new Vector3(point.x, -point.y, point.z);
        return (PixelCenter(shot.Camera.WorldToViewportPoint(point), size),
                PixelCenter(shot.Camera.WorldToViewportPoint(image), size));
    }

    static Vector2 PixelCenter(Vector3 viewport, Vector2Int size)
      => new Vector2((Mathf.Floor(viewport.x * size.x) + 0.5f) / size.x,
                     (Mathf.Floor(viewport.y * size.y) + 0.5f) / size.y);

    void UpdateMarkers(Compositor compositor, in CompositeParams p, float t,
                       Vector2 real, Vector2 mirror, float zoom, Vector2Int size)
    {
        if (compositor == null || !ShowMarkers) return;

        // From the real pixel (A) to the reflected pixel (B)
        const float panel = 2160;
        var a = p.SourceToScreen(real);
        var b = p.SourceToScreen(mirror);
        var radius = CircleRadius * zoom * panel / size.x;

        var fadeOut = MarkersOutTime < 0 ? 1 : 1 - Smooth((t - MarkersOutTime) / 0.3f);
        if (fadeOut <= 0) return;

        var state = new MarkerState
        {
            A = new Vector2(a.x * panel, (1 - a.y) * panel),
            B = new Vector2(b.x * panel, (1 - b.y) * panel),
            Radius = radius,
            ScaleA = Pop((t - RealCircleTime) / 0.35f),
            ScaleB = Pop((t - ReflectionCircleTime) / 0.35f),
            Arrow = EaseInOut((t - ArrowStart) / ArrowDuration),
            Opacity = fadeOut
        };
        compositor.SetMarkers(state);
    }

    Vector4 SpotRect(Camera camera, float t, Vector2Int size)
    {
        var k = 0;
        for (var i = 1; i < Spots.Length; i++) if (t >= Spots[i].Time) k = i;
        var rect = ProjectBounds(camera, Spots[k].Mirror, size);
        if (k > 0 && t < Spots[k].Time + SpotMove)
        {
            var prev = ProjectBounds(camera, Spots[k - 1].Mirror, size);
            rect = Vector4.Lerp(prev, rect, EaseInOut((t - Spots[k].Time) / SpotMove));
        }
        return rect;
    }

    // Screen rect (center, half size in uv) of the target bounds
    Vector4 ProjectBounds(Camera camera, bool mirror, Vector2Int size)
    {
        var min = Vector2.one * float.MaxValue;
        var max = Vector2.one * float.MinValue;
        foreach (var r in SpotTargets)
        {
            if (r == null) continue;
            var b = r.bounds;
            for (var i = 0; i < 8; i++)
            {
                var c = new Vector3((i & 1) == 0 ? b.min.x : b.max.x,
                                    (i & 2) == 0 ? b.min.y : b.max.y,
                                    (i & 4) == 0 ? b.min.z : b.max.z);
                if (mirror) c.y = -c.y;
                var v = (Vector2)camera.WorldToViewportPoint(c);
                min = Vector2.Min(min, v);
                max = Vector2.Max(max, v);
            }
        }
        var pad = new Vector2(SpotPadding / size.x, SpotPadding / size.y);
        var center = (min + max) * 0.5f;
        var half = (max - min) * 0.5f + pad;
        return new Vector4(center.x, center.y, half.x, half.y);
    }
}

} // namespace SsrShort
