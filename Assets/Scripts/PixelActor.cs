using System;
using UnityEngine;

namespace SsrShort {

// A key of the pixel character's movement. The mode applies to the segment
// that starts at this key.
[Serializable]
public struct PixelMove
{
    public enum Mode { Idle, Walk, Slide, Jump }
    public float Time;
    public float X;        // center x of the sprite (pixels)
    public Mode Action;
}

// Pixel art character on a 2D stage (1 unit = 1 pixel) with its reflection:
// the classic trick of drawing the same sprite flipped below the ground line.
public sealed class PixelActor : TimeAnimator
{
    [field:SerializeField] public Renderer Sprite { get; set; }
    [field:SerializeField] public Renderer Reflection { get; set; }
    [field:SerializeField] public Vector2Int Size { get; set; } = new Vector2Int(24, 24);
    [field:SerializeField] public float GroundY { get; set; }
    [field:SerializeField] public float Depth { get; set; }
    [field:SerializeField] public float ReflectionDepth { get; set; }
    [field:SerializeField] public PixelMove[] Moves { get; set; }
    [field:SerializeField] public float JumpHeight { get; set; } = 18;
    [field:SerializeField] public float StridePixels { get; set; } = 4;
    [field:SerializeField] public bool StartFacingLeft { get; set; }

    // Sprite sheet layout: idle (2), walk (4), jump, slide
    const int IdleFrame = 0;
    const int WalkFrame = 2;
    const int JumpFrame = 6;
    const int SlideFrame = 7;

    public override void Evaluate(float time)
    {
        if (Moves == null || Moves.Length == 0) return;

        var i = 0;
        while (i < Moves.Length - 1 && time >= Moves[i + 1].Time) i++;
        var key = Moves[i];
        var next = i < Moves.Length - 1 ? Moves[i + 1] : key;
        var span = Mathf.Max(next.Time - key.Time, 1e-3f);
        var u = Mathf.Clamp01((time - key.Time) / span);
        var mode = time < key.Time ? PixelMove.Mode.Idle : key.Action;

        var x = key.X;
        var y = 0f;
        var frame = IdleFrame + (Mathf.FloorToInt(time * 2) & 1);
        switch (mode)
        {
            case PixelMove.Mode.Walk:
                x = Mathf.Lerp(key.X, next.X, u);
                frame = WalkFrame + Mathf.FloorToInt(Mathf.Abs(x - key.X) / StridePixels) % 4;
                break;
            case PixelMove.Mode.Slide:
                x = key.X + (next.X - key.X) * (1 - (1 - u) * (1 - u));
                frame = SlideFrame;
                break;
            case PixelMove.Mode.Jump:
                x = Mathf.Lerp(key.X, next.X, u);
                y = JumpHeight * 4 * u * (1 - u);
                frame = JumpFrame;
                break;
        }

        // Facing: the direction of the latest move
        var left = StartFacingLeft;
        for (var k = 0; k <= i && k < Moves.Length - 1; k++)
        {
            if (Moves[k].Time > time) break;
            var dx = Moves[k + 1].X - Moves[k].X;
            if (Mathf.Abs(dx) > 0.01f) left = dx < 0;
        }

        // Snapped to the pixel grid (bottom-left corner)
        var bx = Mathf.Round(x - Size.x * 0.5f);
        var by = Mathf.Round(GroundY + y);
        var half = new Vector2(Size.x, Size.y) * 0.5f;

        Sprite.transform.localPosition = new Vector3(bx + half.x, by + half.y, Depth);
        Sprite.transform.localScale = new Vector3(Size.x, Size.y, 1);
        Apply(Sprite, frame, left, false);

        if (Reflection != null)
        {
            var ry = GroundY - (by - GroundY) - Size.y;
            Reflection.transform.localPosition = new Vector3(bx + half.x, ry + half.y, ReflectionDepth);
            Reflection.transform.localScale = new Vector3(Size.x, Size.y, 1);
            Apply(Reflection, frame, left, true);
        }
    }

    static MaterialPropertyBlock _block;

    static void Apply(Renderer r, int frame, bool flipX, bool flipY)
    {
        _block ??= new MaterialPropertyBlock();
        r.GetPropertyBlock(_block);
        _block.SetFloat(FrameID, frame);
        _block.SetFloat(FlipXID, flipX ? 1 : 0);
        _block.SetFloat(FlipYID, flipY ? 1 : 0);
        r.SetPropertyBlock(_block);
    }

    static readonly int FrameID = Shader.PropertyToID("_Frame");
    static readonly int FlipXID = Shader.PropertyToID("_FlipX");
    static readonly int FlipYID = Shader.PropertyToID("_FlipY");
}

} // namespace SsrShort
