using System.Collections.Generic;
using UnityEngine;

namespace SsrShort {

// Drives the whole video: picks the active shot for the current time, plays
// its narration, renders its view, and updates the captions.
[ExecuteAlways]
public sealed class Sequencer : MonoBehaviour
{
    // Public properties

    [field:SerializeField] public float FrameRate { get; set; } = 60;
    [field:SerializeField] public Compositor Compositor { get; set; }
    [field:SerializeField] public AudioSource AudioSource { get; set; }

    // Time to display in Edit Mode
    [field:SerializeField, Min(0)] public float PreviewTime { get; set; }

    public float TotalDuration
    {
        get { UpdateTimeline(); return (float)_starts[_shots.Length]; }
    }

    // Public methods

    public void Restart()
    {
        _origin = Time.timeAsDouble;
        _playedShot = -1;
        if (AudioSource != null) AudioSource.Stop();
    }

    public void RenderAt(double time)
    {
        UpdateTimeline();
        if (_shots.Length == 0 || Compositor == null) return;

        time = System.Math.Clamp(time, 0, _starts[_shots.Length] - 1e-4);

        var index = 0;
        while (index < _shots.Length - 1 && time >= _starts[index + 1]) index++;

        var shot = _shots[index];
        ActivateShot(index);

        var local = time - _starts[index];

        _context.Compositor = Compositor;
        _context.CompositeMaterial = CompositeMaterial;
        _context.ScreenSize = ScreenSize;

        Compositor.ResetFrame();
        shot.Render(local, _context);
        Compositor.SetCaption(shot.GetCaption(local));
    }

    // MonoBehaviour implementation

    void OnEnable() => _shots = null;

    void OnDisable()
    {
        if (_shots != null) foreach (var s in _shots) if (s != null) s.ReleaseResources();
        _context.MsaaTarget.Dispose();
        if (_composite != null) DestroyImmediate(_composite);
        (_shots, _composite) = (null, null);
    }

    void OnValidate() => _shots = null;

    void Start()
    {
        if (Application.isPlaying) Restart();
    }

    void LateUpdate()
    {
        if (Application.isPlaying)
        {
            var time = Time.timeAsDouble - _origin;
            UpdateNarration(time);
            RenderAt(time);
        }
        else
        {
            RenderAt(PreviewTime);
        }
    }

    // Private members

    [SerializeField, HideInInspector] Shader _compositeShader = null;

    Shot[] _shots;
    double[] _starts;
    GameObject[] _sharedObjects;
    double _origin;
    int _playedShot = -1;
    int _activeShot = -1;
    Material _composite;
    readonly ShotContext _context = new ShotContext();

    Material CompositeMaterial
      => _composite != null ? _composite
         : (_composite = new Material(_compositeShader) { hideFlags = HideFlags.DontSave });

    static Vector2Int ScreenSize
    {
        get
        {
            var size = new Vector2(Screen.width, Screen.height);
#if UNITY_EDITOR
            // In Edit Mode, Screen reports whichever view is being drawn.
            if (!Application.isPlaying) size = UnityEditor.Handles.GetMainGameViewSize();
#endif
            return new Vector2Int(Mathf.Max(2, (int)size.x & ~1), Mathf.Max(2, (int)size.y));
        }
    }

    void UpdateTimeline()
    {
        if (_shots != null) return;
        _shots = GetComponentsInChildren<Shot>(true);
        _starts = new double[_shots.Length + 1];
        // Shot boundaries are snapped to the output frame grid.
        for (var i = 0; i < _shots.Length; i++)
        {
            var frames = System.Math.Round(_shots[i].Duration * FrameRate);
            _starts[i + 1] = _starts[i] + frames / FrameRate;
        }
        var shared = new HashSet<GameObject>();
        foreach (var s in _shots)
            if (s.Shared != null)
                foreach (var go in s.Shared) if (go != null) shared.Add(go);
        _sharedObjects = new GameObject[shared.Count];
        shared.CopyTo(_sharedObjects);
        _activeShot = -1;
    }

    // Shows the active shot and the shared objects it uses, hides the rest.
    void ActivateShot(int index)
    {
        for (var i = 0; i < _shots.Length; i++)
            if (_shots[i].gameObject.activeSelf != (i == index))
                _shots[i].gameObject.SetActive(i == index);

        var used = _shots[index].Shared;
        foreach (var go in _sharedObjects)
        {
            var on = used != null && System.Array.IndexOf(used, go) >= 0;
            if (go.activeSelf != on) go.SetActive(on);
        }
        _activeShot = index;
    }

    void UpdateNarration(double time)
    {
        UpdateTimeline();
        if (AudioSource == null) return;
        for (var i = 0; i < _shots.Length; i++)
        {
            var shot = _shots[i];
            var clip = shot.Narration;
            if (clip == null || i == _playedShot) continue;
            var start = _starts[i] + shot.LeadIn;
            if (time < start || time >= start + shot.NarrationLength) continue;
            _playedShot = i;
            var position = (float)(shot.ClipIn + time - start);
            // A shot continuing the previous shot's clip keeps it playing
            // without a seek (which could cause an audible glitch).
            if (AudioSource.isPlaying && AudioSource.clip == clip &&
                Mathf.Abs(AudioSource.time - position) < 0.1f) continue;
            AudioSource.clip = clip;
            AudioSource.time = position;
            AudioSource.Play();
        }
    }
}

} // namespace SsrShort
