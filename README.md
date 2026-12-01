# SSR Short

A Unity project that produces a YouTube Shorts video (Japanese narration, 2160×2160, 60 fps, about 65 seconds) explaining screen space reflections (SSR) in real-time graphics.

The reflections in the video use the actual techniques they explain: a planar reflection camera for the vanity mirror, a flipped copy of the character under an ice floor, flipped sprites in a pixel art scene, and URP's Screen Space Reflection renderer feature (Unity 6.7) for everything else.

## Requirements

- Unity 6000.7 with URP 17.7, Recorder, and glTFast (see `Packages/manifest.json`)
- Python 3 with numpy, scipy, and Pillow, and ffmpeg (texture generation, caption alignment, mastering)

## Usage

- Open `Assets/Scenes/Main.unity`. Set `PreviewTime` on the `Sequencer` object to scrub through the video in Edit Mode, or enter Play Mode to watch it with narration.
- Choose **SSR Short > Record Movie** to render the final video to `Recordings/`. **Record Draft** renders a quicker 1080p version. After recording, `AgentScripts/master.py` adds the channel overlay, the closing fade, and the BGM, and writes `<movie>_YT.mp4` for upload.

## Layout

| Path | Contents |
|---|---|
| `Assets/Scripts` | Runtime code: view renderer, shots, sequencer, view director (zoom, shrink, spotlight), UI compositor, planar mirror, procedural animators |
| `Assets/Scripts/Editor` | One-click recording with the Recorder |
| `AgentScripts` | Scene builder (`Build.cs` generates `Main.unity`), texture generator, preview, alignment, and mastering tools |
| `References` | Script, narration, BGM, channel overlay, manual page capture, and font sources |
| `Docs` | Detailed design notes and work history (in Japanese) |

The narration audio and the character model were provided as project inputs. The caption font is Shippori Mincho, and the coin lettering uses Zen Maru Gothic (both SIL Open Font License).
