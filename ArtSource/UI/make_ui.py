"""Menu art for Into The Abyss: riveted metal plate buttons, panels, icons, the title.
Run with plain Python 3 + Pillow:  python ArtSource/UI/make_ui.py
Writes PNGs into Assets/Resources/UI (loaded at runtime by UIKit).
Text is drawn into the images with the Windows Bahnschrift font (only the pixels end up in the game).
"""
import math, os, random
from PIL import Image, ImageDraw, ImageFilter, ImageFont, ImageChops

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.normpath(os.path.join(HERE, "..", "..", "Assets", "Resources", "UI"))
os.makedirs(OUT, exist_ok=True)
FONT = "C:/Windows/Fonts/bahnschrift.ttf"
S = 2  # supersampling


def font(size, style="Bold Condensed"):
    f = ImageFont.truetype(FONT, size)
    try:
        f.set_variation_by_name(style)
    except Exception:
        pass
    return f


def noise(w, h, scale, seed):
    """Smooth value noise in 0..255 (blurred random grid, upscaled)."""
    rnd = random.Random(seed)
    gw, gh = max(2, w // scale), max(2, h // scale)
    g = Image.new("L", (gw, gh))
    g.putdata([rnd.randint(0, 255) for _ in range(gw * gh)])
    return g.resize((w, h), Image.BICUBIC).filter(ImageFilter.GaussianBlur(scale / 3))


def rounded(w, h, r):
    m = Image.new("L", (w, h), 0)
    ImageDraw.Draw(m).rounded_rectangle([0, 0, w - 1, h - 1], r, fill=255)
    return m


def plate(w, h, base, seed, rust=0.55, rivets=True, radius=10):
    """A worn steel plate: bevel, speckle, rust creeping in from the edges, four rivets."""
    W, H = w * S, h * S
    rad = radius * S
    img = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    mask = rounded(W, H, rad)

    # base colour with a soft vertical gradient and mottling
    body = Image.new("RGB", (W, H), base)
    grad = Image.linear_gradient("L").resize((W, H)).point(lambda v: 255 - v)
    lighter = Image.new("RGB", (W, H), tuple(min(255, int(c * 1.18 + 10)) for c in base))
    darker = Image.new("RGB", (W, H), tuple(int(c * 0.78) for c in base))
    body = Image.composite(lighter, darker, grad)
    mott = noise(W, H, 18 * S, seed)
    body = Image.composite(body, Image.new("RGB", (W, H), tuple(int(c * 0.9) for c in base)), mott.point(lambda v: 150 + v // 3))
    speck = noise(W, H, 2 * S, seed + 7).point(lambda v: 255 if v > 205 else 0)
    body = Image.composite(Image.new("RGB", (W, H), tuple(int(c * 0.72) for c in base)), body, speck.filter(ImageFilter.GaussianBlur(0.6)))

    # rust: a band along the edges, broken up by noise, plus a few drips
    edge = Image.new("L", (W, H), 0)
    d = ImageDraw.Draw(edge)
    band = int(min(W, H) * 0.09)
    d.rounded_rectangle([0, 0, W - 1, H - 1], rad, fill=255)
    d.rounded_rectangle([band, band, W - 1 - band, H - 1 - band], max(1, rad - band // 2), fill=0)
    edge = edge.filter(ImageFilter.GaussianBlur(band * 0.6))
    rn = noise(W, H, 6 * S, seed + 3)
    rust_m = ImageChops.multiply(edge, rn).point(lambda v: 255 if v > int(175 - rust * 90) else 0).filter(ImageFilter.GaussianBlur(1.2 * S))
    rnd = random.Random(seed + 11)
    dd = ImageDraw.Draw(rust_m)
    for _ in range(int(6 * rust)):
        x = rnd.randint(band, W - band)
        y0 = rnd.choice([0, H - 1])
        ln = rnd.randint(int(H * 0.08), int(H * 0.25))
        wdt = rnd.randint(2 * S, 5 * S)
        if y0 == 0:
            dd.polygon([(x - wdt, 0), (x + wdt, 0), (x, ln)], fill=255)
        else:
            dd.polygon([(x - wdt, H), (x + wdt, H), (x, H - ln)], fill=255)
    rust_col = Image.composite(Image.new("RGB", (W, H), (139, 72, 38)), Image.new("RGB", (W, H), (96, 48, 28)), noise(W, H, 3 * S, seed + 5))
    body = Image.composite(rust_col, body, rust_m.point(lambda v: int(v * 0.85)))

    img.paste(body, (0, 0), mask)

    # bevel: light top-left inner line, dark bottom-right, dark outline
    ov = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    o = ImageDraw.Draw(ov)
    o.rounded_rectangle([0, 0, W - 1, H - 1], rad, outline=(25, 28, 32, 255), width=3 * S)
    o.rounded_rectangle([3 * S, 3 * S, W - 1 - 3 * S, H - 1 - 3 * S], max(1, rad - 3 * S), outline=(255, 255, 255, 70), width=2 * S)
    hi = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    ImageDraw.Draw(hi).rounded_rectangle([5 * S, H - 9 * S, W - 1 - 5 * S, H - 1 - 4 * S], 4 * S, fill=(0, 0, 0, 70))
    ov = Image.alpha_composite(ov, hi.filter(ImageFilter.GaussianBlur(2 * S)))
    img = Image.alpha_composite(img, ov)

    if rivets:
        rr = 3.2 * S
        for (cx, cy) in [(12 * S, 12 * S), (W - 12 * S, 12 * S), (12 * S, H - 12 * S), (W - 12 * S, H - 12 * S)]:
            r2 = Image.new("RGBA", (W, H), (0, 0, 0, 0))
            q = ImageDraw.Draw(r2)
            q.ellipse([cx - rr - S, cy - rr - S + S, cx + rr + S, cy + rr + S + S], fill=(0, 0, 0, 110))
            q.ellipse([cx - rr, cy - rr, cx + rr, cy + rr], fill=(60, 62, 66, 255))
            q.ellipse([cx - rr * 0.55, cy - rr * 0.65, cx + rr * 0.2, cy - rr * 0.05], fill=(170, 172, 176, 200))
            img = Image.alpha_composite(img, r2)

    # cut back to the rounded shape (anti-aliased)
    a = ImageChops.multiply(img.getchannel("A"), mask)
    img.putalpha(a)
    return img.resize((w, h), Image.LANCZOS)


# ------------------------------------------------------------------ icons (drawn big, white, then shrunk)
def icon(kind, size=96):
    N = size * 4
    im = Image.new("L", (N, N), 0)
    d = ImageDraw.Draw(im)
    c = N / 2
    if kind == "play":
        d.polygon([(N * 0.24, N * 0.14), (N * 0.24, N * 0.86), (N * 0.84, N * 0.5)], fill=255)
    elif kind == "people":
        def person(x, y, s):
            d.ellipse([x - 0.13 * s, y - 0.36 * s, x + 0.13 * s, y - 0.10 * s], fill=255)
            d.chord([x - 0.25 * s, y - 0.02 * s, x + 0.25 * s, y + 0.5 * s], 180, 360, fill=255)
        person(N * 0.25, N * 0.52, N * 0.8)
        person(N * 0.75, N * 0.52, N * 0.8)
        # middle one in front, with a gap around it
        d.ellipse([c - 0.15 * N, N * 0.13, c + 0.15 * N, N * 0.43], fill=0)
        d.chord([c - 0.31 * N, N * 0.44, c + 0.31 * N, N * 1.04], 180, 360, fill=0)
        d.ellipse([c - 0.12 * N, N * 0.16, c + 0.12 * N, N * 0.40], fill=255)
        d.chord([c - 0.27 * N, N * 0.48, c + 0.27 * N, N * 1.0], 180, 360, fill=255)
    elif kind == "gear":
        teeth = 8
        pts = []
        for i in range(teeth * 4):
            a = i / (teeth * 4) * math.tau
            r = 0.44 if (i % 4) in (1, 2) else 0.34
            pts.append((c + math.cos(a) * r * N, c + math.sin(a) * r * N))
        d.polygon(pts, fill=255)
        d.ellipse([c - 0.15 * N, c - 0.15 * N, c + 0.15 * N, c + 0.15 * N], fill=0)
    elif kind == "book":
        d.polygon([(N * 0.06, N * 0.22), (N * 0.47, N * 0.28), (N * 0.47, N * 0.86), (N * 0.06, N * 0.80)], fill=255)
        d.polygon([(N * 0.94, N * 0.22), (N * 0.53, N * 0.28), (N * 0.53, N * 0.86), (N * 0.94, N * 0.80)], fill=255)
        for k in range(3):
            y = N * (0.42 + k * 0.12)
            d.line([(N * 0.13, y - N * 0.01), (N * 0.40, y + N * 0.03)], fill=0, width=int(N * 0.03))
            d.line([(N * 0.60, y + N * 0.03), (N * 0.87, y - N * 0.01)], fill=0, width=int(N * 0.03))
    elif kind == "power":
        w = int(N * 0.11)
        d.arc([N * 0.16, N * 0.18, N * 0.84, N * 0.86], -60, 240, fill=255, width=w)
        d.rounded_rectangle([c - w / 2, N * 0.08, c + w / 2, N * 0.52], w / 2, fill=255)
    elif kind == "back":
        d.polygon([(N * 0.12, c), (N * 0.5, N * 0.16), (N * 0.5, N * 0.38), (N * 0.88, N * 0.38), (N * 0.88, N * 0.62), (N * 0.5, N * 0.62), (N * 0.5, N * 0.84)], fill=255)
    elif kind == "host":
        # a submarine-ish antenna: signal arcs
        w = int(N * 0.08)
        d.ellipse([c - 0.09 * N, N * 0.62, c + 0.09 * N, N * 0.80], fill=255)
        for k, r in enumerate([0.22, 0.36]):
            d.arc([c - r * N, N * 0.71 - r * N, c + r * N, N * 0.71 + r * N], 220, 320, fill=255, width=w)
    elif kind == "join":
        d.polygon([(N * 0.10, N * 0.40), (N * 0.55, N * 0.40), (N * 0.55, N * 0.20), (N * 0.90, c), (N * 0.55, N * 0.80), (N * 0.55, N * 0.60), (N * 0.10, N * 0.60)], fill=255)
    elif kind == "check":
        d.line([(N * 0.16, N * 0.52), (N * 0.40, N * 0.76), (N * 0.86, N * 0.24)], fill=255, width=int(N * 0.14), joint="curve")
    elif kind == "search":
        w = int(N * 0.1)
        d.ellipse([N * 0.12, N * 0.12, N * 0.66, N * 0.66], outline=255, width=w)
        d.line([(N * 0.58, N * 0.58), (N * 0.88, N * 0.88)], fill=255, width=int(N * 0.13))
    im = im.resize((size, size), Image.LANCZOS)
    out = Image.new("RGBA", (size, size), (255, 255, 255, 0))
    out.putalpha(im)
    return out


def emblem(w=200, h=72):
    """The little fish-shaped submarine under the title."""
    N = 4
    W, H = w * N, h * N
    m = Image.new("L", (W, H), 0)
    d = ImageDraw.Draw(m)
    # body
    d.ellipse([W * 0.14, H * 0.34, W * 0.86, H * 0.86], fill=255)
    # tail fin
    d.polygon([(W * 0.20, H * 0.60), (W * 0.02, H * 0.30), (W * 0.06, H * 0.60), (W * 0.02, H * 0.92)], fill=255)
    # conning tower + periscope
    d.rounded_rectangle([W * 0.45, H * 0.16, W * 0.62, H * 0.44], 10 * N, fill=255)
    d.rectangle([W * 0.55, H * 0.02, W * 0.58, H * 0.2], fill=255)
    d.rectangle([W * 0.55, H * 0.02, W * 0.64, H * 0.07], fill=255)
    # nose
    d.ellipse([W * 0.76, H * 0.48, W * 0.96, H * 0.74], fill=255)
    # portholes + fins (cut out)
    for x in (0.38, 0.52, 0.66):
        d.ellipse([W * x - H * 0.05, H * 0.55, W * x + H * 0.05, H * 0.65], fill=0)
    d.polygon([(W * 0.40, H * 0.84), (W * 0.52, H * 0.84), (W * 0.44, H * 1.0)], fill=255)
    m = m.resize((w, h), Image.LANCZOS)
    out = Image.new("RGBA", (w, h), (150, 160, 166, 0))
    out.putalpha(m)
    return out


def metal_text(text, size, fill_top, fill_bottom, outline=(20, 30, 36), stroke=3, tracking=0):
    f = font(size)
    # measure with tracking
    widths = [f.getbbox(ch)[2] - f.getbbox(ch)[0] if ch != " " else size * 0.28 for ch in text]
    asc, desc = f.getmetrics()
    W = int(sum(widths) + tracking * (len(text) - 1) + stroke * 4 + 8)
    H = int(asc + desc + stroke * 4 + 8)
    m = Image.new("L", (W, H), 0)
    o = Image.new("L", (W, H), 0)
    d = ImageDraw.Draw(m); od = ImageDraw.Draw(o)
    x = stroke * 2 + 4
    for ch, wch in zip(text, widths):
        if ch != " ":
            bx = f.getbbox(ch)[0]
            d.text((x - bx, stroke * 2 + 2), ch, font=f, fill=255)
            od.text((x - bx, stroke * 2 + 2), ch, font=f, fill=255, stroke_width=stroke, stroke_fill=255)
        x += wch + tracking
    grad = Image.linear_gradient("L").resize((W, H))
    col = Image.composite(Image.new("RGB", (W, H), fill_bottom), Image.new("RGB", (W, H), fill_top), grad)
    img = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    img.paste(Image.new("RGB", (W, H), outline), (0, 0), o)
    img.paste(col, (0, 0), m)
    return img.crop(img.getbbox())


def title():
    top = metal_text("INTO THE", 46, (178, 186, 190), (150, 158, 162), stroke=2, tracking=9)
    big = metal_text("ABYSS", 150, (196, 204, 208), (128, 138, 144), stroke=5, tracking=6)
    emb = emblem(150, 54)
    W = max(big.width, top.width + 260) + 20
    H = top.height + big.height + emb.height + 30
    img = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    cy = top.height // 2 + 2
    tx = (W - top.width) // 2
    img.alpha_composite(top, (tx, 0))
    line_col = (150, 158, 162, 255)
    d.line([(10, cy), (tx - 22, cy)], fill=line_col, width=4)
    d.line([(tx + top.width + 22, cy), (W - 10, cy)], fill=line_col, width=4)
    img.alpha_composite(big, ((W - big.width) // 2, top.height + 4))
    em = Image.new("RGBA", emb.size, (148, 158, 164, 255)); em.putalpha(emb.getchannel("A"))
    img.alpha_composite(em, ((W - emb.width) // 2, top.height + big.height + 18))
    # soft dark glow behind for readability
    shadow = Image.new("RGBA", (W + 60, H + 60), (0, 0, 0, 0))
    a = Image.new("L", (W + 60, H + 60), 0); a.paste(img.getchannel("A"), (30, 30))
    shadow.putalpha(a.filter(ImageFilter.GaussianBlur(14)).point(lambda v: int(v * 0.55)))
    shadow.alpha_composite(img, (30, 30))
    return shadow


def menu_button(label, kind, yellow, w=560, h=108):
    base = (236, 170, 38) if yellow else (124, 128, 126)
    img = plate(w, h, base, seed=hash(label) % 1000 + (7 if yellow else 0), rust=0.35 if yellow else 0.55)
    ink = (26, 26, 24, 255) if yellow else (34, 38, 40, 255)
    ic = icon(kind, 60)
    tint = Image.new("RGBA", ic.size, ink); tint.putalpha(ic.getchannel("A"))
    img.alpha_composite(tint, (52, (h - 60) // 2))
    t = metal_text(label, 52, ink[:3], ink[:3], outline=ink[:3], stroke=0, tracking=2)
    img.alpha_composite(t, (150, (h - t.height) // 2 + 1))
    return img


def vignette(w=512, h=288):
    img = Image.new("L", (w, h), 0)
    px = img.load()
    for y in range(h):
        for x in range(w):
            dx = (x / w - 0.5) * 2; dy = (y / h - 0.5) * 2
            r = math.sqrt(dx * dx * 0.8 + dy * dy)
            px[x, y] = int(255 * min(1, max(0, (r - 0.55) / 0.75)) ** 1.6)
    out = Image.new("RGBA", (w, h), (2, 10, 16, 0)); out.putalpha(img)
    return out


def left_shade(w=256, h=16):
    """Darkens the left side behind the buttons, like the reference."""
    img = Image.new("L", (w, h), 0)
    px = img.load()
    for x in range(w):
        v = int(200 * (1 - x / w) ** 1.5)
        for y in range(h): px[x, y] = v
    out = Image.new("RGBA", (w, h), (3, 16, 24, 0)); out.putalpha(img)
    return out


def ray(w=128, h=512):
    img = Image.new("L", (w, h), 0)
    px = img.load()
    for y in range(h):
        fall = (1 - y / h) ** 1.4
        for x in range(w):
            dx = abs(x / w - 0.5) * 2
            px[x, y] = int(255 * max(0, 1 - dx) ** 2 * fall)
    out = Image.new("RGBA", (w, h), (170, 235, 255, 0)); out.putalpha(img)
    return out


def bubble(n=64):
    N = n * 4
    m = Image.new("L", (N, N), 0)
    d = ImageDraw.Draw(m)
    d.ellipse([4, 4, N - 5, N - 5], outline=200, width=N // 14)
    d.ellipse([N * 0.25, N * 0.2, N * 0.42, N * 0.36], fill=230)
    m = m.resize((n, n), Image.LANCZOS)
    out = Image.new("RGBA", (n, n), (190, 240, 255, 0)); out.putalpha(m)
    return out


def save(img, name):
    p = os.path.join(OUT, name + ".png")
    img.save(p)
    print("wrote", os.path.relpath(p, os.path.join(HERE, "..", "..")), img.size)


if __name__ == "__main__":
    save(title(), "title")
    for label, kind in [("PLAY", "play"), ("MULTIPLAYER", "people"), ("SETTINGS", "gear"), ("CREDITS", "book"), ("QUIT", "power")]:
        save(menu_button(label, kind, False), f"btn_{kind}_grey")
        save(menu_button(label, kind, True), f"btn_{kind}_yellow")
    save(plate(256, 96, (124, 128, 126), 41, rust=0.55), "plate_grey")
    save(plate(256, 96, (236, 170, 38), 42, rust=0.45), "plate_yellow")
    save(plate(256, 96, (70, 74, 74), 43, rust=0.4), "plate_dark")
    save(plate(320, 320, (34, 46, 52), 44, rust=0.2, radius=14), "panel")
    save(plate(128, 64, (26, 32, 36), 45, rust=0.15, rivets=False, radius=8), "field")
    for k in ["play", "people", "gear", "book", "power", "back", "host", "join", "check", "search"]:
        save(icon(k, 96), "icon_" + k)
    save(emblem(), "emblem")
    save(vignette(), "vignette")
    save(left_shade(), "left_shade")
    save(ray(), "ray")
    save(bubble(), "bubble")
