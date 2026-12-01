#!/bin/zsh
# Usage: sheet.sh <name> <cols> <t1> <t2> ...  -> Screenshots/<name>.png
P=$(cd "$(dirname "$0")/.." && pwd)
cd "$P"
name=$1; cols=$2; shift 2
files=()
for t in "$@"; do
  unity command script run --file AgentScripts/Preview.cs --entry Preview.At --args "[$t]" --project-path "$P" >/dev/null 2>&1
  sleep 0.5
  f="Screenshots/${name}_$t.png"
  unity command capture game_view --width 1080 --height 1080 --output-path "$f" --project-path "$P" >/dev/null 2>&1
  files+=("$f")
done
python3 - "$name" "$cols" "${files[@]}" <<'PY'
import sys
from PIL import Image, ImageDraw
name, cols, files = sys.argv[1], int(sys.argv[2]), sys.argv[3:]
S = 540
rows = (len(files) + cols - 1) // cols
out = Image.new('RGB', (cols * S, rows * S), (0, 0, 0))
d = ImageDraw.Draw(out)
for i, f in enumerate(files):
    im = Image.open(f).convert('RGB').resize((S, S))
    x, y = (i % cols) * S, (i // cols) * S
    out.paste(im, (x, y))
    d.rectangle([x, y, x + 90, y + 26], fill=(0, 0, 0))
    d.text((x + 6, y + 6), f.split('_')[-1][:-4], fill=(255, 255, 0))
out.save(f'Screenshots/{name}.png')
PY
