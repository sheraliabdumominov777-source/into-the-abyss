# Generates the damage / particle / seabed textures used by the submarine gameplay systems.
# Run: blender --background --factory-startup --python make_fx_textures.py -- <texture_out_dir>
# Reuses the noise helpers of make_sub_textures.py (only its helper section is executed).
import bpy, sys, os
import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
src = open(os.path.join(HERE, "make_sub_textures.py"), encoding="utf-8").read()
exec(src.split("# ------------------------------------------------------------------ hull paint")[0])


def radial(n):
    yy, xx = np.mgrid[0:n, 0:n]
    c = (n - 1) / 2
    return np.sqrt((xx - c) ** 2 + (yy - c) ** 2) / c


# ------------------------------------------------------------------ particles (white, alpha shaped; tinted in Unity)
def fx_soft(n=128):
    d = radial(n)
    a = np.clip(1 - d, 0, 1) ** 1.8
    save("T_FX_Soft", np.dstack([np.ones((n, n, 3)), a]))


def fx_smoke(n=256):
    rng = np.random.default_rng(5)
    d = radial(n)
    noise = fbm(n, 4, 5, rng)
    a = np.clip(1 - d * (0.8 + noise * 0.5), 0, 1) ** 1.5 * (0.55 + 0.45 * noise)
    save("T_FX_Smoke", np.dstack([np.ones((n, n, 3)) * (0.75 + 0.25 * noise[..., None]), a]))


def fx_spark(n=64):
    yy, xx = np.mgrid[0:n, 0:n] / (n - 1) * 2 - 1
    a = np.clip(1 - np.abs(xx) * 4, 0, 1) ** 2 * np.clip(1 - np.abs(yy), 0, 1) ** 0.8
    save("T_FX_Spark", np.dstack([np.ones((n, n, 3)), a]))


def fx_bubble(n=64):
    d = radial(n)
    ring = np.exp(-((d - 0.82) / 0.09) ** 2)
    fill = np.clip(1 - d, 0, 1) * 0.18
    hi = np.exp(-(((np.mgrid[0:n, 0:n][1] - n * 0.35) ** 2 + (np.mgrid[0:n, 0:n][0] - n * 0.65) ** 2) / (n * 0.08) ** 2)) * 0.9
    a = np.clip(ring + fill + hi, 0, 1) * (d < 1)
    save("T_FX_Bubble", np.dstack([np.ones((n, n, 3)), a]))


# ------------------------------------------------------------------ hull breach decal (torn metal, cracks, scorch)
def crack(n=512):
    rng = np.random.default_rng(31)
    d = radial(n)
    yy, xx = np.mgrid[0:n, 0:n]
    ang = np.arctan2(yy - n / 2, xx - n / 2)
    # jagged hole: radius modulated by angle noise
    wob = sum(np.sin(ang * k + rng.random() * 6.28) * rng.uniform(0.02, 0.06) for k in (2, 3, 5, 7))
    hole = d < 0.16 + wob
    lines = np.zeros((n, n))

    def branch(x, y, a, length, w, depth):
        steps = int(length)
        for _ in range(steps):
            a += rng.normal(0, 0.07)
            x += np.cos(a) * 1.5; y += np.sin(a) * 1.5
            if not (2 < x < n - 3 and 2 < y < n - 3):
                return
            r = max(1, int(w))
            lines[int(y) - r:int(y) + r + 1, int(x) - r:int(x) + r + 1] = 1.0
            w *= 0.992
            if depth < 2 and rng.random() < 0.025:
                branch(x, y, a + rng.choice((-1, 1)) * rng.uniform(0.4, 1.0), length * 0.5, w * 0.7, depth + 1)

    for k in range(9):
        a0 = k / 9 * 6.283 + rng.normal(0, 0.2)
        branch(n / 2 + np.cos(a0) * n * 0.12, n / 2 + np.sin(a0) * n * 0.12, a0, rng.uniform(60, 140), 1.6, 0)
    lines = np.clip(blur(lines, 1) * 1.6, 0, 1)
    scorch = np.clip(1 - d / 0.75, 0, 1) ** 1.3 * (0.6 + 0.4 * fbm(n, 8, 4, rng))
    rim = np.exp(-((d - (0.17 + wob)) / 0.035) ** 2)          # bent, bright metal lip around the hole
    col = np.zeros((n, n, 3))
    col += hexlin("#2A2622") * (1 - lines[..., None])
    col = col * (1 - rim[..., None]) + hexlin("#8E8A80") * rim[..., None]
    col = np.where(hole[..., None], hexlin("#030303"), col)
    alpha = np.clip(np.maximum.reduce([scorch * 0.85, lines, rim, hole.astype(float)]), 0, 1)
    alpha = np.where(d > 0.98, 0, alpha)
    save("T_Sub_Crack_A", np.dstack([lin2srgb(col), alpha]))
    h = 0.5 + rim * 0.4 - lines * 0.4 - hole * 0.5
    save("T_Sub_Crack_N", normal_from_height(blur(h, 1), 6))


# ------------------------------------------------------------------ seabed sand / silt (1 tile = 8 m) and rock (1 tile = 4 m)
def seabed(n=1024):
    rng = np.random.default_rng(44)
    big = fbm(n, 4, 6, rng); mid = fbm(n, 16, 5, rng); fine = fbm(n, 64, 3, rng)
    yy, xx = np.mgrid[0:n, 0:n] / n
    ripples = np.sin((xx * 22 + yy * 9 + big * 3.0) * np.pi * 2) * 0.5 + 0.5
    pebbles = np.zeros((n, n))
    for _ in range(900):
        disk_stamp(pebbles, rng.random() * n, rng.random() * n, rng.uniform(1.5, 5), rng.uniform(0.4, 1.0))
    H = big * 0.5 + ripples * 0.18 * mid + fine * 0.15 + pebbles * 0.35
    c = hexlin("#3A3A30") * (0.7 + 0.5 * mid[..., None]) * (0.85 + 0.3 * fine[..., None])
    c = c * (1 - pebbles[..., None] * 0.5) + hexlin("#22241F") * pebbles[..., None] * 0.5
    c = c * (0.85 + 0.25 * big[..., None])
    save("T_Env_Seabed_A", lin2srgb(c))
    save("T_Env_Seabed_N", normal_from_height(blur(H, 1), 7))


def rock(n=1024):
    rng = np.random.default_rng(45)
    big = fbm(n, 3, 7, rng); mid = fbm(n, 10, 6, rng); fine = fbm(n, 48, 3, rng)
    strata = np.sin((np.mgrid[0:n, 0:n][0] / n * 14 + big * 2.5) * np.pi * 2) * 0.5 + 0.5
    cracks_ = np.clip(1 - np.abs(mid - 0.5) * 18, 0, 1)
    H = big * 0.6 + strata * 0.15 + fine * 0.2 - cracks_ * 0.3
    c = hexlin("#34363A") * (0.65 + 0.6 * big[..., None]) * (0.85 + 0.25 * fine[..., None])
    algae = np.clip((mid - 0.55) * 4, 0, 1) * np.clip((big - 0.4) * 3, 0, 1)
    c = c * (1 - algae[..., None] * 0.6) + hexlin("#27321F") * algae[..., None] * 0.6
    c = c * (1 - cracks_[..., None] * 0.7)
    save("T_Env_Rock_A", lin2srgb(c))
    save("T_Env_Rock_N", normal_from_height(blur(H, 1), 9))


fx_soft(); fx_smoke(); fx_spark(); fx_bubble(); crack(); seabed(); rock()
print("FX TEXTURES DONE ->", OUT)
