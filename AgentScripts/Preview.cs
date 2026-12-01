using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using SsrShort;

// Edit Mode preview helpers for checking frames at given times.
public static class Preview
{
    // Sets the main Game view to a fixed resolution (internal API).
    public static string SetGameViewSize(int width, int height)
    {
        var asm = typeof(Editor).Assembly;
        var sizesType = asm.GetType("UnityEditor.GameViewSizes");
        var singleton = typeof(ScriptableSingleton<>).MakeGenericType(sizesType);
        var instance = singleton.GetProperty("instance").GetValue(null);
        var group = sizesType.GetMethod("GetGroup").Invoke(instance, new object[] { (int)GameViewSizeGroupType.Standalone });
        var groupType = group.GetType();
        var count = (int)groupType.GetMethod("GetTotalCount").Invoke(group, null);
        var sizeType = asm.GetType("UnityEditor.GameViewSize");
        var index = -1;
        for (var i = 0; i < count; i++)
        {
            var s = groupType.GetMethod("GetGameViewSize").Invoke(group, new object[] { i });
            var w = (int)sizeType.GetProperty("width").GetValue(s);
            var h = (int)sizeType.GetProperty("height").GetValue(s);
            var fixedRes = sizeType.GetProperty("sizeType").GetValue(s).ToString() == "FixedResolution";
            if (fixedRes && w == width && h == height) { index = i; break; }
        }
        if (index < 0)
        {
            var enumType = asm.GetType("UnityEditor.GameViewSizeType");
            var ctor = sizeType.GetConstructor(new[] { enumType, typeof(int), typeof(int), typeof(string) });
            var newSize = ctor.Invoke(new object[] { Enum.Parse(enumType, "FixedResolution"), width, height, $"{width}x{height}" });
            groupType.GetMethod("AddCustomSize").Invoke(group, new[] { newSize });
            index = count;
        }
        var gvType = asm.GetType("UnityEditor.GameView");
        var gv = EditorWindow.GetWindow(gvType, false, null, false);
        gvType.GetMethod("SizeSelectionCallback", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
              .Invoke(gv, new object[] { index, null });
        gv.Repaint();
        return $"Game view size index {index}: {Handles.GetMainGameViewSize()}";
    }

    public static string Starts()
    {
        var seq = UnityEngine.Object.FindAnyObjectByType<Sequencer>();
        var shots = seq.GetComponentsInChildren<Shot>(true);
        var t = 0.0;
        var sb = new System.Text.StringBuilder();
        foreach (var s in shots)
        {
            var d = System.Math.Round(s.Duration * seq.FrameRate) / seq.FrameRate;
            sb.AppendLine($"{s.name}: start={t:F3} dur={d:F3}");
            t += d;
        }
        sb.AppendLine($"total={t:F3}");
        return sb.ToString();
    }

    public static string At(float time)
    {
        var seq = UnityEngine.Object.FindAnyObjectByType<Sequencer>();
        seq.PreviewTime = time;
        seq.RenderAt(time);
        EditorApplication.QueuePlayerLoopUpdate();
        UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
        return $"Rendered {time:F2} / {seq.TotalDuration:F2}";
    }
}
