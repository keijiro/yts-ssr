#!/usr/bin/env python3
# Generates the procedural textures of the SSR short.
# Usage: python3 AgentScripts/textures.py [pixel|coin|wet|ice|all]
#
#   pixel: pixel art for the 2D side-scroller shot (Assets/Textures/Pixel/)
#   coin:  coin faces with "앞면" / "뒷면" (Jua, OFL; the Japanese version used
#          "オモテ" / "ウラ" in Zen Maru Gothic Black)
#   wet:   wet asphalt with puddles (albedo, normal, metallic/smoothness)
#   ice:   frosted ice surface (albedo with alpha)
#
# Import settings are applied by AgentScripts/Build.cs.
import os
import sys
import numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageFilter

ROOT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..'))
TEX = os.path.join(ROOT, 'Assets/Textures')
PIXEL = os.path.join(TEX, 'Pixel')
FONT = os.path.join(ROOT, 'References/Fonts/Jua-Regular.ttf')


def hexrgb(h, a=255):
    h = h.lstrip('#')
    return (int(h[0:2], 16), int(h[2:4], 16), int(h[4:6], 16), a)


def save(img, path):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    img.save(path)
    print(path, img.size)


# ---------------------------------------------------------------------------
# Pixel art
# ---------------------------------------------------------------------------

OUTLINE = hexrgb('5B4052')
INNER = hexrgb('C49A88')

CREAM = [hexrgb('FFFBF4'), hexrgb('FCE9D6'), hexrgb('EDCDB3'), hexrgb('D9AE96')]
EAR_IN = hexrgb('F5B9C6')
EYE = hexrgb('3D2B36')
BLUSH = hexrgb('F7A3B5')


class Shape:
    # kind: 'ellipse' (cx, cy, rx, ry) or 'poly' (list of points)
    def __init__(self, kind, params, tone=0, light=(-0.6, -0.8), color=None):
        self.kind, self.params, self.tone, self.light, self.color = kind, params, tone, light, color

    def inside(self, x, y):
        if self.kind == 'ellipse':
            cx, cy, rx, ry = self.params
            return ((x - cx) / rx) ** 2 + ((y - cy) / ry) ** 2 <= 1
        pts = self.params
        n = len(pts)
        sign = None
        for i in range(n):
            x0, y0 = pts[i]
            x1, y1 = pts[(i + 1) % n]
            c = (x1 - x0) * (y - y0) - (y1 - y0) * (x - x0)
            s = c >= 0
            if sign is None:
                sign = s
            elif s != sign:
                return False
        return True

    def shade(self, x, y):
        if self.color is not None:
            return self.color
        if self.kind == 'ellipse':
            cx, cy, rx, ry = self.params
            nx, ny = (x - cx) / rx, (y - cy) / ry
        else:
            xs = [p[0] for p in self.params]
            ys = [p[1] for p in self.params]
            cx, cy = sum(xs) / len(xs), sum(ys) / len(ys)
            nx, ny = (x - cx) / 3, (y - cy) / 3
        lx, ly = self.light
        d = nx * lx + ny * ly
        t = self.tone
        if d > 0.62:
            t -= 1
        elif d < -0.42:
            t += 1
        return CREAM[max(0, min(3, t))]


def render_layers(size, layers, details=()):
    w, h = size
    color = [[None] * w for _ in range(h)]
    owner = [[-1] * w for _ in range(h)]
    for li, shape in enumerate(layers):
        mask = [[shape.inside(i + 0.5, j + 0.5) for i in range(w)] for j in range(h)]
        # Inner outline where this layer covers earlier layers
        for j in range(h):
            for i in range(w):
                if mask[j][i]:
                    continue
                if owner[j][i] < 0:
                    continue
                for di, dj in ((1, 0), (-1, 0), (0, 1), (0, -1)):
                    a, b = i + di, j + dj
                    if 0 <= a < w and 0 <= b < h and mask[b][a]:
                        color[j][i] = INNER
                        break
        for j in range(h):
            for i in range(w):
                if mask[j][i]:
                    color[j][i] = shape.shade(i + 0.5, j + 0.5)
                    owner[j][i] = li
    # Outer outline
    out = [row[:] for row in color]
    for j in range(h):
        for i in range(w):
            if color[j][i] is not None:
                continue
            for di, dj in ((1, 0), (-1, 0), (0, 1), (0, -1)):
                a, b = i + di, j + dj
                if 0 <= a < w and 0 <= b < h and color[b][a] is not None:
                    out[j][i] = OUTLINE
                    break
    for (i, j, c) in details:
        if 0 <= i < w and 0 <= j < h:
            out[j][i] = c
    img = Image.new('RGBA', size, (0, 0, 0, 0))
    for j in range(h):
        for i in range(w):
            if out[j][i] is not None:
                img.putpixel((i, j), out[j][i])
    return img


CAT = (24, 26)


def cat_frame(head_dy=0, body_dy=0, legs=((10.0, 0), (14.2, 0)), lean=0, tuck=False):
    hx = 12.4 + lean
    hy = 11.6 + head_dy
    by = 19.4 + body_dy
    layers = []
    # Tail (behind, at the back = left)
    layers.append(Shape('ellipse', (6.3, by + 0.2, 1.9, 1.9), tone=1))
    # Far leg
    (lx0, ly0), (lx1, ly1) = legs
    leg_y = 23.4 if not tuck else 22.2
    layers.append(Shape('ellipse', (lx0, leg_y + ly0, 1.8, 1.5), tone=2))
    # Body
    layers.append(Shape('ellipse', (12.0, by, 5.0, 4.0), tone=1))
    # Near leg
    layers.append(Shape('ellipse', (lx1, leg_y + ly1, 1.8, 1.5), tone=1))
    # Ears (behind the head, poking out above it)
    layers.append(Shape('poly', [(hx - 7.6, hy - 2.2), (hx - 2.0, hy - 6.2), (hx - 6.6, hy - 10.8)], tone=1))
    layers.append(Shape('poly', [(hx + 1.6, hy - 6.4), (hx + 7.4, hy - 2.6), (hx + 6.2, hy - 11.0)], tone=0))
    # Head
    layers.append(Shape('ellipse', (hx, hy, 8.3, 6.6), tone=1))
    details = []
    ex = int(round(hx + 1.4))
    ey = int(round(hy - 0.2))
    for (x, y) in ((ex, ey), (ex, ey + 1), (ex + 4, ey), (ex + 4, ey + 1)):
        details.append((x, y, EYE))
    details += [(ex - 1, ey + 2, BLUSH), (ex + 5, ey + 2, BLUSH)]
    # Inner ears
    for (x, y) in ((hx - 5.8, hy - 7.6), (hx - 5.4, hy - 6.6), (hx + 5.0, hy - 7.8), (hx + 4.6, hy - 6.8)):
        details.append((int(x), int(y), EAR_IN))
    return render_layers(CAT, layers, details)


def cat_sheet():
    frames = [
        cat_frame(),                                              # idle 0
        cat_frame(head_dy=0.6, body_dy=0.3),                      # idle 1 (breath)
        cat_frame(legs=((9.4, 0), (15.0, 0))),                    # walk 0: stride
        cat_frame(head_dy=-0.8, body_dy=-0.8, legs=((11.6, -0.6), (12.8, 0))),  # walk 1: passing
        cat_frame(legs=((15.0, 0), (9.6, 0))),                    # walk 2: other stride
        cat_frame(head_dy=-0.8, body_dy=-0.8, legs=((12.8, -0.6), (11.4, 0))),  # walk 3
        cat_frame(head_dy=-0.6, body_dy=-0.4, legs=((10.6, -0.4), (13.6, -0.6)), tuck=True),  # jump
        cat_frame(lean=-1.0, legs=((12.6, 0), (16.0, 0))),        # slide (leaning back)
    ]
    w, h = CAT
    sheet = Image.new('RGBA', (w * len(frames), h), (0, 0, 0, 0))
    for k, f in enumerate(frames):
        sheet.paste(f, (w * k, 0))
    save(sheet, os.path.join(PIXEL, 'Cat.png'))


BLOCK_COLORS = {
    'Yellow': ('FFE79A', 'FAD46A', 'D9A94A'),
    'Pink': ('FFC4D3', 'F79EB6', 'D7718F'),
    'Blue': ('BCD3FF', '8FB3F5', '6788D3'),
    'Purple': ('D8C4FA', 'BA9BEB', '8E6FC6'),
    'Green': ('C8F0CA', 'A2DEA5', '74B57A'),
    'Mint': ('C2F3EA', '98E0D4', '67B5A9'),
}


def block(name):
    hi, base, lo = (hexrgb(c) for c in BLOCK_COLORS[name])
    img = Image.new('RGBA', (16, 16), OUTLINE)
    d = ImageDraw.Draw(img)
    d.rectangle([1, 1, 14, 14], fill=base)
    d.line([(1, 1), (14, 1)], fill=hi)
    d.line([(1, 1), (1, 14)], fill=hi)
    d.line([(2, 2), (12, 2)], fill=hi)
    d.line([(1, 14), (14, 14)], fill=lo)
    d.line([(14, 1), (14, 14)], fill=lo)
    d.line([(3, 13), (13, 13)], fill=lo)
    # Rounded corners
    for (x, y) in ((0, 0), (15, 0), (0, 15), (15, 15)):
        img.putpixel((x, y), (0, 0, 0, 0))
    # Shine
    img.putpixel((3, 4), hexrgb('FFFFFF'))
    img.putpixel((4, 4), hexrgb('FFFFFF'))
    img.putpixel((3, 5), hexrgb('FFFFFF'))
    return img


def blocks():
    for name in BLOCK_COLORS:
        save(block(name), os.path.join(PIXEL, f'Block{name}.png'))


def dither_band(img, y0, y1, c0, c1):
    # Vertical gradient from c0 to c1 with ordered dithering (4 levels)
    bayer = [[0, 8, 2, 10], [12, 4, 14, 6], [3, 11, 1, 9], [15, 7, 13, 5]]
    w = img.width
    for y in range(y0, y1):
        t = (y - y0) / max(1, (y1 - y0 - 1))
        for x in range(w):
            thr = (bayer[y % 4][x % 4] + 0.5) / 16
            img.putpixel((x, y), c1 if t > thr else c0)


def sky():
    W, H = 144, 144
    img = Image.new('RGBA', (W, H), hexrgb('C2E8DD'))
    bands = [(0, 26, 'BCE6DA', 'CBEDE2'), (26, 50, 'CBEDE2', 'DCF4EA'),
             (50, 74, 'DCF4EA', 'F5F2DA')]
    for y0, y1, c0, c1 in bands:
        dither_band(img, y0, y1, hexrgb(c0), hexrgb(c1))
    # Sparkles
    for (x, y) in ((20, 10), (64, 6), (100, 18), (128, 8), (44, 30)):
        img.putpixel((x, y), hexrgb('FFFFFF'))
    save(img, os.path.join(PIXEL, 'Sky.png'))


def hills():
    W, H = 144, 30
    img = Image.new('RGBA', (W, H), (0, 0, 0, 0))
    far, near, rim = hexrgb('BFE4D2'), hexrgb('A3D6C0'), hexrgb('E0F4EA')
    for x in range(W):
        y_far = 12 + 5 * np.sin(x * 0.07 + 1.0) + 3 * np.sin(x * 0.19)
        y_near = 19 + 4 * np.sin(x * 0.11 + 2.5) + 2 * np.sin(x * 0.31)
        for y in range(H):
            if y >= y_near:
                img.putpixel((x, y), near)
            elif y >= y_far:
                img.putpixel((x, y), far)
        yf = int(np.ceil(y_far))
        if 0 <= yf < H and yf < y_near:
            img.putpixel((x, yf), rim)
    save(img, os.path.join(PIXEL, 'Hills.png'))


def cloud(w, h, blobs):
    img = Image.new('RGBA', (w, h), (0, 0, 0, 0))
    inside = np.zeros((h, w), bool)
    yy, xx = np.mgrid[0:h, 0:w] + 0.5
    for (cx, cy, r) in blobs:
        inside |= (xx - cx) ** 2 + (yy - cy) ** 2 <= r * r
    inside[h - 2:, :] &= False
    base, shade, line = hexrgb('FFFFFF'), hexrgb('E4F4EE'), hexrgb('C2E2D6')
    for y in range(h):
        for x in range(w):
            if inside[y, x]:
                below = y + 1 < h and not inside[y + 1, x]
                img.putpixel((x, y), shade if (y > h * 0.55 or below) else base)
            else:
                for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
                    a, b = x + dx, y + dy
                    if 0 <= a < w and 0 <= b < h and inside[b, a]:
                        img.putpixel((x, y), line)
                        break
    return img


def clouds():
    save(cloud(32, 13, [(9, 8, 5), (16, 6, 6), (23, 8, 5), (16, 9, 5)]), os.path.join(PIXEL, 'Cloud1.png'))
    save(cloud(24, 11, [(7, 7, 4.2), (13, 5.5, 5), (18, 7.5, 4)]), os.path.join(PIXEL, 'Cloud2.png'))


def ice():
    # The frozen ground seen from the side: a bright surface edge, then the
    # ice body with glints. The reflection is drawn over it.
    W, H = 144, 70
    img = Image.new('RGBA', (W, H), hexrgb('9AD3EE'))
    dither_band(img, 2, 30, hexrgb('A9DCF2'), hexrgb('8EC8EA'))
    dither_band(img, 30, H, hexrgb('8EC8EA'), hexrgb('76B0DE'))
    d = ImageDraw.Draw(img)
    d.line([(0, 0), (W, 0)], fill=hexrgb('F7FEFF'))
    d.line([(0, 1), (W, 1)], fill=hexrgb('D9F4FF'))
    save(img, os.path.join(PIXEL, 'Ice.png'))

    # Glossy sheen drawn over the reflection: diagonal glints
    sheen = Image.new('RGBA', (W, H), (0, 0, 0, 0))
    s = ImageDraw.Draw(sheen)
    for x0, width in ((12, 3), (20, 1), (58, 4), (68, 1), (104, 3), (112, 1), (136, 2)):
        for k in range(width):
            s.line([(x0 + k, 3), (x0 + k - 16, 19)], fill=(255, 255, 255, 90))
    for (x, y) in ((30, 40), (31, 40), (86, 52), (122, 33), (8, 58)):
        sheen.putpixel((x, y), (255, 255, 255, 160))
    save(sheen, os.path.join(PIXEL, 'Sheen.png'))


def heart():
    rows = ['.oo.oo.',
            'ohhorro',
            'ohrrrro',
            'orrrrro',
            '.orrro.',
            '..oro..',
            '...o...']
    pal = {'o': OUTLINE, 'r': hexrgb('F7708F'), 'h': hexrgb('FFD0DB')}
    img = Image.new('RGBA', (7, 7), (0, 0, 0, 0))
    for y, row in enumerate(rows):
        for x, ch in enumerate(row):
            if ch in pal:
                img.putpixel((x, y), pal[ch])
    save(img, os.path.join(PIXEL, 'Heart.png'))


def pixel():
    cat_sheet()
    blocks()
    sky()
    hills()
    clouds()
    ice()
    heart()


# ---------------------------------------------------------------------------
# Coin faces
# ---------------------------------------------------------------------------

def coin_face(path, text, face, ring, size):
    S = 1024
    img = Image.new('RGBA', (S, S), hexrgb(ring))
    d = ImageDraw.Draw(img)
    m = 70
    d.ellipse([m, m, S - m, S - m], fill=hexrgb(face))
    d.ellipse([m + 28, m + 28, S - m - 28, S - m - 28], outline=hexrgb(ring), width=10)
    font = ImageFont.truetype(FONT, size)
    box = d.textbbox((0, 0), text, font=font)
    tw, th = box[2] - box[0], box[3] - box[1]
    x = (S - tw) / 2 - box[0]
    y = (S - th) / 2 - box[1]
    shadow = Image.new('RGBA', (S, S), (0, 0, 0, 0))
    ImageDraw.Draw(shadow).text((x + 8, y + 12), text, font=font, fill=(0, 0, 0, 90))
    shadow = shadow.filter(ImageFilter.GaussianBlur(6))
    img.alpha_composite(shadow)
    ImageDraw.Draw(img).text((x, y), text, font=font, fill=(255, 255, 255, 255))
    save(img.convert('RGB'), path)


def coin():
    coin_face(os.path.join(TEX, 'CoinFront.png'), '앞면', 'FF7F98', 'FFD3DC', 300)
    coin_face(os.path.join(TEX, 'CoinBack.png'), '뒷면', '5E9BFF', 'CFE2FF', 300)


# ---------------------------------------------------------------------------
# Tileable noise helpers
# ---------------------------------------------------------------------------

def periodic_noise(n, scale, seed, power=2.0):
    # Band-limited periodic noise: white noise filtered in frequency space.
    rng = np.random.default_rng(seed)
    white = rng.standard_normal((n, n))
    f = np.fft.fftfreq(n)
    fx, fy = np.meshgrid(f, f)
    r = np.sqrt(fx * fx + fy * fy) * n / scale
    filt = 1 / (1 + r ** power)
    filt[0, 0] = 0
    out = np.real(np.fft.ifft2(np.fft.fft2(white) * filt))
    return (out - out.mean()) / (out.std() + 1e-9)


def normal_map(height, strength):
    gx = (np.roll(height, -1, 1) - np.roll(height, 1, 1)) * 0.5
    gy = (np.roll(height, -1, 0) - np.roll(height, 1, 0)) * 0.5
    nx, ny, nz = -gx * strength, gy * strength, np.ones_like(height)
    l = np.sqrt(nx * nx + ny * ny + nz * nz)
    n = np.stack([nx / l, ny / l, nz / l], -1)
    return Image.fromarray(np.uint8(np.clip((n * 0.5 + 0.5) * 255 + 0.5, 0, 255)))


def smoothstep(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0, 1)
    return t * t * (3 - 2 * t)


# ---------------------------------------------------------------------------
# Wet asphalt with puddles
# ---------------------------------------------------------------------------

def wet():
    N = 2048
    # Puddles: low frequency blobs, a few large and many small
    p = periodic_noise(N, 3.0, 11, 2.6) * 0.8 + periodic_noise(N, 9.0, 12, 2.2) * 0.35
    puddle = smoothstep(0.55, 0.75, p)

    # Asphalt: aggregate bumps + fine grain
    stones = periodic_noise(N, 260.0, 21, 3.0)
    grain = periodic_noise(N, 700.0, 22, 2.0)
    swell = periodic_noise(N, 20.0, 23, 2.0)
    height = stones * 0.9 + grain * 0.35 + swell * 1.5
    height = height * (1 - puddle)  # water fills the puddles flat

    save(normal_map(height, 0.6), os.path.join(TEX, 'WetNormal.png'))

    # Albedo: dark asphalt with variation; wet puddles darker
    tone = 0.085 + 0.025 * stones + 0.015 * periodic_noise(N, 30.0, 31, 2.0)
    tone = np.clip(tone, 0.03, 0.16) * (1 - 0.4 * puddle)
    albedo = np.stack([tone * 0.96, tone * 0.95, tone * 1.05], -1)
    srgb = np.clip(albedo, 0, 1) ** (1 / 2.2)
    save(Image.fromarray(np.uint8(srgb * 255 + 0.5)), os.path.join(TEX, 'WetAlbedo.png'))

    # Metallic (R = 0) and smoothness (A): glossy wet asphalt, mirror puddles
    wetness = 0.44 + 0.1 * periodic_noise(N, 14.0, 41, 2.0) - 0.08 * np.clip(stones, 0, None)
    smooth = np.clip(wetness, 0.25, 0.62) * (1 - puddle) + 0.97 * puddle
    mask = np.zeros((N, N, 4), np.uint8)
    mask[..., 3] = np.uint8(np.clip(smooth, 0, 1) * 255 + 0.5)
    save(Image.fromarray(mask, 'RGBA'), os.path.join(TEX, 'WetMask.png'))


# Darkness over the far road (shots 11-12): alpha rises with the distance
# from the center of the 120 m floor, so the road fades into the night even
# where SSR (composited after the fog) would light it up.
def night_fade():
    N, size = 512, 120.0
    c = (np.arange(N) + 0.5) / N - 0.5
    r = np.hypot(*np.meshgrid(c, c)) * size
    alpha = smoothstep(5.5, 12.0, r)
    out = np.ones((N, N, 4), np.float32)
    out[..., 3] = alpha
    save(Image.fromarray(np.uint8(out * 255 + 0.5), 'RGBA'), os.path.join(TEX, 'NightFade.png'))


# ---------------------------------------------------------------------------
# Frosted ice (albedo + alpha for the transparent ice floor)
# ---------------------------------------------------------------------------

def ice_surface():
    N = 1024
    frost = periodic_noise(N, 40.0, 51, 2.2)
    streak = periodic_noise(N, 120.0, 52, 2.0)
    # Scratches: thin lines from a few random segments
    img = Image.new('L', (N, N), 0)
    d = ImageDraw.Draw(img)
    rng = np.random.default_rng(53)
    for _ in range(140):
        x, y = rng.uniform(0, N, 2)
        a = rng.uniform(0, np.pi)
        l = rng.uniform(30, 220)
        for ox in (-N, 0, N):
            for oy in (-N, 0, N):
                d.line([(x + ox, y + oy), (x + ox + np.cos(a) * l, y + oy + np.sin(a) * l)],
                       fill=int(rng.uniform(60, 150)), width=1)
    scratch = np.asarray(img.filter(ImageFilter.GaussianBlur(0.7)), np.float32) / 255
    white = np.clip(0.16 * smoothstep(0.3, 1.6, frost) + 0.08 * smoothstep(0.5, 2.0, streak) + 0.8 * scratch, 0, 1)
    base = np.array([0.80, 0.93, 1.0])
    rgb = base[None, None, :] * (1 - white[..., None]) + white[..., None]
    alpha = 0.2 + 0.5 * white
    out = np.concatenate([rgb, alpha[..., None]], -1)
    save(Image.fromarray(np.uint8(np.clip(out, 0, 1) * 255 + 0.5), 'RGBA'), os.path.join(TEX, 'IceSurface.png'))


def main():
    what = sys.argv[1] if len(sys.argv) > 1 else 'all'
    if what in ('pixel', 'all'):
        pixel()
    if what in ('coin', 'all'):
        coin()
    if what in ('wet', 'all'):
        wet()
    if what in ('wet', 'fade', 'all'):
        night_fade()
    if what in ('ice', 'all'):
        ice_surface()


if __name__ == '__main__':
    main()
