#!/usr/bin/env python3
# Converts the channel overlay template (Unity logo and "QUICK TIPS" tag)
# into References/Overlay.mov, which master.py composites over the movie.
# Usage: python3 AgentScripts/overlay.py "<Shorts Template.mov>"
#
# The template (ProRes 4444, 2160x2160, 60 fps, 60 s) only animates at the
# beginning: its last change is at 2.15 s, and it stays still after that.
# Only the first DURATION seconds are kept, and master.py holds the last
# frame until the end of the movie. The frames are stored losslessly as
# 8-bit RGBA PNG at the template's frame rate. The alpha stays premultiplied,
# as in the template, so the file looks dark at the edges in plain viewers.
import argparse
import os
import shutil
import subprocess
import sys

ROOT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..'))
OUTPUT = os.path.join(ROOT, 'References/Overlay.mov')
DURATION = 2.5  # s


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('template')
    ap.add_argument('--duration', type=float, default=DURATION)
    ap.add_argument('--out', default=OUTPUT)
    args = ap.parse_args()

    ffmpeg = shutil.which('ffmpeg') or sys.exit('ffmpeg not found')
    # The template is BT.709 limited range; converted to full-range RGB.
    vf = 'scale=in_color_matrix=bt709:in_range=tv:out_range=pc,format=rgba'
    subprocess.run([ffmpeg, '-hide_banner', '-v', 'error', '-y',
                    '-t', str(args.duration), '-i', args.template,
                    '-map', '0:v', '-vf', vf, '-c:v', 'png',
                    '-map_metadata', '-1', '-write_tmcd', '0', args.out], check=True)
    print(f'{args.out}: {os.path.getsize(args.out) / 1e6:.1f} MB')


if __name__ == '__main__':
    main()
