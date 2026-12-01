using System.Threading.Tasks;
using UnityEditor;
using UnityEditor.Recorder;
using UnityEditor.Recorder.Encoder;
using UnityEditor.Recorder.Input;
using UnityEngine;
using Unity.Scripting.LifecycleManagement;
using Process = System.Diagnostics.Process;
using ProcessStartInfo = System.Diagnostics.ProcessStartInfo;

namespace SsrShort.Editor {

// One-click movie recording: enters Play Mode, records the whole sequence
// (video + narration audio) with the Recorder, then exits Play Mode and
// finishes the movie for YouTube (AgentScripts/master.py: channel overlay,
// closing fade, BGM, and loudness normalization) into <movie>_YT.mp4.
[InitializeOnLoad, NoAutoStaticsCleanup]
static class MovieRecording
{
    const string PendingKey = "SsrShort.RecordPending";
    const string DraftKey = "SsrShort.RecordDraft";
    const string MuteKey = "SsrShort.RestoreMute";
    const string MasterKey = "SsrShort.MasterPath";

    // Bitrate at 2160p60 (the draft gets the same bits per pixel)
    const int BitRate = 100;

    static RecorderController _controller;
    static string _outputPath;

    static MovieRecording()
      => EditorApplication.playModeStateChanged += OnPlayModeStateChanged;

    [MenuItem("SSR Short/Record Movie")]
    static void Record() => Begin(false);

    // Quick check at 1080p
    [MenuItem("SSR Short/Record Draft")]
    static void RecordDraft() => Begin(true);

    [MenuItem("SSR Short/Record Movie", true)]
    [MenuItem("SSR Short/Record Draft", true)]
    static bool ValidateRecord() => !EditorApplication.isPlaying;

    static void Begin(bool draft)
    {
        SessionState.SetBool(PendingKey, true);
        SessionState.SetBool(DraftKey, draft);
        EditorApplication.EnterPlaymode();
    }

    static void OnPlayModeStateChanged(PlayModeStateChange state)
    {
        // The Game view mute also silences the recorded audio track, so it
        // is lifted during recording and restored afterwards.
        if (state == PlayModeStateChange.EnteredEditMode && SessionState.GetBool(MuteKey, false))
        {
            SessionState.SetBool(MuteKey, false);
            EditorUtility.audioMasterMute = true;
        }

        if (state == PlayModeStateChange.EnteredEditMode)
        {
            var path = SessionState.GetString(MasterKey, "");
            SessionState.EraseString(MasterKey);
            if (path != "") Master(path);
        }

        if (state != PlayModeStateChange.EnteredPlayMode) return;
        if (!SessionState.GetBool(PendingKey, false)) return;
        SessionState.SetBool(PendingKey, false);
        StartRecording();
    }

    // First unused take number, so that earlier takes are never overwritten
    static int NextTake(string prefix)
    {
        var take = 1;
        while (System.IO.File.Exists($"{prefix}{take:000}.mp4")) take++;
        return take;
    }

    static void StartRecording()
    {
        var sequencer = Object.FindAnyObjectByType<Sequencer>();
        if (sequencer == null)
        {
            Debug.LogError("No Sequencer found in the open scene.");
            return;
        }

        var draft = SessionState.GetBool(DraftKey, false);
        var resolution = draft ? 1080 : 2160;

        var fps = sequencer.FrameRate;
        var frames = Mathf.CeilToInt(sequencer.TotalDuration * fps);

        var movie = ScriptableObject.CreateInstance<MovieRecorderSettings>();
        movie.name = "SSR Short";
        movie.Enabled = true;
        // An explicit high bitrate keeps the camera dithering (the presets
        // smooth it out and bring the banding back).
        movie.EncoderSettings = new CoreEncoderSettings
        {
            Codec = CoreEncoderSettings.OutputCodec.MP4,
            EncodingQuality = CoreEncoderSettings.VideoEncodingQuality.Custom,
            EncodingProfile = CoreEncoderSettings.H264EncodingProfile.High,
            TargetBitRate = draft ? BitRate / 4 : BitRate
        };
        movie.ImageInputSettings = new GameViewInputSettings
        {
            OutputWidth = resolution,
            OutputHeight = resolution
        };
        movie.AudioInputSettings.PreserveAudio = true;
        var prefix = draft ? "Recordings/SsrShort_KO_Draft_" : "Recordings/SsrShort_KO_";
        movie.OutputFile = prefix + "<Take>";
        movie.Take = NextTake(prefix);
        _outputPath = $"{prefix}{movie.Take:000}.mp4";

        var settings = ScriptableObject.CreateInstance<RecorderControllerSettings>();
        settings.AddRecorderSettings(movie);
        settings.SetRecordModeToFrameInterval(0, frames - 1);
        settings.FrameRate = fps;
        settings.FrameRatePlayback = FrameRatePlayback.Constant;
        settings.CapFrameRate = true;

        if (EditorUtility.audioMasterMute)
        {
            SessionState.SetBool(MuteKey, true);
            EditorUtility.audioMasterMute = false;
        }

        sequencer.Restart();

        _controller = new RecorderController(settings);
        _controller.PrepareRecording();
        _controller.StartRecording();
        EditorApplication.update += WaitForCompletion;

        Debug.Log($"Recording {frames} frames at {fps} fps ({sequencer.TotalDuration:F2} s).");
    }

    static void WaitForCompletion()
    {
        if (_controller != null && _controller.IsRecording()) return;
        EditorApplication.update -= WaitForCompletion;
        _controller = null;
        Debug.Log("Recording completed.");

        // Not playing: the recording was cut short by leaving Play Mode.
        if (!EditorApplication.isPlaying) return;

        // Mastered after exiting Play Mode, when the movie file is closed
        SessionState.SetString(MasterKey, _outputPath);
        EditorApplication.ExitPlaymode();
    }

    // Runs AgentScripts/master.py in the background
    static void Master(string path)
    {
        Debug.Log($"Mastering {path}...");
        var args = $"AgentScripts/master.py \"{path}\"";
        var info = new ProcessStartInfo("python3", args)
          { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        Task.Run(() =>
        {
            try
            {
                using var proc = Process.Start(info);
                var stdout = proc.StandardOutput.ReadToEndAsync();
                var stderr = proc.StandardError.ReadToEnd();
                proc.WaitForExit();
                var log = (stdout.Result + stderr).Trim();
                if (proc.ExitCode == 0)
                    Debug.Log($"Mastering completed.\n{log}");
                else
                    Debug.LogError($"Mastering failed.\n{log}");
            }
            catch (System.Exception e)
            {
                Debug.LogException(e);
            }
        });
    }
}

} // namespace SsrShort.Editor
