"""Build the multi-resolution app icon for 清盘助手."""
from pathlib import Path
import math

import numpy as np
from PIL import Image, ImageDraw, ImageFilter


ROOT = Path(__file__).resolve().parent.parent
ASSETS = ROOT / "assets"
ASSETS.mkdir(parents=True, exist_ok=True)
S = 1024


def rounded_mask(size, radius):
    mask = Image.new("L", (size, size), 0)
    d = ImageDraw.Draw(mask)
    d.rounded_rectangle((0, 0, size - 1, size - 1), radius=radius, fill=255)
    return mask


def make_icon():
    # Diagonal blue gradient for the tile.
    yy, xx = np.mgrid[0:S, 0:S].astype(np.float32)
    t = np.clip((xx + yy * 0.85) / (S * 1.85), 0.0, 1.0)
    top = np.array([64, 143, 255], dtype=np.float32)
    bottom = np.array([28, 74, 205], dtype=np.float32)
    gradient = top[None, None, :] * (1 - t[..., None]) + bottom[None, None, :] * t[..., None]
    tile = Image.fromarray(np.uint8(np.clip(gradient, 0, 255)), "RGB").convert("RGBA")
    mask = rounded_mask(S, int(S * 0.235))

    # Soft light in the upper-left corner.
    glow = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    gd = ImageDraw.Draw(glow)
    gd.ellipse((-S * 0.25, -S * 0.34, S * 0.72, S * 0.56), fill=(255, 255, 255, 36))
    glow = glow.filter(ImageFilter.GaussianBlur(S * 0.11))
    tile = Image.alpha_composite(tile, glow)

    # Work on a separate transparent layer so all drawing stays antialiased.
    layer = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    d = ImageDraw.Draw(layer)

    cx, cy = S * 0.475, S * 0.455
    outer = S * 0.266
    inner = S * 0.100

    # Shadow under the platter.
    shadow = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    sd = ImageDraw.Draw(shadow)
    sd.ellipse((cx - outer, cy - outer + S * 0.025, cx + outer, cy + outer + S * 0.025),
               fill=(7, 25, 83, 100))
    shadow = shadow.filter(ImageFilter.GaussianBlur(S * 0.035))
    tile = Image.alpha_composite(tile, Image.composite(shadow, Image.new("RGBA", (S, S), (0, 0, 0, 0)), mask))

    # White platter with a subtle blue rim.
    d.ellipse((cx - outer, cy - outer, cx + outer, cy + outer), fill=(245, 250, 255, 255))
    d.ellipse((cx - outer, cy - outer, cx + outer, cy + outer), outline=(204, 224, 255, 255), width=int(S * 0.012))
    ring_outer = outer * 0.78
    d.ellipse((cx - ring_outer, cy - ring_outer, cx + ring_outer, cy + ring_outer),
              outline=(187, 212, 252, 255), width=int(S * 0.015))
    # A short sweeping arc and a little highlight to suggest a disk being cleaned.
    arc_r = outer * 0.58
    d.arc((cx - arc_r, cy - arc_r, cx + arc_r, cy + arc_r), start=208, end=294,
          fill=(74, 125, 236, 255), width=int(S * 0.024))
    d.arc((cx - arc_r, cy - arc_r, cx + arc_r, cy + arc_r), start=28, end=104,
          fill=(130, 171, 248, 255), width=int(S * 0.018))
    # Hub.
    d.ellipse((cx - inner, cy - inner, cx + inner, cy + inner), fill=(36, 99, 235, 255))
    d.ellipse((cx - inner * 0.56, cy - inner * 0.56, cx + inner * 0.56, cy + inner * 0.56),
              fill=(15, 48, 144, 255))
    d.ellipse((cx - inner * 0.20, cy - inner * 0.20, cx + inner * 0.20, cy + inner * 0.20),
              fill=(212, 230, 255, 255))

    # Green verification badge in the lower-right.
    bx, by = S * 0.716, S * 0.712
    br = S * 0.188
    # shadow
    bshadow = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    bd = ImageDraw.Draw(bshadow)
    bd.ellipse((bx - br, by - br + S * 0.018, bx + br, by + br + S * 0.018), fill=(5, 28, 57, 110))
    bshadow = bshadow.filter(ImageFilter.GaussianBlur(S * 0.022))
    tile = Image.alpha_composite(tile, Image.composite(bshadow, Image.new("RGBA", (S, S), (0, 0, 0, 0)), mask))
    d.ellipse((bx - br, by - br, bx + br, by + br), fill=(247, 255, 251, 255))
    br2 = br * 0.84
    d.ellipse((bx - br2, by - br2, bx + br2, by + br2), fill=(17, 163, 114, 255))
    d.ellipse((bx - br2, by - br2, bx + br2, by + br2), outline=(42, 194, 142, 255), width=int(S * 0.014))

    # White tick with round ends and joint.
    p1 = (bx - br2 * 0.46, by - br2 * 0.02)
    p2 = (bx - br2 * 0.10, by + br2 * 0.35)
    p3 = (bx + br2 * 0.50, by - br2 * 0.35)
    width = int(S * 0.056)
    d.line([p1, p2, p3], fill=(255, 255, 255, 255), width=width, joint="curve")
    rr = width / 2
    for p in (p1, p2, p3):
        d.ellipse((p[0] - rr, p[1] - rr, p[0] + rr, p[1] + rr), fill=(255, 255, 255, 255))

    # Small sparkle top-left.
    sx, sy, sr = S * 0.242, S * 0.272, S * 0.066
    spark = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    spd = ImageDraw.Draw(spark)
    spd.polygon(
        [(sx, sy - sr), (sx + sr * 0.26, sy - sr * 0.26), (sx + sr, sy),
         (sx + sr * 0.26, sy + sr * 0.26), (sx, sy + sr), (sx - sr * 0.26, sy + sr * 0.26),
         (sx - sr, sy), (sx - sr * 0.26, sy - sr * 0.26)],
        fill=(255, 255, 255, 235),
    )
    spd.ellipse((S * 0.325, S * 0.205, S * 0.360, S * 0.240), fill=(255, 255, 255, 190))
    spd.ellipse((S * 0.180, S * 0.385, S * 0.207, S * 0.412), fill=(255, 255, 255, 170))
    tile = Image.alpha_composite(tile, spark)

    # Mask every layer to the rounded tile.
    tile = Image.alpha_composite(tile, Image.composite(layer, Image.new("RGBA", (S, S), (0, 0, 0, 0)), mask))
    result = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    result.paste(tile, (0, 0), mask)
    return result


def main():
    icon = make_icon()
    icon.resize((256, 256), Image.Resampling.LANCZOS).save(ASSETS / "app-preview.png")
    sizes = [(256, 256), (128, 128), (64, 64), (48, 48), (32, 32), (24, 24), (16, 16)]
    icon.save(ASSETS / "app.ico", format="ICO", sizes=sizes, bitmap_format="bmp")
    # A PNG-based ico copy for previews is not needed; Pillow writes all frames.
    print("wrote", ASSETS / "app.ico")

    # Contact sheet for quick visual inspection.
    sheet = Image.new("RGBA", (560, 160), (243, 246, 250, 255))
    x = 20
    for s in (128, 64, 48, 32, 24, 16):
        im = icon.resize((s, s), Image.Resampling.LANCZOS)
        sheet.alpha_composite(im, (x, 20 + (128 - s) // 2))
        x += s + 18
    sheet.save(ASSETS / "icon-sizes-preview.png")


if __name__ == "__main__":
    main()
