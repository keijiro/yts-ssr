#!/usr/bin/env python3
# Finishes a recorded movie for YouTube.
# Usage: python3 AgentScripts/master.py <movie.mp4> [--fade SECONDS]
#        -> <movie>_YT.mp4 next to the input
#
# Picture:
# 1. Composites the channel overlay (References/Overlay.mov, made by
#    overlay.py) over the movie. Its alpha is premultiplied, so it is
#    unpremultiplied before the (straight alpha) overlay filter; ffmpeg's
#    own premultiplied modes give wrong colors with it. The overlay only
#    animates at the beginning, and its last frame is held until the end.
# 2. Fades the picture, overlay included, to black over the last FADE
#    seconds. The last frame is fully black.
# 3. Encodes the result at the bitrate of the Recorder (100 Mbps at 2160p60;
#    a lower rate smooths out the dithering and brings the banding back).
#
# Sound:
# 1. Mixes the BGM under the recorded narration at BGM_GAIN and fades it out
#    together with the picture.
# 2. Raises the mix to TARGET LUFS (YouTube's reference loudness). A plain
#    gain would push the narration peaks over 0 dBFS, so a limiter running
#    at 4x oversampling (an approximate true-peak limiter) holds them at
#    CEILING. The gain is refined until the limited mix hits TARGET.
#
# The BGM level is relative to the narration as recorded, so the balance
# between the two stays the same after the loudness normalization.
import argparse
import json
import os
import re
import shutil
import subprocess
import sys
import tempfile

ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..')
BGM = os.path.join(ROOT, 'References/BGM.mp3')
OVERLAY = os.path.join(ROOT, 'References/Overlay.mov')

TARGET = -14.0    # integrated loudness (LUFS)
TOLERANCE = 0.05  # LU
CEILING = -1.5    # limiter ceiling (dBTP), leaving room for the AAC encoder
MAX_TP = -1.0     # acceptable true peak of the encoded audio (dBTP)
BGM_GAIN = -25.0  # dB
FADE = 0.5        # closing fade to black (s)
VIDEO_BITRATE = 100e6 / (2160 * 2160 * 60)  # bits per pixel per frame (100 Mbps at 2160p60)
RATE = 48000
OVERSAMPLE = 4
BITRATE = '256k'


def tool(name):
    # Unity's process environment may not include Homebrew's bin directory.
    for path in (shutil.which(name), f'/opt/homebrew/bin/{name}', f'/usr/local/bin/{name}'):
        if path and os.path.exists(path):
            return path
    sys.exit(f'{name} not found')


FFMPEG, FFPROBE = tool('ffmpeg'), tool('ffprobe')


def run(args):
    p = subprocess.run(args, capture_output=True, text=True)
    if p.returncode != 0:
        sys.exit(f'Command failed: {" ".join(args)}\n{p.stderr[-2000:]}')
    return p


def probe(path):
    out = run([FFPROBE, '-v', 'error', '-show_streams', '-of', 'json', path]).stdout
    streams = json.loads(out)['streams']
    video = next(s for s in streams if s['codec_type'] == 'video')
    if not any(s['codec_type'] == 'audio' for s in streams):
        sys.exit(f'{path} has no audio stream')
    num, den = map(int, video['r_frame_rate'].split('/'))
    return float(video['duration']), num / den, (video['width'], video['height'])


# Overlay -> fade. The overlay is resized in premultiplied form, then
# unpremultiplied (fully transparent pixels become black) and converted to
# BT.709 limited-range YUV like the movie.
def picture_graph(fps, size, fade_start, fade_length):
    unpremultiply = ':'.join(
        f"{c}='if(alpha(X,Y),min(255,{c}(X,Y)*255/alpha(X,Y)),0)'" for c in 'rgb')
    return (
        f'[2:v]fps={fps:g},scale={size[0]}:{size[1]}:flags=area,format=rgba,'
        f"geq={unpremultiply}:a='alpha(X,Y)',"
        f'scale=in_range=pc:out_color_matrix=bt709:out_range=tv,format=yuva444p[o];'
        f'[0:v][o]overlay=eof_action=repeat:format=yuv420,'
        f'fade=t=out:st={fade_start:.6f}:d={fade_length:.6f},format=yuv420p[v]')


# Integrated loudness, true peak, and loudness range (EBU R128)
def measure(path, af=None):
    chain = (af + ',' if af else '') + 'loudnorm=print_format=json'
    err = run([FFMPEG, '-hide_banner', '-nostats', '-i', path, '-vn',
               '-af', chain, '-f', 'null', '-']).stderr
    m = json.loads(re.findall(r'\{[^{}]*"input_i"[^{}]*\}', err)[-1])
    return float(m['input_i']), float(m['input_tp']), float(m['input_lra'])


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('movie')
    ap.add_argument('--fade', type=float, default=FADE,
                    help='length of the closing fade to black (s)')
    ap.add_argument('--bgm', default=BGM)
    ap.add_argument('--overlay', default=OVERLAY)
    ap.add_argument('--bgm-gain', type=float, default=BGM_GAIN)
    ap.add_argument('--out')
    args = ap.parse_args()

    movie = args.movie
    out = args.out or os.path.splitext(movie)[0] + '_YT.mp4'
    duration, fps, size = probe(movie)
    if not os.path.exists(args.overlay):
        sys.exit(f'{args.overlay} not found (run AgentScripts/overlay.py)')

    # The picture is fully black from the start of the last frame, and the
    # BGM reaches silence at the same moment.
    fade_start = duration - args.fade
    fade_length = args.fade - 1 / fps

    bgm_length = float(run([FFPROBE, '-v', 'error', '-show_entries', 'format=duration',
                            '-of', 'csv=p=0', args.bgm]).stdout)
    if bgm_length < duration:
        sys.exit(f'The BGM ({bgm_length:.1f} s) is shorter than the movie ({duration:.1f} s)')

    with tempfile.TemporaryDirectory() as tmp:
        mix = os.path.join(tmp, 'mix.wav')
        master = os.path.join(tmp, 'master.wav')

        graph = (
            f'[0:a]aresample={RATE},apad=whole_dur={duration},atrim=end={duration}[n];'
            f'[1:a]atrim=end={duration},asetpts=PTS-STARTPTS,aresample={RATE},'
            f'volume={args.bgm_gain}dB,'
            f'afade=t=out:st={fade_start:.6f}:d={fade_length:.6f}[b];'
            f'[n][b]amix=inputs=2:duration=first:normalize=0,'
            f'aformat=sample_fmts=flt:channel_layouts=stereo')
        run([FFMPEG, '-hide_banner', '-y', '-i', movie, '-i', args.bgm,
             '-filter_complex', graph, '-c:a', 'pcm_f32le', mix])

        mix_i, mix_tp, _ = measure(mix)
        limit = 10 ** (CEILING / 20)
        gain = TARGET - mix_i
        for _ in range(5):
            chain = (f'volume={gain:.3f}dB,aresample={RATE * OVERSAMPLE},'
                     f'alimiter=limit={limit:.6f}:attack=5:release=50:level=0:latency=1,'
                     f'aresample={RATE}')
            run([FFMPEG, '-hide_banner', '-y', '-i', mix, '-af', chain,
                 '-c:a', 'pcm_f32le', master])
            master_i, _, _ = measure(master)
            if abs(master_i - TARGET) < TOLERANCE: break
            gain += TARGET - master_i

        encoders = run([FFMPEG, '-hide_banner', '-encoders']).stdout
        acodec = 'aac_at' if re.search(r'\baac_at\b', encoders) else 'aac'
        vcodec = ('h264_videotoolbox' if re.search(r'\bh264_videotoolbox\b', encoders)
                  else 'libx264')
        vbitrate = round(VIDEO_BITRATE * size[0] * size[1] * fps)
        run([FFMPEG, '-hide_banner', '-y', '-i', movie, '-i', master, '-i', args.overlay,
             '-filter_complex', picture_graph(fps, size, fade_start, fade_length),
             '-map', '[v]', '-map', '1:a',
             '-c:v', vcodec, '-b:v', str(vbitrate), '-profile:v', 'high',
             '-colorspace', 'bt709', '-color_primaries', 'bt709',
             '-color_trc', 'bt709', '-color_range', 'tv',
             '-c:a', acodec, '-b:a', BITRATE, '-movflags', '+faststart', out])

    out_i, out_tp, out_lra = measure(out)
    print(f'Mix: {mix_i:.1f} LUFS, {mix_tp:.1f} dBTP -> gain {gain:+.2f} dB')
    print(f'{out}: {out_i:.1f} LUFS, {out_tp:.1f} dBTP, LRA {out_lra:.1f} LU')
    if abs(out_i - TARGET) > 0.5 or out_tp > MAX_TP:
        sys.exit(f'Out of spec (target {TARGET} LUFS, true peak <= {MAX_TP} dBTP)')


if __name__ == '__main__':
    main()
