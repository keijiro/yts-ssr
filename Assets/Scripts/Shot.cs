using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace SsrShort {

// Base class for anything animated as a pure function of time. The scene
// state depends only on the given time, so any frame can be rendered in any
// order (scrubbing in Edit Mode, recording, continued scenes).
public abstract class TimeAnimator : MonoBehaviour
{
    public abstract void Evaluate(float time);
}

[Serializable]
public struct Caption
{
    // Start time relative to the beginning of the narration clip
    public float Time;
    [TextArea] public string Text;
}

// Environment lighting of a shot (applied to RenderSettings before rendering)
[Serializable]
public sealed class SceneLook
{
    // Daylight: a strong, nearly neutral sky fill under a soft warm sun, so
    // shadows stay light and slightly cool (pastel clay look). Green in the
    // sky or equator turns the character's peach skin yellow.
    public Color AmbientSky = new Color(0.87f, 0.88f, 0.94f);
    public Color AmbientEquator = new Color(0.86f, 0.86f, 0.89f);
    public Color AmbientGround = new Color(0.85f, 0.90f, 0.85f);
    public bool Fog = true;
    public Color FogColor = new Color(0.83f, 0.95f, 0.87f);
    public float FogStart = 10;
    public float FogEnd = 40;

    // Unity recomputes the ambient probe as soon as the trilight colors
    // change, so the look can be switched between shots freely.
    public void Apply()
    {
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = AmbientSky;
        RenderSettings.ambientEquatorColor = AmbientEquator;
        RenderSettings.ambientGroundColor = AmbientGround;
        RenderSettings.fog = Fog;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = FogColor;
        RenderSettings.fogStartDistance = FogStart;
        RenderSettings.fogEndDistance = FogEnd;
    }
}

// Per-frame information shared by every shot
public sealed class ShotContext
{
    public Compositor Compositor;
    public Material CompositeMaterial;
    public Vector2Int ScreenSize;
    public readonly MsaaTarget MsaaTarget = new MsaaTarget();
}

// A shot is one paragraph of the script: a narration clip, its captions,
// and the visuals rendered while it plays. Consecutive shots can continue
// the same scene by offsetting their scene time.
public abstract class Shot : MonoBehaviour
{
    // Public properties

    [field:SerializeField] public AudioClip Narration { get; set; }

    // Part of the narration clip played in this shot (seconds into the
    // clip; ClipOut = 0 means the end of the clip)
    [field:SerializeField, Min(0)] public float ClipIn { get; set; }
    [field:SerializeField, Min(0)] public float ClipOut { get; set; }

    [field:SerializeField] public float LeadIn { get; set; } = 0.2f;
    [field:SerializeField] public float Tail { get; set; } = 0.2f;
    [field:SerializeField] public Caption[] Captions { get; set; }

    // Scene objects outside the shot that must be visible during the shot
    // (shared environments, the character). The sequencer hides the shared
    // objects that the active shot doesn't list.
    [field:SerializeField] public GameObject[] Shared { get; set; }

    [field:SerializeField] public SceneLook Look { get; set; } = new SceneLook();

    // Scene time = TimeOffset + local time, optionally frozen between
    // FreezeStart and FreezeEnd (local times; FreezeEnd < 0 = until the end)
    [field:SerializeField] public float TimeOffset { get; set; }
    [field:SerializeField] public float FreezeStart { get; set; } = -1;
    [field:SerializeField] public float FreezeEnd { get; set; } = -1;

    public float NarrationLength
      => Narration != null ? (ClipOut > 0 ? ClipOut : Narration.length) - ClipIn : 0;
    public float Duration => LeadIn + NarrationLength + Tail;

    // Public methods

    public abstract void Render(double time, ShotContext context);

    public virtual void ReleaseResources() {}

    public double SceneTime(double local)
    {
        var t = local;
        if (FreezeStart >= 0 && local > FreezeStart)
        {
            if (FreezeEnd < 0 || local < FreezeEnd) t = FreezeStart;
            else t = local - (FreezeEnd - FreezeStart);
        }
        return TimeOffset + t;
    }

    public string GetCaption(double time)
    {
        if (Captions == null || Captions.Length == 0) return null;
        // Caption times are relative to the start of the clip.
        var t = time - LeadIn + ClipIn;
        if (t < Captions[0].Time || t > ClipIn + NarrationLength) return null;
        var text = Captions[0].Text;
        foreach (var c in Captions) if (t >= c.Time) text = c.Text;
        return text;
    }

    // Scene evaluation (scene time)

    public void EvaluateScene(double sceneTime)
    {
        if (_animators == null) _animators = GetComponentsInChildren<TimeAnimator>(true);
        foreach (var a in _animators) a.Evaluate((float)sceneTime);
    }

    protected void ApplyLook() => Look?.Apply();

    TimeAnimator[] _animators;

    protected virtual void OnValidate() => _animators = null;
}

} // namespace SsrShort
