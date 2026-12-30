from pathlib import Path
from PIL import Image, ImageDraw, ImageFilter

OUT_DIR = Path(__file__).resolve().parent
BASE = 1024
SS = 4


def s(v):
    return int(round(v * SS))


def make_icon():
    size = BASE * SS
    bg = Image.new("RGBA", (size, size), (0, 0, 0, 0))

    # Vertical deep-navy gradient inside a rounded square.
    grad = Image.new("RGBA", (size, size), (0, 0, 0, 255))
    gd = ImageDraw.Draw(grad)
    top = (40, 52, 78)
    bottom = (14, 20, 32)
    for y in range(size):
        t = y / max(1, size - 1)
        c = (
            int(round(top[0] + (bottom[0] - top[0]) * t)),
            int(round(top[1] + (bottom[1] - top[1]) * t)),
            int(round(top[2] + (bottom[2] - top[2]) * t)),
            255,
        )
        gd.line([(0, y), (size, y)], fill=c)

    mask = Image.new("L", (size, size), 0)
    md = ImageDraw.Draw(mask)
    md.rounded_rectangle([s(40), s(40), s(984), s(984)], radius=s(224), fill=255)
    bg.paste(grad, (0, 0), mask)

    # Thin inner rim for crispness on both light and dark taskbars.
    rim = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    rd = ImageDraw.Draw(rim)
    rd.rounded_rectangle(
        [s(44), s(44), s(980), s(980)],
        radius=s(220),
        outline=(255, 255, 255, 26),
        width=s(5),
    )
    bg = Image.alpha_composite(bg, rim)

    def rounded_line(layer, pts, fill, width):
        d = ImageDraw.Draw(layer, "RGBA")
        xy = [(s(x), s(y)) for x, y in pts]
        d.line(xy, fill=fill, width=s(width), joint="curve")
        r = width / 2.0
        for x, y in pts:
            d.ellipse([s(x - r), s(y - r), s(x + r), s(y + r)], fill=fill)

    # Soft accent glow behind the pulse line.
    glow = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    pulse_pts = [(150, 710), (340, 610), (470, 680), (640, 410), (870, 320)]
    rounded_line(glow, pulse_pts, (62, 99, 221, 95), 82)
    glow = glow.filter(ImageFilter.GaussianBlur(s(18)))
    glow = Image.composite(glow, Image.new("RGBA", (size, size), (0, 0, 0, 0)), mask)
    bg = Image.alpha_composite(bg, glow)

    # Two white candlesticks: ascending silhouette.
    candles = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    cd = ImageDraw.Draw(candles, "RGBA")
    white = (244, 247, 252, 255)

    def candle(cx, wick_top, wick_bottom, body_top, body_bottom, body_w=132):
        cd.rounded_rectangle(
            [s(cx - 16), s(wick_top), s(cx + 16), s(wick_bottom)],
            radius=s(16),
            fill=white,
        )
        cd.rounded_rectangle(
            [s(cx - body_w / 2), s(body_top), s(cx + body_w / 2), s(body_bottom)],
            radius=s(28),
            fill=white,
        )

    candle(352, 365, 800, 500, 690)
    candle(590, 240, 620, 365, 565)
    bg = Image.alpha_composite(bg, candles)

    # Dark under-stroke + bright accent pulse on top of the candles.
    under = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    rounded_line(under, pulse_pts, (18, 25, 40, 235), 64)
    bg = Image.alpha_composite(bg, under)

    pulse = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    rounded_line(pulse, pulse_pts, (96, 128, 255, 255), 40)
    bg = Image.alpha_composite(bg, pulse)

    # Live status dot at top-right.
    dot = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    dd = ImageDraw.Draw(dot, "RGBA")
    cx, cy = 838, 212
    dd.ellipse([s(cx - 92), s(cy - 92), s(cx + 92), s(cy + 92)], fill=(52, 196, 139, 42))
    dd.ellipse([s(cx - 54), s(cy - 54), s(cx + 54), s(cy + 54)], fill=(52, 196, 139, 255))
    bg = Image.alpha_composite(bg, dot)

    # Crop to rounded-square alpha and downsample.
    final = bg.resize((BASE, BASE), Image.Resampling.LANCZOS)
    alpha = Image.new("L", (BASE, BASE), 0)
    ad = ImageDraw.Draw(alpha)
    ad.rounded_rectangle([40, 40, 984, 984], radius=224, fill=255)
    final.putalpha(alpha)
    return final


def make_preview(master, out_path):
    w, h = 1280, 560
    sheet = Image.new("RGBA", (w, h), (248, 248, 246, 255))
    draw = ImageDraw.Draw(sheet)
    draw.rectangle([w // 2, 0, w, h], fill=(11, 11, 13, 255))

    sizes = [64, 32, 24, 16]
    for panel in range(2):
        x0 = panel * (w // 2)
        big = master.resize((272, 272), Image.Resampling.LANCZOS)
        sheet.alpha_composite(big, (x0 + (w // 2 - 272) // 2, 48))
        x = x0 + 72
        y = 392
        for sz in sizes:
            im = master.resize((sz, sz), Image.Resampling.LANCZOS)
            sheet.alpha_composite(im, (x, y + (64 - sz) // 2))
            x += sz + 36
    sheet.convert("RGB").save(out_path, quality=95)


if __name__ == "__main__":
    icon = make_icon()
    icon.save(OUT_DIR / "app_icon_1024.png")
    icon.resize((512, 512), Image.Resampling.LANCZOS).save(OUT_DIR / "app_icon.png")
    icon.save(
        OUT_DIR / "app_icon.ico",
        format="ICO",
        sizes=[(16, 16), (20, 20), (24, 24), (32, 32), (40, 40), (48, 48), (64, 64), (128, 128), (256, 256)],
    )
    make_preview(icon, OUT_DIR / "icon_preview.png")
    print("icon assets written to", OUT_DIR)
