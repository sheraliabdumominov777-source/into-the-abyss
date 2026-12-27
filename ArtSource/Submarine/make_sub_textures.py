# Generates the tileable PBR textures for the Into The Abyss submarine.
# Run: blender --background --factory-startup --python make_sub_textures.py -- <texture_out_dir>
# Every map is procedural (numpy) so it can be regenerated or tweaked at any time.
# Packing for URP Lit:  *_A albedo (sRGB) | *_N normal (OpenGL, +Y up) | *_M mask: R metallic, G occlusion, B unused, A smoothness
import bpy, sys, os
import numpy as np

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
OUT = argv[0] if argv else os.path.join(os.path.dirname(os.path.abspath(__file__)), "Textures")
os.makedirs(OUT, exist_ok=True)
RNG = np.random.default_rng(7)


# ------------------------------------------------------------------ helpers
def value_noise(n, cells, rng):
    """Tileable smooth value noise, n x n, with `cells` lattice cells per side."""
    g = rng.random((cells, cells))
    x = np.arange(n) * cells / n
    i0 = np.floor(x).astype(int) % cells
    i1 = (i0 + 1) % cells
    f = x - np.floor(x)
    f = f * f * (3 - 2 * f)
    a = g[np.ix_(i0, i0)]; b = g[np.ix_(i0, i1)]
    c = g[np.ix_(i1, i0)]; d = g[np.ix_(i1, i1)]
    fy = f[:, None]; fx = f[None, :]
    return (a * (1 - fx) + b * fx) * (1 - fy) + (c * (1 - fx) + d * fx) * fy


def fbm(n, base, octaves, rng, gain=0.5):
    out = np.zeros((n, n)); amp = 1.0; tot = 0.0; cells = base
    for _ in range(octaves):
        if cells > n:
            break
        out += value_noise(n, cells, rng) * amp
        tot += amp; amp *= gain; cells *= 2
    return out / tot


def blur(a, r):
    """Cheap tileable box blur (3 passes ~ gaussian)."""
    for _ in range(3):
        acc = np.zeros_like(a)
        for k in range(-r, r + 1):
            acc += np.roll(a, k, axis=0)
        a = acc / (2 * r + 1)
        acc = np.zeros_like(a)
        for k in range(-r, r + 1):
            acc += np.roll(a, k, axis=1)
        a = acc / (2 * r + 1)
    return a


def normal_from_height(h, strength):
    dx = (np.roll(h, -1, axis=1) - np.roll(h, 1, axis=1)) * 0.5 * strength
    dy = (np.roll(h, -1, axis=0) - np.roll(h, 1, axis=0)) * 0.5 * strength
    nz = np.ones_like(h)
    l = np.sqrt(dx * dx + dy * dy + nz * nz)
    # image rows go top->bottom when saved, we flip at save time so +Y is up (OpenGL convention)
    return np.stack([(-dx / l) * 0.5 + 0.5, (-dy / l) * 0.5 + 0.5, (nz / l) * 0.5 + 0.5], axis=-1)


def lin2srgb(c):
    c = np.clip(c, 0, 1)
    return np.where(c <= 0.0031308, c * 12.92, 1.055 * np.power(c, 1 / 2.4) - 0.055)


def hexlin(h):
    h = h.lstrip("#")
    c = np.array([int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)])
    return np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)


def save(name, arr):
    """arr: HxWx3 or HxWx4 floats 0..1 (already in the encoding to be stored)."""
    h, w = arr.shape[:2]
    if arr.shape[2] == 3:
        arr = np.concatenate([arr, np.ones((h, w, 1))], axis=2)
    img = bpy.data.images.new(name, w, h, alpha=True, float_buffer=False)
    img.colorspace_settings.name = "Non-Color"
    img.pixels.foreach_set(np.ascontiguousarray(np.flipud(np.clip(arr, 0, 1))).astype(np.float32).ravel())
    img.filepath_raw = os.path.join(OUT, name + ".png")
    img.file_format = "PNG"
    img.save()
    bpy.data.images.remove(img)
    print("saved", name)


def scratches(n, count, rng, length=(20, 120), width=1):
    m = np.zeros((n, n))
    for _ in range(count):
        x, y = rng.random(2) * n
        ang = rng.random() * np.pi
        if rng.random() < 0.6:  # many scratches share a dominant direction (handling wear)
            ang = rng.normal(0.25, 0.25)
        L = rng.uniform(*length)
        t = np.linspace(0, L, int(L * 1.5))
        xs = (x + np.cos(ang) * t + np.sin(t * 0.05) * 3).astype(int) % n
        ys = (y + np.sin(ang) * t).astype(int) % n
        m[ys, xs] = np.maximum(m[ys, xs], rng.uniform(0.4, 1.0))
        if width > 1:
            m[(ys + 1) % n, xs] = np.maximum(m[(ys + 1) % n, xs], 0.5)
    return m


def disk_stamp(canvas, cx, cy, r, value, mode="max"):
    n = canvas.shape[0]
    R = int(np.ceil(r)) + 1
    yy, xx = np.mgrid[-R:R + 1, -R:R + 1]
    d = np.sqrt(xx * xx + yy * yy) / r
    dome = np.clip(1 - d * d, 0, 1) ** 0.5 * value
    ys = (int(cy) + yy) % n; xs = (int(cx) + xx) % n
    if mode == "max":
        canvas[ys, xs] = np.maximum(canvas[ys, xs], dome)
    else:
        canvas[ys, xs] += dome


# ------------------------------------------------------------------ hull paint (exterior), 1 tile = 2 m x 2 m
def hull_paint(n=2048):
    rng = np.random.default_rng(11)
    px_per_m = n / 2.0
    H = np.full((n, n), 0.5)
    seam = np.zeros((n, n))
    # Panel layout: vertical seams every 1.0 m (u), horizontal seams every 0.66 m, rows staggered.
    rows = [0, int(n * 0.33), int(n * 0.66)]
    panel_id = np.zeros((n, n), dtype=int)
    yy, xx = np.mgrid[0:n, 0:n]
    row_idx = np.searchsorted(rows, yy, side="right") - 1
    offs = np.array([0, n // 4, n // 2])
    col = ((xx + offs[row_idx]) % n) // (n // 2)
    panel_id = row_idx * 4 + col
    lvl = rng.uniform(-0.04, 0.04, 16)
    H += lvl[panel_id]
    # seams (grooves)
    sw = 3
    for r in rows:
        for k in range(-sw, sw + 1):
            seam[(r + k) % n, :] = np.maximum(seam[(r + k) % n, :], 1 - abs(k) / (sw + 1))
    for ri, r0 in enumerate(rows):
        r1 = rows[ri + 1] if ri + 1 < len(rows) else n
        for cx in (0, n // 2):
            x = (cx - offs[ri]) % n
            for k in range(-sw, sw + 1):
                seam[r0:r1, (x + k) % n] = np.maximum(seam[r0:r1, (x + k) % n], 1 - abs(k) / (sw + 1))
    H -= seam * 0.25
    # rivets along every seam, 9 cm pitch, 2.2 cm in from the seam on both sides
    riv = np.zeros((n, n))
    pitch = int(0.09 * px_per_m); inset = int(0.022 * px_per_m); rr = 0.0075 * px_per_m
    for r in rows:
        for x in range(0, n, pitch):
            for s in (-1, 1):
                disk_stamp(riv, x, r + s * inset, rr, 1.0)
    for ri, r0 in enumerate(rows):
        r1 = rows[ri + 1] if ri + 1 < len(rows) else n
        for cx in (0, n // 2):
            x = (cx - offs[ri]) % n
            for y in range(r0 + pitch // 2, r1 - pitch // 3, pitch):
                for s in (-1, 1):
                    disk_stamp(riv, x + s * inset, y, rr, 1.0)
    H += riv * 0.18
    # dents & large scale waviness
    big = fbm(n, 4, 4, rng)
    H += (big - 0.5) * 0.06
    dents = np.clip(fbm(n, 16, 3, rng) - 0.62, 0, 1) * 1.2
    H -= blur(dents, 6) * 0.25

    # masks
    grime_cav = blur(seam, 10) + blur(riv, 4) * 0.8
    grime_cav = np.clip(grime_cav / grime_cav.max() * 1.6, 0, 1)
    mott = fbm(n, 8, 6, rng)
    fine = fbm(n, 64, 3, rng)
    rust_n = fbm(n, 6, 6, rng)
    rust = np.clip((rust_n - 0.64) * 5, 0, 1) * np.clip(fine * 1.6, 0, 1)
    rust = np.maximum(rust, np.clip(blur(riv, 3) * 3 * (fine > 0.5), 0, 1) * 0.6)
    rust = np.maximum(rust, np.clip(grime_cav * (rust_n - 0.45) * 4, 0, 1))
    scr = scratches(n, 260, rng, (10, 60)) * 0.55
    chips = np.clip((fbm(n, 32, 4, rng) - 0.70) * 8, 0, 1) * np.clip(grime_cav * 2 + big - 0.3, 0, 1)

    paint = hexlin("#3F4529")
    base = np.ones((n, n, 3)) * paint
    base *= (0.86 + 0.28 * (mott - 0.5))[..., None]
    base *= (1 + 0.08 * ((panel_id % 5) / 5 - 0.4))[..., None]
    base *= (0.93 + 0.14 * fine)[..., None]
    primer = hexlin("#5A5D4C"); metal = hexlin("#8A8B86"); rustc = hexlin("#5C3317"); rustd = hexlin("#3A1E0E")
    dirt = hexlin("#1C1D14")
    c = base
    c = c * (1 - chips[..., None] * 0.8) + primer * chips[..., None] * 0.8
    c = c * (1 - scr[..., None] * 0.6) + (metal * 0.6) * scr[..., None] * 0.6
    rcol = rustc * (1 - rust_n[..., None]) + rustd * rust_n[..., None]
    c = c * (1 - rust[..., None] * 0.85) + rcol * rust[..., None] * 0.85
    c = c * (1 - grime_cav[..., None] * 0.55) + dirt * grime_cav[..., None] * 0.55
    algae = np.clip((fbm(n, 5, 5, rng) - 0.6) * 3, 0, 1) * 0.25
    c = c * (1 - algae[..., None]) + hexlin("#2E3A22") * algae[..., None]
    save("T_Sub_Hull_A", lin2srgb(c))
    save("T_Sub_Hull_N", normal_from_height(H, 22.0))
    metal_m = np.clip(0.05 + scr * 0.75 + chips * 0.2 - rust * 0.05, 0, 1)
    smooth = np.clip(0.38 + 0.12 * (fine - 0.5) - grime_cav * 0.2 - rust * 0.3 + scr * 0.2 - algae * 0.3, 0.02, 0.9)
    ao = np.clip(1 - grime_cav * 0.55 - dents * 0.2, 0, 1)
    save("T_Sub_Hull_M", np.stack([metal_m, ao, np.zeros_like(ao), smooth], axis=-1))


# ------------------------------------------------------------------ dark worn metal (trim, machinery), 1 tile = 1 m
def dark_metal(n=1024):
    rng = np.random.default_rng(21)
    mott = fbm(n, 6, 6, rng); fine = fbm(n, 64, 3, rng)
    brushed = blur(rng.random((n, n)), 0)
    brushed = np.mean([np.roll(brushed, k, axis=1) for k in range(0, 24, 3)], axis=0)
    scr = scratches(n, 700, rng, (10, 80))
    rust_n = fbm(n, 8, 6, rng)
    rust = np.clip((rust_n - 0.62) * 5, 0, 1)
    oil = np.clip((fbm(n, 4, 5, rng) - 0.55) * 3, 0, 1)
    base = hexlin("#2B2D2A") * (0.8 + 0.4 * mott[..., None]) * (0.92 + 0.16 * brushed[..., None])
    c = base * (1 - scr[..., None] * 0.6) + hexlin("#7F817C") * scr[..., None] * 0.6
    c = c * (1 - rust[..., None] * 0.8) + hexlin("#4F2C15") * rust[..., None] * 0.8
    c = c * (1 - oil[..., None] * 0.4) + hexlin("#0E0E0C") * oil[..., None] * 0.4
    H = 0.5 + 0.03 * (brushed - 0.5) + 0.05 * (mott - 0.5) - scr * 0.05 + rust * 0.04 * fine
    save("T_Sub_DarkMetal_A", lin2srgb(c))
    save("T_Sub_DarkMetal_N", normal_from_height(H, 10))
    met = np.clip(0.75 - rust * 0.7 + scr * 0.2, 0, 1)
    sm = np.clip(0.42 + 0.15 * (fine - 0.5) - rust * 0.3 + oil * 0.25 + scr * 0.1, 0.05, 0.9)
    save("T_Sub_DarkMetal_M", np.stack([met, np.clip(1 - rust * 0.2, 0, 1), np.zeros((n, n)), sm], axis=-1))


# ------------------------------------------------------------------ interior wall panels (pale industrial green), 1 tile = 2 m
def interior_wall(n=1024):
    rng = np.random.default_rng(31)
    pm = n / 2.0
    H = np.full((n, n), 0.5); seam = np.zeros((n, n))
    for k in range(-2, 3):
        w = 1 - abs(k) / 3
        for p in (0, n // 2):
            seam[(p + k) % n, :] = np.maximum(seam[(p + k) % n, :], w)
            seam[:, (p + k) % n] = np.maximum(seam[:, (p + k) % n], w)
    H -= seam * 0.3
    riv = np.zeros((n, n)); pitch = int(0.15 * pm); inset = int(0.03 * pm)
    for p in (0, n // 2):
        for t in range(pitch // 2, n, pitch):
            for s in (-1, 1):
                disk_stamp(riv, t, p + s * inset, 0.008 * pm, 1)
                disk_stamp(riv, p + s * inset, t, 0.008 * pm, 1)
    H += riv * 0.15
    mott = fbm(n, 6, 6, rng); fine = fbm(n, 48, 3, rng)
    cav = np.clip(blur(seam, 6) * 1.8 + blur(riv, 3), 0, 1)
    scr = scratches(n, 400, rng, (10, 70))
    drip = np.zeros((n, n))
    for _ in range(40):  # water/rust drips running down from seams
        x = rng.integers(0, n); y0 = rng.choice([0, n // 2]) + rng.integers(-3, 3); L = rng.integers(40, 300)
        w = rng.integers(1, 4)
        for k in range(w):
            ys = (y0 + np.arange(L)) % n
            drip[ys, (x + k) % n] = np.maximum(drip[ys, (x + k) % n], np.linspace(0.9, 0, L))
    drip = blur(drip, 1)
    base = hexlin("#7E8A78") * (0.85 + 0.3 * (mott[..., None] - 0.5)) * (0.95 + 0.1 * fine[..., None])
    c = base * (1 - scr[..., None] * 0.5) + hexlin("#B0B3AA") * scr[..., None] * 0.5
    c = c * (1 - cav[..., None] * 0.5) + hexlin("#2C2F26") * cav[..., None] * 0.5
    c = c * (1 - drip[..., None] * 0.55) + hexlin("#4A3520") * drip[..., None] * 0.55
    save("T_Sub_Interior_A", lin2srgb(c))
    save("T_Sub_Interior_N", normal_from_height(H, 14))
    sm = np.clip(0.45 + 0.1 * (fine - 0.5) - cav * 0.25 - drip * 0.2, 0.05, 0.9)
    save("T_Sub_Interior_M", np.stack([np.clip(0.05 + scr * 0.6, 0, 1), 1 - cav * 0.5, np.zeros((n, n)), sm], axis=-1))


# ------------------------------------------------------------------ diamond tread plate floor, 1 tile = 1 m
def tread_plate(n=1024):
    rng = np.random.default_rng(41)
    yy, xx = np.mgrid[0:n, 0:n] / n
    k = 12  # lozenges per metre
    H = np.full((n, n), 0.5)
    for ang, off in ((np.pi / 4, 0.0), (-np.pi / 4, 0.5)):
        u = (xx * np.cos(ang) - yy * np.sin(ang)) * k * np.sqrt(2)
        v = (xx * np.sin(ang) + yy * np.cos(ang)) * k * np.sqrt(2)
        # checker selection so the two orientations alternate
        cu = np.floor(xx * k * 2); cv = np.floor(yy * k * 2)
        sel = ((cu + cv) % 2) == (0 if off == 0 else 1)
        lu = (u - np.floor(u)) - 0.5; lv = (v - np.floor(v)) - 0.5
        d = (lu / 0.45) ** 2 + (lv / 0.12) ** 2
        bump = np.clip(1 - d, 0, 1) ** 0.5
        cx = (xx * k * 2 - np.floor(xx * k * 2)) - 0.5; cy = (yy * k * 2 - np.floor(yy * k * 2)) - 0.5
        lu2 = (cx * np.cos(ang) - cy * np.sin(ang)); lv2 = (cx * np.sin(ang) + cy * np.cos(ang))
        d2 = (lu2 / 0.42) ** 2 + (lv2 / 0.12) ** 2
        bump2 = np.clip(1 - d2, 0, 1) ** 0.5
        H += np.where(sel, bump2, 0) * 0.35
    mott = fbm(n, 8, 6, rng); fine = fbm(n, 64, 3, rng)
    wear = np.clip(H - 0.6, 0, 1) * 3  # polished tops of the bumps
    dirt = np.clip(0.75 - H, 0, 1) * 2 * (0.6 + mott)
    rust = np.clip((fbm(n, 6, 6, rng) - 0.6) * 5, 0, 1)
    base = hexlin("#4A4C48") * (0.8 + 0.4 * mott[..., None])
    c = base * (1 - wear[..., None] * 0.6) + hexlin("#9A9C96") * wear[..., None] * 0.6
    c = c * (1 - np.clip(dirt, 0, 1)[..., None] * 0.6) + hexlin("#1D1C18") * np.clip(dirt, 0, 1)[..., None] * 0.6
    c = c * (1 - rust[..., None] * 0.7) + hexlin("#4C2A14") * rust[..., None] * 0.7
    save("T_Sub_Floor_A", lin2srgb(c))
    save("T_Sub_Floor_N", normal_from_height(H + fine * 0.02, 18))
    sm = np.clip(0.35 + wear * 0.35 - np.clip(dirt, 0, 1) * 0.2 - rust * 0.25, 0.05, 0.9)
    save("T_Sub_Floor_M", np.stack([np.clip(0.85 - rust * 0.7 - np.clip(dirt, 0, 1) * 0.3, 0, 1),
                                    np.clip(1 - np.clip(dirt, 0, 1) * 0.4, 0, 1), np.zeros((n, n)), sm], axis=-1))


# ------------------------------------------------------------------ fabric (mattresses, seats), 1 tile = 0.5 m
def fabric(n=512):
    rng = np.random.default_rng(51)
    yy, xx = np.mgrid[0:n, 0:n]
    weave = (np.sin(xx / n * np.pi * 2 * 64) * np.sin(yy / n * np.pi * 2 * 64)) * 0.5 + 0.5
    mott = fbm(n, 4, 5, rng)
    stain = np.clip((fbm(n, 6, 5, rng) - 0.6) * 3, 0, 1)
    c = hexlin("#3E4636") * (0.8 + 0.4 * mott[..., None]) * (0.85 + 0.15 * weave[..., None])
    c = c * (1 - stain[..., None] * 0.4) + hexlin("#2E2A1E") * stain[..., None] * 0.4
    save("T_Sub_Fabric_A", lin2srgb(c))
    save("T_Sub_Fabric_N", normal_from_height(weave * 0.3 + mott * 0.2, 4))


# ------------------------------------------------------------------ rubber / cables, 1 tile = 0.5 m
def rubber(n=512):
    rng = np.random.default_rng(61)
    mott = fbm(n, 8, 6, rng); scr = scratches(n, 150, rng, (5, 40))
    c = hexlin("#151513") * (0.8 + 0.4 * mott[..., None])
    c = c * (1 - scr[..., None] * 0.4) + hexlin("#3A3A36") * scr[..., None] * 0.4
    save("T_Sub_Rubber_A", lin2srgb(c))
    save("T_Sub_Rubber_N", normal_from_height(mott * 0.3 + fbm(n, 64, 2, rng) * 0.2, 6))


# ------------------------------------------------------------------ crates (painted, stencil band), 1 tile = 1 m
def crate(n=1024):
    rng = np.random.default_rng(71)
    yy, xx = np.mgrid[0:n, 0:n] / n
    mott = fbm(n, 6, 6, rng); fine = fbm(n, 64, 3, rng)
    planks = np.abs(((yy * 6) % 1) - 0.5) > 0.47
    grain = value_noise(n, 8, rng)
    grain = np.sin((yy * 60 + grain * 6) * np.pi) * 0.5 + 0.5
    scr = scratches(n, 400, rng, (10, 60))
    c = hexlin("#3B4127") * (0.8 + 0.4 * mott[..., None]) * (0.9 + 0.12 * grain[..., None])
    c = np.where(planks[..., None], c * 0.35, c)
    c = c * (1 - scr[..., None] * 0.5) + hexlin("#6E5A3A") * scr[..., None] * 0.5
    # yellow stencil stripe band
    band = (np.abs(yy - 0.5) < 0.035) & (np.abs(xx - 0.5) < 0.38)
    c = np.where(band[..., None], c * 0.2 + hexlin("#9C7E1E") * 0.8 * (0.7 + 0.3 * fine[..., None]), c)
    H = 0.5 - planks * 0.3 + grain * 0.05 - scr * 0.05
    save("T_Sub_Crate_A", lin2srgb(c))
    save("T_Sub_Crate_N", normal_from_height(H, 8))


# ------------------------------------------------------------------ hazard stripes (yellow/black), 1 tile = 0.5 m
def hazard(n=512):
    rng = np.random.default_rng(81)
    yy, xx = np.mgrid[0:n, 0:n] / n
    s = ((xx + yy) * 4) % 1 < 0.5
    mott = fbm(n, 6, 5, rng); scr = scratches(n, 300, rng, (5, 50))
    c = np.where(s[..., None], hexlin("#C9A018"), hexlin("#141412")) * (0.8 + 0.3 * mott[..., None])
    c = c * (1 - scr[..., None] * 0.6) + hexlin("#6A6A66") * scr[..., None] * 0.6
    save("T_Sub_Hazard_A", lin2srgb(c))


hull_paint(); dark_metal(); interior_wall(); tread_plate(); fabric(); rubber(); crate(); hazard()
print("TEXTURES DONE ->", OUT)
