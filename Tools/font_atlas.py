"""Makes the lettering sheet the mod draws its on-screen text from: every
character the minigame uses, in WBXKomiX Medium (the font of the original's
menu blocks), white on clear so it can be tinted, plus where each one sits.

    python font_atlas.py <Resources folder> [path to wbxkomix-medium.ttf]

Writes comic_font.png and comic_font.txt. The font itself isn't included
(its licence doesn't allow passing it on); by default it's looked for next to
this script, like level_blocks.py.

comic_font.txt: a header line "size ascent descent line", then one line per
character: "code x y w h left top advance", in pixels at the sheet's size.
x, y is the glyph's top left on the sheet (y down); left and top are where
that corner sits from the pen position on the baseline (top is up).
"""
import os
import sys
from PIL import Image, ImageDraw, ImageFont

OUT = sys.argv[1]
FONT = sys.argv[2] if len(sys.argv) > 2 else os.path.join(os.path.dirname(os.path.abspath(__file__)), "wbxkomix-medium.ttf")
SIZE = 96          # pixels; the largest text on screen is about 64
PAD = 6            # clear pixels around each glyph, so mipmaps don't bleed
SHEET_W = 1024
LINE = 1.35        # line spacing, in ems (the capitals fill the em)

font = ImageFont.truetype(FONT, SIZE)


def enc(c):
    # A 1999 "symbol" font: its letters sit at U+F020 onward.
    return chr(0xF000 + ord(c))


def has(c):
    from fontTools.ttLib import TTFont
    has.cmap = getattr(has, "cmap", None) or TTFont(FONT)["cmap"].getBestCmap()
    return (0xF000 + ord(c)) in has.cmap


def ink_top(c):
    """How far above the baseline the character's ink reaches."""
    canvas = Image.new("L", (SIZE * 2, SIZE * 2), 0)
    ImageDraw.Draw(canvas).text((0, SIZE * 3 // 2), enc(c), font=font, fill=255, anchor="ls")
    return SIZE * 3 // 2 - canvas.getbbox()[1]


glyphs = []   # (char, image, left, top, advance)
for code in range(32, 127):
    c = chr(code)
    if not has(c):
        continue
    source = c
    raise_by = 0
    if c == "'":
        # The font's apostrophe is a double mark; a comma lifted to the top
        # of the capitals reads as the single one.
        source = ","
        raise_by = ink_top("H") - ink_top(",")
    advance = font.getlength(enc(source))
    if c == " ":
        glyphs.append((c, None, 0, 0, advance))
        continue
    # Drawn on a roomy canvas with the pen at (ox, oy), then cut to the ink.
    ox, oy = SIZE // 2, SIZE * 3 // 2
    canvas = Image.new("L", (SIZE * 2, SIZE * 2), 0)
    ImageDraw.Draw(canvas).text((ox, oy), enc(source), font=font, fill=255, anchor="ls")
    l, t, r, b = canvas.getbbox()
    glyphs.append((c, canvas.crop((l, t, r, b)), l - ox, oy - t + raise_by, advance))

# Shelf packing, tallest first.
order = sorted((g for g in glyphs if g[1] is not None), key=lambda g: -g[1].height)
x = y = shelf = 0
spots = {}
for g in order:
    w, h = g[1].width + 2 * PAD, g[1].height + 2 * PAD
    if x + w > SHEET_W:
        x, y, shelf = 0, y + shelf, 0
    spots[g[0]] = (x + PAD, y + PAD)
    x += w
    shelf = max(shelf, h)
height = 1
while height < y + shelf:
    height *= 2

sheet = Image.new("RGBA", (SHEET_W, height), (255, 255, 255, 0))
for g in order:
    alpha = Image.new("RGBA", g[1].size, (255, 255, 255, 255))
    alpha.putalpha(g[1])
    sheet.paste(alpha, spots[g[0]])
sheet.save(os.path.join(OUT, "comic_font.png"))

ascent, descent = font.getmetrics()
with open(os.path.join(OUT, "comic_font.txt"), "w", newline="\n") as f:
    f.write(f"{SIZE} {ascent} {descent} {round(SIZE * LINE)}\n")
    for c, im, left, top, advance in glyphs:
        sx, sy = spots.get(c, (0, 0))
        w, h = (im.width, im.height) if im is not None else (0, 0)
        f.write(f"{ord(c)} {sx} {sy} {w} {h} {left} {top} {advance:.2f}\n")
print(f"{len(glyphs)} characters, sheet {SHEET_W}x{height}")
