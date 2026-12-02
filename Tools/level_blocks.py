"""Makes the level-select block faces in the style of the original menu
blocks (460 x 225, cream face, navy border, rounded corners), lettered in
WBXKomiX Medium, the font the originals used.

    python level_blocks.py <Resources folder> [path to wbxkomix-medium.ttf]

The font isn't included (check its licence before sharing it); by default it's
looked for next to this script.
"""
import math
import os
import sys
from PIL import Image, ImageDraw, ImageFont

OUT = sys.argv[1]
FONT = sys.argv[2] if len(sys.argv) > 2 else os.path.join(os.path.dirname(os.path.abspath(__file__)), "wbxkomix-medium.ttf")
W, H = 460, 225
NAVY = (27, 20, 100, 255)
CREAM = (255, 223, 145, 255)
GREY_FACE = (196, 190, 176, 255)
GREY_INK = (110, 104, 120, 255)

# The original Start Game block's lettering is this size (its START is 270
# pixels wide); titles use it where they fit, subtitles about half.
TITLE_SIZE = 68
SUB_SIZE = 38


def symbol_font(path):
    """WBXKomiX is a 1999 "symbol" font: its letters sit at U+F020 onward
    instead of at their usual codes, so text has to be shifted to reach them."""
    try:
        from fontTools.ttLib import TTFont
        cmap = TTFont(path)["cmap"].getBestCmap() or {}
        return ord("A") not in cmap and (0xF000 + ord("A")) in cmap
    except ImportError:
        return os.path.basename(path).lower().startswith("wbxkomix")


SYMBOL = symbol_font(FONT)


def enc(text):
    return "".join(chr(0xF000 + ord(c)) for c in text) if SYMBOL else text


def measure_border():
    im = Image.open(os.path.join(OUT, "menuitem_start_large_trimmed.png")).convert("RGBA")
    n = 0
    while im.getpixel((n, H // 2))[:3] == NAVY[:3]:
        n += 1
    return n


def fit(text, size, width):
    while size > 10:
        f = ImageFont.truetype(FONT, size)
        if f.getbbox(enc(text))[2] <= width:
            return f
        size -= 2
    return ImageFont.truetype(FONT, size)


def star(d, cx, cy, r, fill, outline):
    pts = []
    for i in range(10):
        a = -math.pi / 2 + i * math.pi / 5
        rr = r if i % 2 == 0 else r * 0.45
        pts.append((cx + rr * math.cos(a), cy + rr * math.sin(a)))
    d.polygon(pts, fill=fill, outline=outline)


def block(title, sub, face, ink, border, badge=None):
    im = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    d = ImageDraw.Draw(im)
    d.rounded_rectangle([0, 0, W - 1, H - 1], radius=8, fill=border)
    b = BORDER
    d.rounded_rectangle([b, b, W - 1 - b, H - 1 - b], radius=4, fill=face)
    inner = W - 2 * b - 40
    tf = fit(title, TITLE_SIZE, inner)
    sf = fit(sub, SUB_SIZE, inner - (90 if badge else 0))
    tb, sb = tf.getbbox(enc(title)), sf.getbbox(enc(sub))
    th, sh, gap = tb[3] - tb[1], sb[3] - sb[1], 22
    y = (H - (th + gap + sh)) / 2
    d.text(((W - (tb[2] - tb[0])) / 2 - tb[0], y - tb[1]), enc(title), font=tf, fill=ink)
    y += th + gap
    sx = (W - (sb[2] - sb[0])) / 2 - sb[0]
    d.text((sx, y - sb[1]), enc(sub), font=sf, fill=ink)
    if badge:
        # Stars either side of the subtitle: cleared.
        cy = y + sh / 2
        for cx in (sx - 28, sx + (sb[2] - sb[0]) + 28):
            star(d, cx, cy, 17, badge, ink)
    return im


BORDER = measure_border()
levels = [
    (1, "GREENPATH", 20),
    (2, "GODHOME", 20),
    (3, "PATH OF PAIN", 40),
]
for n, title, pitches in levels:
    # The last level is drawn inverted: pale ink on the navy, a dread warning.
    face, ink, border = (NAVY, CREAM, CREAM) if n == 3 else (CREAM, NAVY, NAVY)
    block(title, f"{pitches} PITCHES", face, ink, border).save(os.path.join(OUT, f"level{n}_open.png"))
    block(title, "CLEARED", face, ink, border, badge=(255, 200, 40, 255)).save(os.path.join(OUT, f"level{n}_cleared.png"))
    block(title, "LOCKED", GREY_FACE, GREY_INK, GREY_INK).save(os.path.join(OUT, f"level{n}_locked.png"))
print("border", BORDER, "font", os.path.basename(FONT), "symbol-mapped" if SYMBOL else "")
