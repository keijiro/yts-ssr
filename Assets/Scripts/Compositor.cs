using UnityEngine;
using UnityEngine.UIElements;

namespace SsrShort {

// Pixel markers for the close-up (panel pixels, top-left origin)
public struct MarkerState
{
    public Vector2 A, B;      // A: the arrow's start (real pixel), B: its end (reflection)
    public float Radius;
    public float ScaleA, ScaleB;
    public float Arrow;       // arrow progress from A to B (0..1)
    public float Opacity;
}

// Final screen layout built with UI Toolkit: the view and captions. The
// channel overlay and the closing fade are added after recording
// (AgentScripts/master.py).
[ExecuteAlways, RequireComponent(typeof(UIDocument))]
public sealed class Compositor : MonoBehaviour
{
    // Public methods

    public void ResetFrame()
    {
        if (!Bind()) return;
        _markers.SetState(null);
        SetCaption(null);
    }

    public void ShowView(Texture texture)
    {
        if (!Bind()) return;
        var rt = texture as RenderTexture;
        var current = _view.style.backgroundImage.value.renderTexture;
        if (rt != null && current == rt) return;
        _view.style.backgroundImage = rt != null
          ? new StyleBackground(Background.FromRenderTexture(rt))
          : new StyleBackground(StyleKeyword.None);
    }

    public void SetMarkers(in MarkerState state)
    {
        if (!Bind()) return;
        _markers.SetState(state);
    }

    public void SetCaption(string text)
    {
        if (!Bind()) return;
        if (string.IsNullOrEmpty(text))
        {
            _band.style.display = DisplayStyle.None;
            return;
        }
        var lines = text.Split('\n');
        _line1.text = lines[0];
        _line2.text = lines.Length > 1 ? lines[1] : "";
        _line2.style.display = lines.Length > 1 ? DisplayStyle.Flex : DisplayStyle.None;
        _band.style.display = DisplayStyle.Flex;
    }

    // Private members

    VisualElement _root, _view, _band;
    MarkerLayer _markers;
    Label _line1, _line2;

    bool Bind()
    {
        var root = GetComponent<UIDocument>().rootVisualElement;
        if (root == null) return false;
        if (root == _root && _view != null) return true;

        _root = root;
        _view = root.Q("view");
        _band = root.Q("caption-band");
        _line1 = root.Q<Label>("caption-line1");
        _line2 = root.Q<Label>("caption-line2");

        // The marker layer draws vector shapes, so it's created in code.
        var layer = root.Q("markers");
        _markers = layer?.Q<MarkerLayer>();
        if (layer != null && _markers == null)
        {
            _markers = new MarkerLayer();
            layer.Add(_markers);
        }

        return _view != null && _markers != null;
    }
}

// Circles and an arrow drawn with the vector API
public sealed class MarkerLayer : VisualElement
{
    public MarkerLayer()
    {
        style.position = Position.Absolute;
        style.left = style.top = style.right = style.bottom = 0;
        pickingMode = PickingMode.Ignore;
        generateVisualContent += Draw;
    }

    public void SetState(MarkerState? state)
    {
        if (!_state.HasValue && !state.HasValue) return;
        _state = state;
        MarkDirtyRepaint();
    }

    MarkerState? _state;

    static readonly Color Accent = new Color(1.0f, 0.83f, 0.25f);
    static readonly Color Shadow = new Color(0, 0, 0, 0.45f);

    void Draw(MeshGenerationContext context)
    {
        if (!_state.HasValue) return;
        var s = _state.Value;
        if (s.Opacity <= 0) return;

        var p = context.painter2D;
        p.lineJoin = LineJoin.Round;
        p.lineCap = LineCap.Round;

        // Shadow pass, then the colored pass
        for (var pass = 0; pass < 2; pass++)
        {
            var color = pass == 0 ? Shadow : Accent;
            color.a *= s.Opacity;
            var width = pass == 0 ? 22f : 12f;
            p.strokeColor = color;
            p.fillColor = color;
            p.lineWidth = width;

            if (s.ScaleA > 0) Circle(p, s.A, s.Radius * s.ScaleA);
            if (s.ScaleB > 0) Circle(p, s.B, s.Radius * s.ScaleB);
            if (s.Arrow > 0) Arrow(p, s, pass == 0 ? 6 : 0);
        }
    }

    static void Circle(Painter2D p, Vector2 center, float radius)
    {
        p.BeginPath();
        p.Arc(center, radius, 0, 360);
        p.ClosePath();
        p.Stroke();
    }

    // From the edge of circle A toward circle B, growing with the progress
    static void Arrow(Painter2D p, in MarkerState s, float extra)
    {
        var dir = s.B - s.A;
        var length = dir.magnitude;
        if (length < 1) return;
        dir /= length;
        var gap = s.Radius + 26;
        var start = s.A + dir * gap;
        var end = s.B - dir * gap;
        var tip = Vector2.Lerp(start, end, s.Arrow);
        if ((tip - start).magnitude < 4) return;

        p.BeginPath();
        p.MoveTo(start);
        p.LineTo(tip - dir * 30);
        p.Stroke();

        // Arrowhead
        var side = new Vector2(-dir.y, dir.x);
        var head = 46 + extra;
        var back = tip - dir * head;
        p.BeginPath();
        p.MoveTo(tip + dir * extra * 0.6f);
        p.LineTo(back + side * head * 0.62f);
        p.LineTo(back - side * head * 0.62f);
        p.ClosePath();
        p.Fill();
    }
}

} // namespace SsrShort
