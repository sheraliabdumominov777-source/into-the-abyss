# Into The Abyss - the underwater world around the home island.
# Run:  blender --background --factory-startup --python build_underwater.py
# Writes Assets/Art/Underwater/Underwater.fbx (+ Underwater.blend here).
#
# Same canonical frame as ArtSource/Island/build_island.py: X across the launch pool, Y out to sea (the way the sub
# leaves the pool), Z up, sea surface at Z 5.2. Three zones, getting darker and harder the further and deeper you go:
#   Zone 1  Kelp Shallows   around the island, seabed 27-45 m down, kelp forest, sponges, coral, starfish
#   Zone 2  Wreck Ledges    past a cliff ~300 m out, terraces 95-150 m down, a sunken sub and a ruined station
#   Zone 3  The Trench      a canyon that opens ~330 m out and falls to ~330-370 m, vents and glowing life
# Objects named NC_* get no collider in Unity; L_* empties become lights; SP_* empties are markers.
import bpy, bmesh, math, os, random
from math import sin, cos, radians as rad, pi
from mathutils import Vector, Matrix, noise

HERE = os.path.dirname(os.path.abspath(__file__))
PROJ = os.path.abspath(os.path.join(HERE, "..", ".."))
OUT = os.path.join(PROJ, "Assets", "Art", "Underwater")
FBX = os.path.join(OUT, "Underwater.fbx")

SEA = 5.2
ISL = Vector((-15.0, -55.0))          # island centre
X0, X1, Y0, Y1, STEP, TILE = -600.0, 600.0, -500.0, 1300.0, 5.0, 200.0
random.seed(5)
rnd = random.Random(77)

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene

MATDEF = {
    "M_Uw_Sand": "8A7F62", "M_Uw_Silt": "4E5350", "M_Uw_SiltDeep": "23282D", "M_Uw_Rock": "4F5552",
    "M_Uw_RockMoss": "3E5141", "M_Uw_RockDeep": "262A31", "M_Uw_Kelp": "6E6A2A", "M_Uw_KelpDark": "4C4E1E",
    "M_Uw_Sponge": "C9B89A", "M_Uw_CoralOrange": "D9773A", "M_Uw_CoralPink": "C95A78", "M_Uw_CoralPurple": "7A4C9A",
    "M_Uw_Starfish": "C4612F", "M_Uw_Anemone": "D9A2B8", "M_Uw_Rust": "6B3F2A", "M_Uw_RustDark": "3E2A22",
    "M_Uw_Metal": "4A5058", "M_Uw_MetalDark": "2C3036", "M_Uw_Hazard": "B38E1E", "M_Uw_Glass": "28414D",
    "M_Uw_RedLight": "FF2A1E", "M_Uw_Glow": "4FE6FF", "M_Uw_VentGlow": "FF7A2A", "M_Uw_Bone": "BDB6A0",
}
MATS = {}


def lin(h):
    c = [int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)]
    return tuple([x / 12.92 if x <= 0.04045 else ((x + 0.055) / 1.055) ** 2.4 for x in c] + [1.0])


for n, h in MATDEF.items():
    m = bpy.data.materials.new(n)
    m.use_nodes = True
    m.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = lin(h)
    MATS[n] = m


def smooth(e0, e1, x):
    t = max(0.0, min(1.0, (x - e0) / (e1 - e0)))
    return t * t * (3 - 2 * t)


def lerp(a, b, t):
    return a + (b - a) * t


# =================================================================== mesh builder (same as the island's)
class B:
    def __init__(self):
        self.bm = bmesh.new()
        self.mats = []

    def mi(self, m):
        if m not in self.mats:
            self.mats.append(m)
        return self.mats.index(m)

    def tag(self, verts, m):
        i = self.mi(m)
        vs = set(verts)
        for f in {f for v in verts for f in v.link_faces}:
            if all(x in vs for x in f.verts):
                f.material_index = i

    @staticmethod
    def _m(c, d=(0, 0, 1)):
        d = Vector(d).normalized()
        return Matrix.Translation(Vector(c)) @ Vector((0, 0, 1)).rotation_difference(d).to_matrix().to_4x4()

    def box(self, c, s, m, rot=None):
        M = Matrix.Translation(Vector(c)) @ (rot.to_4x4() if rot else Matrix.Identity(4)) @ Matrix.Diagonal((*s, 1))
        r = bmesh.ops.create_cube(self.bm, size=1.0, matrix=M)
        self.tag(r["verts"], m)
        return r["verts"]

    def cyl(self, c, r, depth, m, d=(0, 0, 1), seg=16, r2=None, caps=True):
        res = bmesh.ops.create_cone(self.bm, cap_ends=caps, segments=seg, radius1=r, radius2=r if r2 is None else r2,
                                    depth=depth, matrix=self._m(c, d))
        self.tag(res["verts"], m)
        return res["verts"]

    def seg(self, a, b, r, m, seg=8, r2=None, caps=True):
        a, b = Vector(a), Vector(b)
        if (b - a).length < 1e-4:
            return []
        return self.cyl((a + b) / 2, r, (b - a).length, m, d=b - a, seg=seg, r2=r2, caps=caps)

    def sphere(self, c, r, m, u=12, v=8, scale=(1, 1, 1)):
        res = bmesh.ops.create_uvsphere(self.bm, u_segments=u, v_segments=v, radius=r,
                                        matrix=Matrix.Translation(Vector(c)) @ Matrix.Diagonal((*scale, 1)))
        self.tag(res["verts"], m)
        return res["verts"]

    def quad(self, a, b, c, d, m):
        vs = [self.bm.verts.new(p) for p in (a, b, c, d)]
        self.bm.faces.new(vs)
        self.tag(vs, m)
        return vs

    def transform(self, verts, M):
        bmesh.ops.transform(self.bm, matrix=M, verts=list(verts))

    def finish(self, name, smooth_angle=35, flat=False, uv_scale=1.0, keep_normals=False):
        bm = self.bm
        if not bm.faces:
            bm.free()
            return None
        if not keep_normals:
            bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
        ng = [f for f in bm.faces if len(f.verts) > 4]
        if ng:
            bmesh.ops.triangulate(bm, faces=ng, quad_method="BEAUTY", ngon_method="BEAUTY")
        bm.normal_update()
        uvl = bm.loops.layers.uv.verify()
        for f in bm.faces:
            n = f.normal
            ax = max(range(3), key=lambda i: abs(n[i]))
            for l in f.loops:
                co = l.vert.co
                u, v = [(co.y, co.z), (co.x, co.z), (co.x, co.y)][ax]
                l[uvl].uv = (u * uv_scale, v * uv_scale)
        for e in bm.edges:
            if len(e.link_faces) == 2:
                e.smooth = (not flat) and e.calc_face_angle(0) < rad(smooth_angle)
        me = bpy.data.meshes.new(name)
        bm.to_mesh(me); bm.free()
        for p in me.polygons:
            p.use_smooth = not flat
        for m in self.mats:
            me.materials.append(MATS[m])
        o = bpy.data.objects.new(name, me)
        scene.collection.objects.link(o)
        return o


def empty(name, loc, rot_z=0.0):
    e = bpy.data.objects.new(name, None)
    e.location = loc
    e.rotation_euler = (0, 0, rot_z)
    e.empty_display_size = 1.0
    scene.collection.objects.link(e)
    return e


def boulder_mesh(b, c, size, seed, m="M_Uw_Rock", squash=0.75, sub=1):
    res = bmesh.ops.create_icosphere(b.bm, subdivisions=sub, radius=1.0)
    off = Vector((seed * 3.1, seed * 1.7, seed * 2.3))
    rot = Matrix.Rotation(seed * 1.37, 3, "Z") @ Matrix.Rotation(seed * 0.71, 3, "X")
    an = Vector((1.0 + 0.3 * noise.noise(off), 1.0 + 0.3 * noise.noise(off * 1.7), 1.0))
    for v in res["verts"]:
        p = v.co.copy()
        q = p * (1.0 + noise.noise(p * 1.2 + off) * 0.32)
        q = Vector((q.x * an.x, q.y * an.y, q.z * squash))
        v.co = rot @ q * size + Vector(c)
    b.tag(res["verts"], m)


# =================================================================== the seafloor height field
def trench_centre(y):
    return 30.0 + 80.0 * sin((y - 330.0) / 240.0)


def trench_width(y):
    return 46.0 + 0.06 * max(0.0, y - 330.0)


def ring(d, x, y, base, amp, seed):
    a = math.atan2(y - ISL.y, x - ISL.x)
    return base + amp * noise.noise(Vector((cos(a) * 1.6, sin(a) * 1.6, seed)))


def H(x, y):
    p = Vector((x, y))
    d = (p - ISL).length
    n1 = noise.fractal(Vector((x * 0.011, y * 0.011, 0.3)), 0.5, 2.0, 4)
    n2 = noise.fractal(Vector((x * 0.035, y * 0.035, 1.7)), 0.6, 2.0, 3)
    # zone 1: sandy shelf with soft dunes
    h = -27.0 - 17.0 * smooth(70, 270, d) + n1 * 3.5 + n2 * 0.8
    # cliff 1: the shelf break into zone 2
    r1 = ring(d, x, y, 300.0, 38.0, 4.0)
    z2 = -95.0 + n1 * 6.0 + n2 * 1.5 - 28.0 * smooth(r1 + 40, r1 + 220, d)
    h = lerp(h, z2, smooth(r1 - 12, r1 + 12, d))
    # cliff 2: a second, lower terrace
    r2 = ring(d, x, y, 540.0, 45.0, 9.0)
    z3 = -150.0 + n1 * 8.0 - 30.0 * smooth(r2 + 40, r2 + 260, d)
    h = lerp(h, z3, smooth(r2 - 10, r2 + 10, d))
    # the abyssal plain far out
    r3 = ring(d, x, y, 820.0, 60.0, 13.0)
    h = lerp(h, -235.0 + n1 * 10.0, smooth(r3 - 10, r3 + 10, d))
    # the trench
    if y > 300.0:
        xc, w = trench_centre(y), trench_width(y)
        t = abs(x - xc) - w * 0.5 + noise.noise(Vector((x * 0.04, y * 0.04, 5.0))) * 7.0
        wall = 1.0 - smooth(0.0, 20.0, t)
        head = smooth(330.0, 430.0, y)
        floor = -330.0 + n1 * 12.0 + n2 * 3.0 - 40.0 * smooth(700.0, 1200.0, y)
        floor = lerp(h, floor, head)
        if floor < h:
            h = lerp(h, floor, wall)
    # keep the area under the dock and the lane out of the pool deep enough
    if d < 130:
        near = -26.5 - 6.0 * smooth(60, 130, d) + n1 * 1.5
        h = lerp(near, h, smooth(80, 130, d))
    if -24 < x < 24 and 10 < y < 300:
        h = min(h, -28.0 - (y - 10) * 0.02)
    return h


def zone_of(x, y, z):
    d = (Vector((x, y)) - ISL).length
    if z < -160 or d > 820:
        return 3
    if z < -60 or d > 300:
        return 2
    return 1


def grid_tile(ix, iy):
    x0, y0 = X0 + ix * TILE, Y0 + iy * TILE
    n = int(TILE / STEP)
    b = B()
    bm = b.bm
    vs = [[bm.verts.new((x0 + i * STEP, y0 + j * STEP, H(x0 + i * STEP, y0 + j * STEP))) for i in range(n + 1)] for j in range(n + 1)]
    for j in range(n):
        for i in range(n):
            bm.faces.new((vs[j][i], vs[j][i + 1], vs[j + 1][i + 1], vs[j + 1][i]))
    bm.normal_update()
    for f in bm.faces:
        c = f.calc_center_median()
        nz = f.normal.z
        zone = zone_of(c.x, c.y, c.z)
        if nz < 0.62:
            m = "M_Uw_RockDeep" if zone == 3 or c.z < -150 else ("M_Uw_RockMoss" if zone == 1 else "M_Uw_Rock")
        else:
            m = "M_Uw_Sand" if zone == 1 else ("M_Uw_Silt" if zone == 2 else "M_Uw_SiltDeep")
        f.material_index = b.mi(m)
    return b.finish(f"Seafloor_{ix}_{iy}", smooth_angle=50, uv_scale=0.125, keep_normals=True)


tiles_x, tiles_y = int((X1 - X0) / TILE), int((Y1 - Y0) / TILE)
for iy in range(tiles_y):
    for ix in range(tiles_x):
        grid_tile(ix, iy)
print("seafloor done")


def tile_of(x, y):
    return int((x - X0) // TILE), int((y - Y0) // TILE)


def ground_normal(x, y):
    e = 1.5
    return Vector((H(x - e, y) - H(x + e, y), H(x, y - e) - H(x, y + e), 2 * e)).normalized()


# =================================================================== rocks: cliff chunks and scattered boulders
WX, WY = -70.0, 410.0                                  # sunken sub
SY = 470.0                                             # research station (x from the trench rim)
SXc = trench_centre(SY) + trench_width(SY) * 0.5 + 34.0


def near_prop(x, y):
    return (Vector((x, y)) - Vector((WX, WY))).length < 40 or (Vector((x, y)) - Vector((SXc - 10, SY))).length < 58
rock_b = {}


def rocks_in(x, y):
    k = tile_of(x, y)
    if k not in rock_b:
        rock_b[k] = B()
    return rock_b[k]


placed = 0
tries = 0
while placed < 900 and tries < 60000:
    tries += 1
    x, y = rnd.uniform(X0 + 10, X1 - 10), rnd.uniform(Y0 + 10, Y1 - 10)
    n = ground_normal(x, y)
    if n.z > 0.55:
        continue
    z = H(x, y)
    if (Vector((x, y)) - ISL).length < 110 or near_prop(x, y):
        continue
    zone = zone_of(x, y, z)
    s = rnd.uniform(4.0, 11.0) if zone > 1 else rnd.uniform(3.0, 7.0)
    into = Vector((n.x, n.y, 0)).normalized() * s * 0.45
    m = "M_Uw_RockDeep" if z < -150 else ("M_Uw_RockMoss" if zone == 1 else "M_Uw_Rock")
    boulder_mesh(rocks_in(x, y), (x - into.x, y - into.y, z), s, placed * 1.37, m=m, squash=1.1)
    placed += 1
placed = 0
while placed < 520:
    x, y = rnd.uniform(X0 + 10, X1 - 10), rnd.uniform(Y0 + 10, Y1 - 10)
    d = (Vector((x, y)) - ISL).length
    if d < 110 or (-28 < x < 28 and 10 < y < 300) or near_prop(x, y):
        continue
    if ground_normal(x, y).z < 0.8:
        continue
    z = H(x, y)
    zone = zone_of(x, y, z)
    s = rnd.uniform(1.5, 5.0) if zone == 1 else rnd.uniform(2.5, 8.0)
    m = "M_Uw_RockMoss" if zone == 1 else ("M_Uw_Rock" if zone == 2 else "M_Uw_RockDeep")
    boulder_mesh(rocks_in(x, y), (x, y, z + s * 0.15), s, placed * 2.11 + 400, m=m, squash=0.7)
    placed += 1
for (ix, iy), b in rock_b.items():
    b.finish(f"Rocks_{ix}_{iy}", flat=True)
print("rocks done")

# =================================================================== zone 1: kelp forest
kelp_b = {}


def kelp_in(x, y):
    k = tile_of(x, y)
    if k not in kelp_b:
        kelp_b[k] = B()
    return kelp_b[k]


def kelp(b, x, y, z0, height, seed):
    r = random.Random(seed)
    sway = Vector((r.uniform(-1, 1), r.uniform(-1, 1), 0)).normalized()
    nseg = max(4, int(height / 2.6))
    pts = []
    for k in range(nseg + 1):
        t = k / nseg
        bend = sway * (t * t * height * 0.12) + Vector((sin(t * 5 + seed) * 0.5, cos(t * 4 + seed) * 0.5, 0)) * t
        pts.append(Vector((x, y, z0 + t * height)) + bend)
    mat = "M_Uw_Kelp" if seed % 3 else "M_Uw_KelpDark"
    for k in range(nseg):
        b.seg(pts[k], pts[k + 1], lerp(0.14, 0.06, k / nseg), mat, seg=3, caps=False)
    # blades: long ribbons angled up, alternating sides, twisting round the stalk
    nbl = int(height / 1.7)
    for k in range(1, nbl):
        t = k / nbl
        i = min(int(t * nseg), nseg - 1)
        base = pts[i].lerp(pts[i + 1], t * nseg - i)
        ang = k * 2.4 + seed
        side = Vector((cos(ang), sin(ang), 0))
        L = r.uniform(2.4, 4.2) * (1.15 - 0.45 * t)
        w = r.uniform(0.55, 0.85)
        tip = base + side * L * 0.55 + Vector((0, 0, L * 0.8)) + sway * 0.6
        mid = base.lerp(tip, 0.5) + Vector((0, 0, -0.15))
        across = side.cross(Vector((0, 0, 1))).normalized() * w * 0.5
        b.quad(base - across * 0.4, base + across * 0.4, mid + across, mid - across, mat)
        b.quad(mid - across, mid + across, tip + across * 0.2, tip - across * 0.2, mat)
    b.sphere(pts[-1], 0.18, mat, u=5, v=3)       # float bladder at the top


kelp_count = 0
tries = 0
while kelp_count < 1500 and tries < 40000:
    tries += 1
    x, y = rnd.uniform(-330, 300), rnd.uniform(-380, 320)
    d = (Vector((x, y)) - ISL).length
    if d < 88 or d > 300:
        continue
    if -20 < x < 20 and 10 < y < 300:         # keep the sub's lane out of the pool open
        continue
    patch = noise.fractal(Vector((x * 0.012, y * 0.012, 9.0)), 0.5, 2.0, 3)
    if patch < -0.05:
        continue
    z0 = H(x, y)
    if ground_normal(x, y).z < 0.75:
        continue
    top = min(SEA - 3.5, z0 + rnd.uniform(14.0, 40.0))
    kelp(kelp_in(x, y), x, y, z0 - 0.3, top - z0, kelp_count)
    kelp_count += 1
for (ix, iy), b in kelp_b.items():
    b.finish(f"NC_Kelp_{ix}_{iy}", smooth_angle=60, keep_normals=True)
print("kelp", kelp_count)

# =================================================================== zone 1: sponges, coral, anemones, starfish
reef = B()
CORALS = ("M_Uw_CoralOrange", "M_Uw_CoralPink", "M_Uw_CoralPurple")
for k in range(340):
    x, y = rnd.uniform(-320, 300), rnd.uniform(-370, 320)
    d = (Vector((x, y)) - ISL).length
    if d < 80 or d > 295 or (-18 < x < 18 and 10 < y < 300):
        continue
    if ground_normal(x, y).z < 0.7:
        continue
    z = H(x, y) - 0.1
    kind = k % 5
    if kind == 0:                                   # tube sponges
        for t in range(rnd.randint(3, 7)):
            a = rnd.uniform(0, 2 * pi); rr = rnd.uniform(0, 0.7)
            h = rnd.uniform(0.6, 1.8)
            c = Vector((x + cos(a) * rr, y + sin(a) * rr, z + h / 2))
            reef.cyl(c, rnd.uniform(0.12, 0.22), h, "M_Uw_Sponge", seg=8, r2=rnd.uniform(0.14, 0.26), caps=False)
    elif kind == 1:                                 # branching coral
        m = rnd.choice(CORALS)
        for t in range(rnd.randint(4, 8)):
            a = rnd.uniform(0, 2 * pi); h = rnd.uniform(0.5, 1.3)
            p0 = Vector((x, y, z)); p1 = p0 + Vector((cos(a) * 0.4, sin(a) * 0.4, h))
            reef.seg(p0, p1, 0.07, m, seg=5, r2=0.04)
            p2 = p1 + Vector((cos(a + 0.8) * 0.3, sin(a + 0.8) * 0.3, h * 0.5))
            reef.seg(p1, p2, 0.05, m, seg=5, r2=0.03)
            reef.sphere(p2, 0.07, m, u=5, v=3)
    elif kind == 2:                                 # sea fan
        m = rnd.choice(CORALS)
        a = rnd.uniform(0, pi)
        v = reef.cyl((x, y, z + 0.9), 0.9, 0.05, m, d=(cos(a), sin(a), 0), seg=10)
    elif kind == 3:                                 # anemone
        reef.cyl((x, y, z + 0.2), 0.3, 0.4, "M_Uw_Anemone", seg=10, r2=0.25)
        for t in range(10):
            a = t * 2 * pi / 10
            reef.seg((x + cos(a) * 0.2, y + sin(a) * 0.2, z + 0.4), (x + cos(a) * 0.45, y + sin(a) * 0.45, z + 0.8), 0.03, "M_Uw_Anemone", seg=4, r2=0.01)
    else:                                           # starfish
        pts = []
        for t in range(10):
            a = t * pi / 5 + rnd.uniform(0, 0.3)
            rr = 0.45 if t % 2 == 0 else 0.15
            pts.append((x + cos(a) * rr, y + sin(a) * rr))
        top = [reef.bm.verts.new((px, py, z + 0.08)) for px, py in pts]
        bot = [reef.bm.verts.new((px, py, z + 0.01)) for px, py in pts]
        reef.bm.faces.new(top)
        for t in range(10):
            reef.bm.faces.new((bot[t], bot[(t + 1) % 10], top[(t + 1) % 10], top[t]))
        reef.tag(top + bot, "M_Uw_Starfish")
reef.finish("NC_Reef", flat=True)

# =================================================================== zone 2: the sunken submarine
wz = H(WX, WY)
wreck = B()
Wrot = Matrix.Rotation(rad(-28), 4, "Z") @ Matrix.Rotation(rad(14), 4, "Y") @ Matrix.Rotation(rad(-5), 4, "X")
W0 = Matrix.Translation(Vector((WX, WY, wz + 1.3))) @ Wrot
wv = []
L_W, R_W = 42.0, 3.3
for k, (y0, y1, mat) in enumerate(((-21, -12, "M_Uw_Rust"), (-12, -3, "M_Uw_RustDark"), (1.5, 11, "M_Uw_Rust"), (11, 18, "M_Uw_RustDark"))):
    wv += wreck.cyl((0, (y0 + y1) / 2, 0), R_W, y1 - y0, mat, d=(0, 1, 0), seg=18, caps=False)
wv += wreck.cyl((0, 19.8, 0), R_W, 3.6, "M_Uw_Rust", d=(0, 1, 0), seg=18, r2=0.6)          # bow
wv += wreck.cyl((0, -23.2, 0), R_W, 4.4, "M_Uw_RustDark", d=(0, -1, 0), seg=18, r2=0.9)     # stern
# the torn gap amidships: jagged plates bent outward
for t in range(9):
    a = t * 2 * pi / 9 + 0.2
    ln = rnd.uniform(1.2, 3.0)
    for yy, sgn in ((-3.0, 1), (1.5, -1)):
        c = Vector((cos(a) * R_W, yy + sgn * ln * 0.4, sin(a) * R_W))
        out = Vector((cos(a), 0, sin(a)))
        wv += wreck.box(c + out * 0.4, (0.12, ln, 1.6), "M_Uw_RustDark", rot=Matrix.Rotation(a, 3, "Y") @ Matrix.Rotation(sgn * rad(rnd.uniform(15, 50)), 3, "X"))
# conning tower, periscopes, rails, rudders
wv += wreck.box((0, 4.0, R_W + 2.0), (2.6, 7.0, 4.2), "M_Uw_RustDark")
wv += wreck.box((0, 4.0, R_W + 4.15), (2.8, 7.2, 0.25), "M_Uw_Rust")
for xx in (-0.6, 0.5):
    wv += wreck.seg((xx, 5.5, R_W + 4.2), (xx, 5.5 + rnd.uniform(-0.5, 0.5), R_W + 7.5), 0.12, "M_Uw_Metal", seg=6)
for side in (-1, 1):
    wv += wreck.box((side * 3.4, 3.8, R_W + 2.6), (1.8, 2.4, 0.15), "M_Uw_RustDark")    # dive planes on the tower
    wv += wreck.box((side * 4.0, -22.0, 0), (3.2, 2.2, 0.18), "M_Uw_RustDark")           # stern planes
    for k in range(14):
        yy = -18 + k * 2.4
        if -4 < yy < 2:
            continue
        top = Vector((side * 1.4, yy, R_W + 1.2 + (0.35 if k % 4 == 0 else 0)))
        wv += wreck.seg((side * 1.4, yy, R_W - 0.2), top, 0.05, "M_Uw_Metal", seg=4)
wv += wreck.box((0, -22.5, 0), (0.2, 3.0, 6.4), "M_Uw_RustDark")
wv += wreck.box((0, -12.5, R_W + 0.1), (2.6, 17.0, 0.18), "M_Uw_RustDark")                 # deck casing aft
wv += wreck.box((0, 13.0, R_W + 0.1), (2.4, 10.0, 0.18), "M_Uw_RustDark")
wreck.transform(wv, W0)
for t in range(30):                                                                            # debris field
    a = rnd.uniform(0, 2 * pi); rr = rnd.uniform(6, 30)
    x, y = WX + cos(a) * rr, WY + sin(a) * rr
    z = H(x, y)
    wreck.box((x, y, z + 0.3), (rnd.uniform(0.5, 2.5), rnd.uniform(0.5, 3.0), rnd.uniform(0.1, 0.5)),
              rnd.choice(("M_Uw_Rust", "M_Uw_RustDark", "M_Uw_Metal")), rot=Matrix.Rotation(rnd.uniform(0, pi), 3, "Z") @ Matrix.Rotation(rnd.uniform(-0.4, 0.4), 3, "X"))
wreck.finish("Wreck_Sub", flat=True)
empty("SP_Wreck", (WX + 14.0, WY - 22.0, wz + 14.0))
empty("L_Glow_Wreck_0", tuple(W0 @ Vector((0, -1.0, 0))))
empty("L_Red_Wreck_0", tuple(W0 @ Vector((0, 4.0, R_W + 4.6))))

# =================================================================== zone 2: the ruined research station on the trench rim
sz = H(SXc, SY)
st = B()
deck_z = sz + 6.0
for (ox, oy) in ((-9, -8), (9, -8), (-9, 8), (9, 8), (0, -12), (0, 12), (-12, 0), (12, 0)):
    gx, gy = SXc + ox, SY + oy
    st.seg((gx, gy, H(gx, gy) - 1.0), (gx, gy, deck_z), 0.55, "M_Uw_MetalDark", seg=8)          # legs
    st.cyl((gx, gy, H(gx, gy) + 0.3), 1.3, 0.6, "M_Uw_Metal", seg=10)                         # feet
st.cyl((SXc, SY, deck_z), 15.0, 0.6, "M_Uw_Metal", seg=32)                                    # deck disc
st.cyl((SXc, SY, deck_z + 0.35), 14.6, 0.1, "M_Uw_Hazard", seg=32)
st.cyl((SXc, SY, deck_z + 3.3), 7.0, 6.0, "M_Uw_RustDark", seg=24)                           # main module
st.cyl((SXc, SY, deck_z + 6.6), 7.4, 0.6, "M_Uw_Metal", seg=24)
st.sphere((SXc, SY, deck_z + 6.9), 6.2, "M_Uw_Glass", u=20, v=10, scale=(1, 1, 0.55))       # observation dome
for k in range(8):                                                                            # windows ring
    a = k * 2 * pi / 8
    st.box((SXc + cos(a) * 7.02, SY + sin(a) * 7.02, deck_z + 3.6), (0.15, 1.8, 1.1), "M_Uw_Glass", rot=Matrix.Rotation(a, 3, "Z"))
# ring railing (broken in places)
for k in range(48):
    a = k * 2 * pi / 48
    if 13 <= k <= 17 or 30 <= k <= 32:
        continue
    p = Vector((SXc + cos(a) * 14.4, SY + sin(a) * 14.4, deck_z + 0.3))
    st.seg(p, p + Vector((0, 0, 1.1 + (0 if k % 7 else -0.6))), 0.05, "M_Uw_Metal", seg=4)
    a2 = (k + 1) * 2 * pi / 48
    if k % 9 != 4:
        st.seg(p + Vector((0, 0, 1.1)), Vector((SXc + cos(a2) * 14.4, SY + sin(a2) * 14.4, deck_z + 1.4)), 0.04, "M_Uw_Metal", seg=4)
# side modules: one intact, one collapsed and tipped over the rim
st.cyl((SXc + 4.0, SY + 22.0, deck_z + 2.2), 4.2, 10.0, "M_Uw_Rust", d=(0, 1, 0.08), seg=18)
st.seg((SXc + 4.0, SY + 13.5, deck_z + 1.6), (SXc + 4.0, SY + 17.5, deck_z + 1.8), 1.6, "M_Uw_MetalDark", seg=10)
for gx, gy in ((SXc + 1.5, SY + 19), (SXc + 6.5, SY + 19), (SXc + 1.5, SY + 25), (SXc + 6.5, SY + 25)):
    st.seg((gx, gy, H(gx, gy) - 1.0), (gx, gy, deck_z - 1.0), 0.4, "M_Uw_MetalDark", seg=6)
cv = st.cyl((0, 0, 0), 4.0, 11.0, "M_Uw_RustDark", d=(0, 1, 0), seg=18)
fx_ = trench_centre(SY - 22) + trench_width(SY - 22) * 0.5 + 2.0
st.transform(cv, Matrix.Translation(Vector((fx_, SY - 24.0, H(fx_ + 6, SY - 24) - 6.0))) @ Matrix.Rotation(rad(-38), 4, "Y") @ Matrix.Rotation(rad(20), 4, "Z"))
# antenna mast
st.seg((SXc - 5.0, SY - 3.0, deck_z + 6.6), (SXc - 5.6, SY - 3.4, deck_z + 20.0), 0.25, "M_Uw_Metal", seg=6)
for k in range(5):
    zz = deck_z + 9 + k * 2.4
    st.seg((SXc - 5.0 - k * 0.1, SY - 3.0, zz), (SXc - 6.8 - k * 0.1, SY - 4.4, zz - 1.0), 0.06, "M_Uw_Metal", seg=4)
# catwalk down the trench wall, zig-zagging, with handrails and red lamps
wall_x = trench_centre(SY) + trench_width(SY) * 0.5 + 6.0
cz = deck_z
cy = SY - 6.0
flights = []
for k in range(5):
    y_end = cy + (16.0 if k % 2 == 0 else -16.0)
    z_end = cz - 9.0
    flights.append(((cy, cz), (y_end, z_end)))
    cy, cz = y_end, z_end
st.box(((SXc - 15.0 + wall_x) / 2, SY - 6.0, deck_z - 0.1), (abs(SXc - 15.0 - wall_x) + 2.0, 2.2, 0.2), "M_Uw_Metal")
red_k = 0
for (y0, z0), (y1, z1) in flights:
    a, b = Vector((wall_x, y0, z0)), Vector((wall_x, y1, z1))
    mid = (a + b) / 2
    length = (b - a).length
    dirv = (b - a).normalized()
    rot = Vector((0, 1, 0)).rotation_difference(dirv).to_matrix()
    st.box(tuple(mid), (2.0, length, 0.15), "M_Uw_Metal", rot=rot)
    for s in (-1, 1):
        st.seg(a + Vector((s * 0.95, 0, 1.0)), b + Vector((s * 0.95, 0, 1.0)), 0.04, "M_Uw_Metal", seg=4)
    for t in range(0, int(length / 3) + 1):
        p = a.lerp(b, t * 3.0 / length)
        st.seg(p + Vector((0.95, 0, 0)), p + Vector((0.95, 0, 1.0)), 0.04, "M_Uw_Metal", seg=4)
        st.seg(p + Vector((1.0, 0, -0.1)), p + Vector((3.5, 0, -1.2)), 0.08, "M_Uw_MetalDark", seg=5)   # brackets into the rock
    st.box((wall_x, y1, z1 - 0.05), (2.4, 2.4, 0.2), "M_Uw_Metal")
    st.sphere((wall_x - 1.0, y1, z1 + 1.6), 0.18, "M_Uw_RedLight", u=8, v=5)
    empty(f"L_Red_Station_{red_k}", (wall_x - 1.4, y1, z1 + 1.6)); red_k += 1
for k in range(6):
    a = k * 2 * pi / 6 + 0.3
    p = (SXc + cos(a) * 7.3, SY + sin(a) * 7.3, deck_z + 6.0)
    st.sphere(p, 0.2, "M_Uw_RedLight", u=8, v=5)
    empty(f"L_Red_Station_{red_k}", (SXc + cos(a) * 7.8, SY + sin(a) * 7.8, deck_z + 6.0)); red_k += 1
st.finish("Station_Ruin", flat=True)
empty("SP_Station", (SXc - 24.0, SY - 18.0, deck_z + 8.0))
empty("L_Glow_Station_0", (SXc, SY, deck_z + 3.0))

# =================================================================== zone 3: the trench floor, vents and glowing life
vents = B()
glow = B()
vent_k = 0
for k in range(14):
    y = 520.0 + k * 52.0 + rnd.uniform(-15, 15)
    x = trench_centre(y) + rnd.uniform(-0.25, 0.25) * trench_width(y)
    z = H(x, y)
    if z > -300:
        continue
    hgt = rnd.uniform(6, 16)
    for t in range(4):
        r0 = lerp(2.4, 0.9, t / 4) * rnd.uniform(0.85, 1.15)
        vents.cyl((x + rnd.uniform(-0.3, 0.3), y + rnd.uniform(-0.3, 0.3), z + hgt * (t + 0.5) / 4), r0, hgt / 4 + 0.4, "M_Uw_RockDeep", seg=8, r2=r0 * 0.8)
    vents.cyl((x, y, z + hgt + 0.15), 0.8, 0.3, "M_Uw_VentGlow", seg=8)
    empty(f"L_Vent_{vent_k}", (x, y, z + hgt + 1.5)); vent_k += 1
    boulder_mesh(vents, (x + 3, y - 2, z), rnd.uniform(3, 6), k * 3.3, m="M_Uw_RockDeep")
vents.finish("Trench_Vents", flat=True)
# bioluminescent clusters on the walls and the floor
gk = 0
for k in range(700):
    y = rnd.uniform(340.0, Y1 - 20)
    xc, w = trench_centre(y), trench_width(y)
    side = rnd.choice((-1, 1))
    on_floor = rnd.random() < 0.35
    x = xc + (rnd.uniform(-0.45, 0.45) * w if on_floor else side * (w * 0.5 + rnd.uniform(0, 14)))
    z = H(x, y) + 0.2
    if z > -150:
        continue
    for t in range(rnd.randint(3, 9)):
        glow.sphere((x + rnd.uniform(-1.2, 1.2), y + rnd.uniform(-1.2, 1.2), z + rnd.uniform(0, 2.0)), rnd.uniform(0.06, 0.18), "M_Uw_Glow", u=5, v=3)
    if k % 25 == 0:
        empty(f"L_Glow_Trench_{gk}", (x, y, z + 2.0)); gk += 1
glow.finish("NC_Glow_Life", flat=True)
# a few giant tube worms and bone-white ribs of something huge long dead on the trench floor
worms = B()
for k in range(40):
    y = rnd.uniform(500.0, Y1 - 40)
    x = trench_centre(y) + rnd.uniform(-0.4, 0.4) * trench_width(y)
    z = H(x, y)
    if z > -280:
        continue
    for t in range(rnd.randint(4, 9)):
        a = rnd.uniform(0, 2 * pi); rr = rnd.uniform(0, 1.6); h = rnd.uniform(1.5, 4.0)
        worms.cyl((x + cos(a) * rr, y + sin(a) * rr, z + h / 2), 0.15, h, "M_Uw_Bone", seg=6)
        worms.sphere((x + cos(a) * rr, y + sin(a) * rr, z + h + 0.1), 0.24, "M_Uw_CoralPink", u=6, v=4)
worms.finish("NC_Tube_Worms", flat=True)

ry = 760.0
rx = trench_centre(ry)
rz = H(rx, ry)
ribs = B()
ribs.seg((rx - 2, ry - 26, rz + 1.2), (rx + 3, ry + 26, rz + 1.6), 0.9, "M_Uw_Bone", seg=8)        # spine
for k in range(13):
    yy = ry - 22 + k * 3.6
    for s in (-1, 1):
        p0 = Vector((rx + (yy - ry) * 0.1, yy, rz + 1.4))
        p1 = p0 + Vector((s * 6.5, rnd.uniform(-1, 1), 5.5 - abs(k - 6) * 0.3))
        p2 = p1 + Vector((s * 2.0, 0.8, -6.0))
        ribs.seg(p0, p1, 0.45, "M_Uw_Bone", seg=6, r2=0.32)
        ribs.seg(p1, p2, 0.32, "M_Uw_Bone", seg=6, r2=0.12)
ribs.finish("Trench_Bones", flat=True)
empty("SP_Trench", (trench_centre(640.0), 640.0, H(trench_centre(640.0), 640.0) + 40.0))
empty("SP_Shallows", (60.0, 150.0, -14.0))
empty("SP_Axis_O", (0.0, 0.0, 0.0))
empty("SP_Axis_X", (100.0, 0.0, 0.0))
empty("SP_Axis_Y", (0.0, 100.0, 0.0))

# =================================================================== light-shaft markers over the shallows (Unity makes soft beams)
for k in range(26):
    a = rnd.uniform(0, 2 * pi); rr = rnd.uniform(90, 280)
    empty(f"LS_Shaft_{k}", (ISL.x + cos(a) * rr, ISL.y + sin(a) * rr, SEA - 0.5))

# =================================================================== export
for o in scene.objects:
    if o.type == "MESH":
        o.data.validate()
tris = sum(len(p.vertices) - 2 for o in scene.objects if o.type == "MESH" for p in o.data.polygons)
print("UNDERWATER OBJECTS", len(scene.objects), "TRIS", tris)
print("WRECK", WX, WY, wz, "STATION", SXc, SY, deck_z)
os.makedirs(OUT, exist_ok=True)
bpy.ops.export_scene.fbx(filepath=FBX, use_selection=False, object_types={"EMPTY", "MESH"}, apply_unit_scale=True,
                         apply_scale_options="FBX_SCALE_ALL", axis_forward="-Z", axis_up="Y", mesh_smooth_type="OFF",
                         use_tspace=True, add_leaf_bones=False, path_mode="AUTO", embed_textures=False,
                         bake_space_transform=False)
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(HERE, "Underwater.blend"))
print("EXPORTED", FBX)
