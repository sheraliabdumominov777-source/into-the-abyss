# Builds the home island of Into The Abyss: the base where the crew gathers, gears up and launches the submarine.
# Run: blender --background --factory-startup --python build_island.py
# Writes Assets/Art/Island/Island.fbx, Assets/Art/Island/Textures/T_Isl_Paving_A.png and ArtSource/Island/Island.blend
#
# Frame (Blender): X = across the launch pool (the side the sub's gangway faces is +X), Y = out to sea (the way the
# sub leaves the pool), Z = up. Sea surface z = 5.2, dock deck z = 6.2, cliff-top plateau z = 22.2.
# The sub floats in the launch pool centred on the origin (pool x -5..5, y -16..16). The pool is open underneath:
# the front walkway only reaches down to z = -3, so the sub dives ~12 m and drives out under it.
# Naming: objects starting NC_ get no collider in Unity; empties L_* are light markers, SP_* are spawn / marker points.
import bpy, bmesh, math, os, random
from math import sin, cos, radians as rad, pi
from mathutils import Vector, Matrix, noise

HERE = os.path.dirname(os.path.abspath(__file__))
PROJ = os.path.abspath(os.path.join(HERE, "..", ".."))
OUT = os.path.join(PROJ, "Assets", "Art", "Island")
FBX = os.path.join(OUT, "Island.fbx")
TEXDIR = os.path.join(OUT, "Textures")

SEA, DECK, TOP = 5.2, 6.2, 22.2
random.seed(11)

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene

# =================================================================== materials (cartoon: flat colours)
MATS = {}
MATDEF = {
    "M_Isl_Paving": "8D9095", "M_Isl_Concrete": "9A9C9E", "M_Isl_ConcreteDark": "5E6268", "M_Isl_Rock": "686672",
    "M_Isl_RockDark": "4C4A55", "M_Isl_Grass": "5E9B3A", "M_Isl_GrassDark": "457E2C", "M_Isl_Pine": "2E6E37",
    "M_Isl_PineDark": "22562B", "M_Isl_Bark": "6B4A2E", "M_Isl_Yellow": "E3A91F", "M_Isl_Metal": "3B4048",
    "M_Isl_MetalLight": "9EA4AB", "M_Isl_Wall": "C8C3B6", "M_Isl_Roof": "727985", "M_Isl_Emblem": "3A3F48",
    "M_Isl_Red": "C7372C", "M_Isl_White": "EDEBE3", "M_Isl_Fabric": "4C525B", "M_Isl_Wood": "8C6641",
    "M_Isl_Suit": "25282E", "M_Isl_Seabed": "6F6A55", "M_Isl_Lamp": "FFD27A", "M_Isl_Window": "FFC45E",
    "M_Isl_RedLight": "FF3524", "M_Isl_Lantern": "FFE9A8", "M_Isl_Black": "1C1D20", "M_Sub_Hazard": "C9A018",
}


def lin(h):
    c = [int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)]
    return tuple([x / 12.92 if x <= 0.04045 else ((x + 0.055) / 1.055) ** 2.4 for x in c] + [1.0])


for n, h in MATDEF.items():
    m = bpy.data.materials.new(n)
    m.use_nodes = True
    m.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = lin(h)
    MATS[n] = m


# =================================================================== mesh builder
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

    def box(self, c, s, m, rz=0.0):
        M = Matrix.Translation(Vector(c)) @ Matrix.Rotation(rz, 4, "Z") @ Matrix.Diagonal((*s, 1))
        r = bmesh.ops.create_cube(self.bm, size=1.0, matrix=M)
        self.tag(r["verts"], m)
        return r["verts"]

    def boxr(self, x0, x1, y0, y1, z0, z1, m):
        return self.box(((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2), (x1 - x0, y1 - y0, z1 - z0), m)

    def cyl(self, c, r, depth, m, d=(0, 0, 1), seg=16, r2=None):
        res = bmesh.ops.create_cone(self.bm, cap_ends=True, segments=seg, radius1=r, radius2=r if r2 is None else r2,
                                    depth=depth, matrix=self._m(c, d))
        self.tag(res["verts"], m)
        return res["verts"]

    def seg(self, a, b, r, m, seg=8, r2=None):
        a, b = Vector(a), Vector(b)
        return self.cyl((a + b) / 2, r, (b - a).length, m, d=b - a, seg=seg, r2=r2)

    def sphere(self, c, r, m, u=12, v=8, scale=(1, 1, 1)):
        res = bmesh.ops.create_uvsphere(self.bm, u_segments=u, v_segments=v, radius=r,
                                        matrix=Matrix.Translation(Vector(c)) @ Matrix.Diagonal((*scale, 1)))
        self.tag(res["verts"], m)
        return res["verts"]

    def prism_xy(self, pts, z0, z1, m):
        """Outline (x, y) extruded along Z."""
        bot = [self.bm.verts.new((x, y, z0)) for x, y in pts]
        top = [self.bm.verts.new((x, y, z1)) for x, y in pts]
        n = len(pts)
        self.bm.faces.new(bot[::-1]); self.bm.faces.new(top)
        for k in range(n):
            self.bm.faces.new((bot[k], bot[(k + 1) % n], top[(k + 1) % n], top[k]))
        self.tag(bot + top, m)
        return bot + top

    def prism_xz(self, pts, y0, y1, m):
        """Outline (x, z) extruded along Y (front walls, arches)."""
        a = [self.bm.verts.new((x, y0, z)) for x, z in pts]
        b = [self.bm.verts.new((x, y1, z)) for x, z in pts]
        n = len(pts)
        self.bm.faces.new(a); self.bm.faces.new(b[::-1])
        for k in range(n):
            self.bm.faces.new((a[(k + 1) % n], a[k], b[k], b[(k + 1) % n]))
        self.tag(a + b, m)
        return a + b

    def finish(self, name, smooth_angle=35, flat=False, top_mat=None, uv_scale=1.0):
        bm = self.bm
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
        ng = [f for f in bm.faces if len(f.verts) > 4]
        if ng:
            bmesh.ops.triangulate(bm, faces=ng, quad_method="BEAUTY", ngon_method="BEAUTY")
        bm.normal_update()
        if top_mat:
            ti = self.mi(top_mat)
            for f in bm.faces:
                if f.normal.z > 0.9:
                    f.material_index = ti
        uvl = bm.loops.layers.uv.verify()
        for f in bm.faces:                                   # box UVs, 1 unit = 1 m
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
    e.empty_display_size = 0.4
    scene.collection.objects.link(e)
    return e


def smooth(e0, e1, x):
    t = max(0.0, min(1.0, (x - e0) / (e1 - e0)))
    return t * t * (3 - 2 * t)


# =================================================================== paving texture (4 m slabs, grout lines)
def make_paving():
    import numpy as np
    os.makedirs(TEXDIR, exist_ok=True)
    S = 512                                    # covers 8 x 8 m = 2 x 2 slabs
    yy, xx = np.mgrid[0:S, 0:S] / S * 8.0
    rnd = np.random.default_rng(5)
    base = np.ones((S, S)) * 0.86
    for i in range(2):
        for j in range(2):
            base[(yy // 4 == i) & (xx // 4 == j)] *= rnd.uniform(0.92, 1.05)
    n = rnd.normal(0, 1, (S // 8, S // 8))
    n = np.kron(n, np.ones((8, 8)))
    base *= 1.0 + n * 0.025
    gx = np.minimum(xx % 4, 4 - xx % 4); gy = np.minimum(yy % 4, 4 - yy % 4)
    grout = np.minimum(gx, gy) < 0.045
    base[grout] *= 0.62
    stain = np.exp(-(((xx - 2.6) ** 2 + (yy - 5.3) ** 2) / 1.8)) * 0.08
    base -= stain
    img = bpy.data.images.new("T_Isl_Paving_A", S, S)
    px = np.zeros((S, S, 4), dtype=np.float32)
    px[..., 0] = base; px[..., 1] = base; px[..., 2] = base * 1.01; px[..., 3] = 1
    img.pixels = px.ravel()
    img.filepath_raw = os.path.join(TEXDIR, "T_Isl_Paving_A.png")
    img.file_format = "PNG"
    img.save()


make_paving()


# =================================================================== rocky masses with grass tops
def outline(keys, seg_len=4.0, jag=0.9, seed=0, straight=()):
    """Subdivide a CCW key polygon and jitter it sideways. Edges listed in `straight` stay straight."""
    rnd = random.Random(seed)
    out = []
    n = len(keys)
    for i in range(n):
        a, b = Vector(keys[i]), Vector(keys[(i + 1) % n])
        d = b - a
        k = max(1, int(d.length / seg_len))
        nrm = Vector((d.y, -d.x)).normalized()
        for s in range(k):
            p = a + d * (s / k)
            if s > 0 and i not in straight:
                p = p + nrm * rnd.uniform(-jag, jag)
            out.append((p.x, p.y))
    area = sum(out[i][0] * out[(i + 1) % len(out)][1] - out[(i + 1) % len(out)][0] * out[i][1] for i in range(len(out)))
    return out if area > 0 else out[::-1]          # always counter-clockwise: (d.y, -d.x) is the outward side


def offset_poly(pts, d_list):
    n = len(pts)
    res = []
    for i in range(n):
        p0, p1, p2 = Vector(pts[i - 1]), Vector(pts[i]), Vector(pts[(i + 1) % n])
        e1, e2 = (p1 - p0).normalized(), (p2 - p1).normalized()
        n1, n2 = Vector((e1.y, -e1.x)), Vector((e2.y, -e2.x))
        nb = (n1 + n2)
        nb = nb.normalized() if nb.length > 1e-6 else n1
        k = max(0.4, nb.dot(n1))
        d = d_list[i] if isinstance(d_list, list) else d_list
        q = p1 + nb * (d / k)
        res.append((q.x, q.y))
    return res


def rock_mass(name, keys, top, profile, seed, jag=0.9, straight=(), lip=True, inward_jitter=1.4):
    """profile: list of (z, outward offset). Above the deck the cliff only ever recedes (jitter inward)."""
    rnd = random.Random(seed + 100)
    pts = outline(keys, 4.0, jag, seed, straight)
    b = B()
    rings = []
    for z, off in profile:
        offs = []
        for i in range(len(pts)):
            j = rnd.uniform(-inward_jitter, 0.0) if z > DECK - 0.1 else rnd.uniform(-1.5, 1.5)
            if z >= top - 0.01:
                j = 0.0
            offs.append(off + j)
        ring_pts = offset_poly(pts, offs)
        zj = [z + (rnd.uniform(-0.6, 0.6) if top - 0.01 > z > -20 else 0) for _ in ring_pts]
        rings.append([b.bm.verts.new((x, y, zz)) for (x, y), zz in zip(ring_pts, zj)])
    n = len(pts)
    for r0, r1 in zip(rings[:-1], rings[1:]):
        for k in range(n):
            b.bm.faces.new((r0[k], r1[k], r1[(k + 1) % n], r0[(k + 1) % n]))
    b.bm.faces.new(rings[0])                  # top cap
    b.bm.faces.new(rings[-1][::-1])
    allv = [v for r in rings for v in r]
    b.tag(allv, "M_Isl_Rock")
    o = b.finish(name, flat=True, top_mat="M_Isl_Grass", uv_scale=0.25)
    if lip:                                    # grass rim hanging over the cliff edge
        bl = B()
        outer = offset_poly(pts, 0.35)
        inner = offset_poly(pts, -0.6)
        t = [bl.bm.verts.new((x, y, top + 0.06)) for x, y in outer]
        bo = [bl.bm.verts.new((x, y, top - 0.55 - rnd.uniform(0, 0.35))) for x, y in outer]
        ti = [bl.bm.verts.new((x, y, top + 0.06)) for x, y in inner]
        for k in range(n):
            k2 = (k + 1) % n
            bl.bm.faces.new((bo[k], bo[k2], t[k2], t[k]))
            bl.bm.faces.new((t[k], t[k2], ti[k2], ti[k]))
        bl.tag(t + bo + ti, "M_Isl_GrassDark")
        bl.finish("NC_" + name + "_GrassLip", flat=True)
    return pts


# the cliff plateau (helipad + lighthouse on top). Front edge straight where the stairs climb (x -2..20).
plateau_keys = [(-74, -36.5), (-2, -36.5), (-2, -37.6), (20, -37.6), (27, -37.2), (35, -44), (45, -62), (41, -84), (22, -101),
                (-10, -107), (-43, -100), (-67, -85), (-78, -60)]
PLATEAU_PROFILE = [(TOP, 0.0), (20.0, -0.6), (17.0, 0.0), (13.5, -0.9), (10.0, -0.2), (DECK - 0.05, 0.0), (-6, 3.5), (-34, 9.0)]
plateau_pts = rock_mass("Island_Plateau", plateau_keys, TOP, PLATEAU_PROFILE, 1, jag=1.1, straight=(0, 1, 2, 3))
# the lower terrace west of the dock (pines on top)
terrace_keys = [(-72, -40), (-45, -40), (-45, 14), (-52, 22), (-64, 20), (-76, 4)]
rock_mass("Island_Terrace_West", terrace_keys, 9.6, [(9.6, 0), (7.5, -0.3), (DECK - 0.05, 0), (-6, 3), (-32, 8)], 2, jag=1.0,
          straight=(1,))
# rocks east of the dock, next to the stairs
east_keys = [(15.2, -41), (31, -40), (36, -27), (31, -13), (19, -11.5), (15.2, -18)]
rock_mass("Island_Rocks_East", east_keys, 7.8, [(7.8, 0), (DECK - 0.05, 0), (-6, 3), (-32, 7)], 3, jag=0.8, straight=(5,))


# =================================================================== boulders (cartoon chunky rocks)
def boulder_mesh(b, c, size, seed, m="M_Isl_Rock", squash=0.75):
    res = bmesh.ops.create_icosphere(b.bm, subdivisions=1, radius=1.0)
    off = Vector((seed * 3.1, seed * 1.7, seed * 2.3))
    rot = Matrix.Rotation(seed * 1.37, 3, "Z")
    an = Vector((1.0 + 0.25 * noise.noise(off), 1.0 + 0.25 * noise.noise(off * 1.7), 1.0))
    for v in res["verts"]:
        p = v.co.copy()
        dsp = 1.0 + noise.noise(p * 1.2 + off) * 0.3
        q = p * dsp
        q.z = max(q.z, -0.55) if q.z < 0 else q.z * 0.85            # flat-ish base, blunt top
        q = Vector((q.x * an.x, q.y * an.y, q.z * squash))
        v.co = rot @ q * size + Vector(c)
    b.tag(res["verts"], m)


bould = B()
rnd = random.Random(21)


def ring_boulders(pts, count, z_range, size_range, push, avoid):
    for _ in range(count):
        i = rnd.randrange(len(pts))
        p0, p1 = Vector(pts[i]), Vector(pts[(i + 1) % len(pts)])
        p = p0.lerp(p1, rnd.random())
        d = p1 - p0
        nrm = Vector((d.y, -d.x)).normalized()
        q = p + nrm * rnd.uniform(*push)
        if avoid(q):
            continue
        s = rnd.uniform(*size_range)
        boulder_mesh(bould, (q.x, q.y, rnd.uniform(*z_range)), s, rnd.uniform(0, 100))


def near_dock(q):
    return (-47 < q.x < 17.5 and -39 < q.y < 21.5) or (15 < q.x < 24.5 and -12 < q.y < 36) or (-16 < q.x < 16 and q.y > 18)


ring_boulders(plateau_pts, 70, (1.5, 5.2), (2.5, 6.0), (0.5, 4.0), near_dock)
ring_boulders(outline(terrace_keys, 4, 1.0, 2), 26, (2.0, 5.0), (2.5, 5.0), (0.5, 3.5), near_dock)
ring_boulders(outline(east_keys, 4, 0.8, 3), 14, (2.0, 5.0), (2.0, 4.0), (0.5, 3.0), near_dock)
for x, y, s in ((-52, 26, 4.5), (-44, 27, 3.6), (-36, 24, 3.0), (-27, 25.5, 3.2), (-20, 24, 2.4), (27, 8, 3.6), (30, -4, 4.2)):
    boulder_mesh(bould, (x, y, 3.0), s, x * 0.37 + y)
# big rock chunks set into the cliff faces (keeps the faces from looking like one smooth wall)
cliff = B()
for i in range(0, len(plateau_pts), 2):
    p0, p1 = Vector(plateau_pts[i]), Vector(plateau_pts[(i + 1) % len(plateau_pts)])
    d = p1 - p0
    nrm = Vector((d.y, -d.x)).normalized()
    if -5 < p0.x < 25 and p0.y > -46:
        continue                                            # the stair face stays clear
    front = -50 < p0.x < -5 and p0.y > -40                 # behind the buildings: shallow chunks only
    for z in ((11.0, 16.5) if front else (rnd.uniform(1.0, 6.0), rnd.uniform(9.0, 13.0), rnd.uniform(15.0, 18.0))):
        s = rnd.uniform(1.4, 2.0) if front else rnd.uniform(2.2, 3.6)
        z = min(z, TOP - 1.4 * s)
        c = p0 + d * rnd.random() - nrm * s * (0.8 if front else 0.65)
        boulder_mesh(cliff, (c.x, c.y, z), s, i * 3.3 + z, squash=1.15)
for pts_, top_ in ((outline(terrace_keys, 4, 1.0, 2), 9.6), (outline(east_keys, 4, 0.8, 3), 7.8)):
    for i in range(0, len(pts_), 2):
        p0, p1 = Vector(pts_[i]), Vector(pts_[(i + 1) % len(pts_)])
        d = p1 - p0
        nrm = Vector((d.y, -d.x)).normalized()
        if near_dock(p0 + nrm * 2.0):
            continue
        s = rnd.uniform(2.5, 4.0)
        c = p0 + d * rnd.random() - nrm * s * 0.5
        boulder_mesh(cliff, (c.x, c.y, top_ - s * 0.9), s, i * 1.9, squash=1.0)
cliff.finish("Island_Cliff_Rocks", flat=True)
bould.finish("Island_Boulders", flat=True)

# =================================================================== seabed + sea rocks
SB_X, SB_Y, STEP = (-320, 320), (-320, 340), 8.0


def seabed_h(x, y):
    d = (Vector((x, y)) - Vector((-15, -55))).length
    h = -26.0 - 22.0 * smooth(70, 300, d) + noise.fractal(Vector((x * 0.012, y * 0.012, 0.3)), 0.5, 2.0, 4) * 4.0
    if -9 < x < 9 and -18 < y < 18:
        h = -26.0                               # floor of the launch pool
    if -16 < x < 16 and y > 14:
        h = min(h, -25.0 - (y - 14) * 0.05)     # the lane out of the pool: always deep
    return h


bm = bmesh.new()
nx, ny = int((SB_X[1] - SB_X[0]) / STEP) + 1, int((SB_Y[1] - SB_Y[0]) / STEP) + 1
grid = [[bm.verts.new((SB_X[0] + i * STEP, SB_Y[0] + j * STEP, seabed_h(SB_X[0] + i * STEP, SB_Y[0] + j * STEP)))
         for i in range(nx)] for j in range(ny)]
for j in range(ny - 1):
    for i in range(nx - 1):
        bm.faces.new((grid[j][i], grid[j][i + 1], grid[j + 1][i + 1], grid[j + 1][i]))
sb = B(); sb.bm.free(); sb.bm = bm
sb.tag(list(bm.verts), "M_Isl_Seabed")
sb.finish("Seabed", flat=False, smooth_angle=60, uv_scale=0.125)

srocks = B()
placed = 0
while placed < 150:
    x, y = rnd.uniform(-260, 260), rnd.uniform(-260, 300)
    if (Vector((x, y)) - Vector((-15, -55))).length < 95:
        continue
    if -22 < x < 22 and y > 10 and y < 170:
        continue
    s = rnd.uniform(2.0, 9.0) if placed > 8 else rnd.uniform(10, 16)
    boulder_mesh(srocks, (x, y, seabed_h(x, y) + s * 0.25), s, placed * 1.9, m="M_Isl_RockDark", squash=0.7)
    placed += 1
srocks.finish("Seabed_Rocks", flat=True)

# =================================================================== the dock: concrete caisson with the launch pool
POOL_X, POOL_Y0, POOL_Y1 = 5.0, -16.0, 16.0
SLAB_X0, SLAB_X1, SLAB_Y0, SLAB_Y1 = -46.0, 16.0, -38.0, 20.0
dock = B()
dock.boxr(SLAB_X0, -POOL_X, SLAB_Y0, SLAB_Y1, -26, DECK, "M_Isl_ConcreteDark")
dock.boxr(POOL_X, SLAB_X1, SLAB_Y0, SLAB_Y1, -26, DECK, "M_Isl_ConcreteDark")
dock.boxr(-POOL_X, POOL_X, SLAB_Y0, POOL_Y0, -26, DECK, "M_Isl_ConcreteDark")
dock.boxr(-POOL_X, POOL_X, POOL_Y1, SLAB_Y1, -3.0, DECK, "M_Isl_ConcreteDark")       # front walkway over the pool mouth
dock.finish("Dock", top_mat="M_Isl_Paving", uv_scale=1.0)

trim = B()
# hazard kerb around the pool and along the sea edge of the dock
for x in (-POOL_X - 0.2, POOL_X + 0.2):
    trim.boxr(x - 0.2, x + 0.2, POOL_Y0 - 0.4, POOL_Y1, DECK, DECK + 0.1, "M_Sub_Hazard")
trim.boxr(-POOL_X - 0.4, POOL_X + 0.4, POOL_Y0 - 0.4, POOL_Y0, DECK, DECK + 0.1, "M_Sub_Hazard")
trim.boxr(-POOL_X, POOL_X, POOL_Y1, POOL_Y1 + 0.4, DECK, DECK + 0.1, "M_Sub_Hazard")
# dark waterline band on the pool walls and the dock face
for x0, x1, y0, y1 in ((-POOL_X - 0.02, -POOL_X, POOL_Y0, POOL_Y1), (POOL_X, POOL_X + 0.02, POOL_Y0, POOL_Y1),
                       (-POOL_X, POOL_X, POOL_Y0 - 0.02, POOL_Y0)):
    trim.boxr(x0 - 0.01, x1 + 0.01, y0, y1, SEA - 0.6, SEA + 0.35, "M_Isl_RockDark")
# glowing guide lights inside the pool walls (just under the surface, like the concept)
for y in (-12, -4, 4, 12):
    for x in (-POOL_X - 0.01, POOL_X + 0.01):
        trim.box((x, y, SEA - 1.2), (0.06, 0.8, 0.3), "M_Isl_Lantern")
trim.finish("Dock_Trim")

# bollards along the dock edges
bol = B()
for x, y in ((-40, 19.3), (-30, 19.3), (-20, 19.3), (-10, 19.3), (10, 19.3), (-4.4, 15.2), (4.4, 15.2), (-4.4, -9), (-4.4, 6)):
    bol.cyl((x, y, DECK + 0.3), 0.22, 0.6, "M_Isl_Yellow", seg=12)
    bol.cyl((x, y, DECK + 0.64), 0.3, 0.1, "M_Isl_Yellow", seg=12)
bol.finish("Bollards")


# railings: yellow posts and two rails
def railing(name, pts, h=1.05, post_every=2.0, closed=False):
    r = B()
    pts = [Vector(p) for p in pts]
    segs = list(zip(pts[:-1], pts[1:])) + ([(pts[-1], pts[0])] if closed else [])
    for a, b2 in segs:
        d = b2 - a
        k = max(1, int(round(d.length / post_every)))
        for s in range(k + 1):
            p = a + d * (s / k)
            r.seg(p, p + Vector((0, 0, h)), 0.04, "M_Isl_Yellow", seg=6)
        for z in (h, h * 0.52):
            r.seg(a + Vector((0, 0, z)), b2 + Vector((0, 0, z)), 0.035, "M_Isl_Yellow", seg=6)
    return r.finish(name)


railing("Railing_Dock_Front_W", [(SLAB_X0 + 0.3, SLAB_Y1 - 0.25, DECK), (-POOL_X, SLAB_Y1 - 0.25, DECK)])
railing("Railing_Dock_Front_E", [(POOL_X, SLAB_Y1 - 0.25, DECK), (SLAB_X1 - 0.3, SLAB_Y1 - 0.25, DECK)])
railing("Railing_Walkway_Inner", [(-POOL_X, POOL_Y1 + 0.55, DECK + 0.1), (POOL_X, POOL_Y1 + 0.55, DECK + 0.1)])
railing("Railing_Dock_West", [(SLAB_X0 + 0.3, SLAB_Y1 - 0.25, DECK), (SLAB_X0 + 0.3, 12, DECK)])

# =================================================================== east pier on piles + small crane
pier = B()
PX0, PX1, PY0, PY1 = SLAB_X1, 23.0, -10.0, 34.0
pier.boxr(PX0 - 0.5, PX1, PY0, PY1, DECK - 0.9, DECK, "M_Isl_ConcreteDark")
for y in range(int(PY0) + 3, int(PY1), 6):
    for x in (PX0 + 1.2, PX1 - 1.2):
        pier.cyl((x, y, (DECK - 0.9 - 28) / 2), 0.55, DECK - 0.9 + 28, "M_Isl_ConcreteDark", seg=10)
pier.boxr(PX0 + 1.0, PX1 - 1.0, PY0 + 1, PY1 - 1, DECK - 1.6, DECK - 0.9, "M_Isl_Metal")
pier.finish("Pier_East", top_mat="M_Isl_Paving")
railing("Railing_Pier_East", [(PX1 - 0.3, PY0 + 1, DECK), (PX1 - 0.3, PY1 - 0.3, DECK), (PX0 + 0.3, PY1 - 0.3, DECK)])
bol = B()
for y in (-4, 6, 16, 26):
    bol.cyl((PX1 - 0.9, y, DECK + 0.3), 0.22, 0.6, "M_Isl_Yellow", seg=12)
    bol.cyl((PX1 - 0.9, y, DECK + 0.64), 0.3, 0.1, "M_Isl_Yellow", seg=12)
bol.finish("Bollards_Pier")

cr = B()
cx, cy = 19.5, 30.0
cr.cyl((cx, cy, DECK + 0.5), 1.0, 1.0, "M_Isl_Metal", seg=16)
cr.box((cx, cy, DECK + 1.6), (1.8, 2.2, 1.6), "M_Isl_Yellow")
cr.box((cx + 0.55, cy - 0.5, DECK + 1.85), (0.7, 1.0, 0.9), "M_Isl_Window")
cr.seg((cx, cy + 0.5, DECK + 2.2), (cx - 5.5, cy + 4.5, DECK + 7.5), 0.22, "M_Isl_Yellow", seg=8)
cr.seg((cx, cy - 0.6, DECK + 2.0), (cx - 1.0, cy + 0.2, DECK + 4.4), 0.12, "M_Isl_Yellow", seg=6)
cr.finish("Crane_Pier")
cb = B()
cb.seg((cx - 5.5, cy + 4.5, DECK + 7.4), (cx - 5.5, cy + 4.5, DECK + 3.0), 0.025, "M_Isl_Black", seg=4)
cb.box((cx - 5.5, cy + 4.5, DECK + 2.9), (0.25, 0.25, 0.3), "M_Isl_Metal")
cb.finish("NC_Crane_Pier_Cable")

# =================================================================== gantry crane over the launch pool
g = B()
GY = 9.0
for sx in (-1, 1):
    x = sx * 6.6
    for dy in (-1.6, 1.6):
        g.seg((x, GY + dy, DECK), (x, GY + dy * 0.35, DECK + 12.0), 0.32, "M_Isl_Yellow", seg=4)
    g.boxr(x - 0.5, x + 0.5, GY - 2.2, GY + 2.2, DECK, DECK + 0.6, "M_Isl_Yellow")
    g.seg((x, GY - 1.2, DECK + 4.5), (x, GY + 1.2, DECK + 4.5), 0.14, "M_Isl_Yellow", seg=4)
g.boxr(-7.4, 7.4, GY - 0.75, GY + 0.75, DECK + 11.6, DECK + 13.0, "M_Isl_Yellow")
g.boxr(-7.4, 7.4, GY - 0.78, GY + 0.78, DECK + 12.2, DECK + 12.4, "M_Sub_Hazard")
g.boxr(-1.4, 1.4, GY - 1.0, GY + 1.0, DECK + 10.8, DECK + 11.6, "M_Isl_Metal")
g.box((6.6, GY - 1.0, DECK + 2.0), (0.5, 0.4, 0.7), "M_Isl_Metal")                    # control box
g.finish("Gantry_Crane")
ch = B()
for dx in (-0.6, 0.6):
    ch.seg((dx, GY, DECK + 10.8), (dx * 0.4, GY, DECK + 6.6), 0.05, "M_Isl_Black", seg=4)
ch.box((0, GY, DECK + 6.4), (1.6, 0.5, 0.35), "M_Isl_Yellow")
ch.cyl((0, GY, DECK + 5.95), 0.25, 0.5, "M_Isl_Metal", seg=8)
ch.finish("NC_Gantry_Chains")

# =================================================================== sub hangar (arched roof)
HX0, HX1, HY0, HY1 = -36.0, -18.0, -34.5, -15.5
HCX, HW = (HX0 + HX1) / 2, (HX1 - HX0) / 2
WALL_H = 2.6
ARCH_Z = DECK + WALL_H
DOOR_W, DOOR_H = 10.0, 6.4
h = B()
T = 0.35
# side walls
h.boxr(HX0, HX0 + T, HY0, HY1, DECK, ARCH_Z, "M_Isl_Wall")
h.boxr(HX1 - T, HX1, HY0, HY1, DECK, ARCH_Z, "M_Isl_Wall")
# arched roof shell
N = 24
for k in range(N):
    a0, a1 = pi * k / N, pi * (k + 1) / N
    pts = [(HCX + cos(a0) * HW, ARCH_Z + sin(a0) * HW), (HCX + cos(a1) * HW, ARCH_Z + sin(a1) * HW),
           (HCX + cos(a1) * (HW - T), ARCH_Z + sin(a1) * (HW - T)), (HCX + cos(a0) * (HW - T), ARCH_Z + sin(a0) * (HW - T))]
    h.prism_xz(pts, HY0 - 0.25, HY1 + 0.25, "M_Isl_Roof")
# roof ribs
for y in (HY0 + 0.2, HY1 - 0.2, -25):
    for k in range(N):
        a0, a1 = pi * k / N, pi * (k + 1) / N
        pts = [(HCX + cos(a0) * (HW + 0.12), ARCH_Z + sin(a0) * (HW + 0.12)), (HCX + cos(a1) * (HW + 0.12), ARCH_Z + sin(a1) * (HW + 0.12)),
               (HCX + cos(a1) * HW, ARCH_Z + sin(a1) * HW), (HCX + cos(a0) * HW, ARCH_Z + sin(a0) * HW)]
        h.prism_xz(pts, y - 0.2, y + 0.2, "M_Isl_Metal")


def arch_z(x):
    dx = (x - HCX) / (HW - T)
    return ARCH_Z + (HW - T) * math.sqrt(max(0.0, 1 - min(1.0, dx * dx)))


def gable(y0, y1, door):
    xs = sorted(set([HX0 + T + (HX1 - HX0 - 2 * T) * k / 20 for k in range(21)] +
                    ([HCX - DOOR_W / 2, HCX + DOOR_W / 2] if door else [])))
    for xa, xb in zip(xs[:-1], xs[1:]):
        mid = (xa + xb) / 2
        zb = DECK + DOOR_H if door and HCX - DOOR_W / 2 <= mid <= HCX + DOOR_W / 2 else DECK
        h.prism_xz([(xa, zb), (xb, zb), (xb, arch_z(xb)), (xa, arch_z(xa))], y0, y1, "M_Isl_Wall")


gable(HY1 - T, HY1, True)
gable(HY0, HY0 + T, False)
# yellow band and door frame
for x0, x1 in ((HX0 - 0.03, HCX - DOOR_W / 2), (HCX + DOOR_W / 2, HX1 + 0.03)):
    h.boxr(x0, x1, HY1 - 0.02, HY1 + 0.05, DECK + 0.2, DECK + 0.75, "M_Isl_Yellow")
for x in (HX0 - 0.03, HX1 - 0.02):
    h.boxr(x, x + 0.05, HY0, HY1, DECK + 0.2, DECK + 0.75, "M_Isl_Yellow")
h.boxr(HCX - DOOR_W / 2 - 0.35, HCX - DOOR_W / 2, HY1 - 0.1, HY1 + 0.25, DECK, DECK + DOOR_H + 0.35, "M_Isl_Metal")
h.boxr(HCX + DOOR_W / 2, HCX + DOOR_W / 2 + 0.35, HY1 - 0.1, HY1 + 0.25, DECK, DECK + DOOR_H + 0.35, "M_Isl_Metal")
h.boxr(HCX - DOOR_W / 2 - 0.35, HCX + DOOR_W / 2 + 0.35, HY1 - 0.1, HY1 + 0.25, DECK + DOOR_H, DECK + DOOR_H + 0.4, "M_Isl_Metal")
# rolled-up shutter box above the door
h.boxr(HCX - DOOR_W / 2, HCX + DOOR_W / 2, HY1 - 0.9, HY1 - 0.1, DECK + DOOR_H - 0.2, DECK + DOOR_H + 0.4, "M_Isl_Metal")
h.finish("Hangar")

# submarine emblem on the gable (flat silhouette)
em = B()
ey, ez = HY1 + 0.04, DECK + DOOR_H + 3.4
body = [(HCX + cos(t) * 4.0, ez + sin(t) * 1.25) for t in [2 * pi * k / 28 for k in range(28)]]
em.prism_xz(body, ey, ey + 0.05, "M_Isl_Emblem")
em.prism_xz([(HCX - 0.6, ez + 0.9), (HCX + 1.4, ez + 0.9), (HCX + 1.1, ez + 2.1), (HCX - 0.3, ez + 2.1)], ey, ey + 0.05, "M_Isl_Emblem")
em.prism_xz([(HCX + 0.4, ez + 2.0), (HCX + 0.55, ez + 2.0), (HCX + 0.55, ez + 2.8), (HCX + 0.4, ez + 2.8)], ey, ey + 0.05, "M_Isl_Emblem")
em.prism_xz([(HCX - 3.7, ez), (HCX - 5.3, ez + 1.2), (HCX - 5.0, ez), (HCX - 5.3, ez - 1.2)], ey, ey + 0.05, "M_Isl_Emblem")
for k in range(3):
    em.cyl((HCX + 1.6 - k * 1.3, ey + 0.06, ez + 0.1), 0.28, 0.03, "M_Isl_Wall", d=(0, 1, 0), seg=12)
em.finish("NC_Hangar_Emblem")

# hangar fittings: roof unit, vents, wall lamps, pipes
hf = B()
hf.boxr(HCX - 2.2, HCX + 2.2, -27.5, -22.5, ARCH_Z + HW - 0.6, ARCH_Z + HW + 1.4, "M_Isl_Concrete")
hf.boxr(HCX - 1.6, HCX + 1.6, -27.0, -26.2, ARCH_Z + HW + 1.4, ARCH_Z + HW + 1.9, "M_Isl_Metal")
for x, y in ((HCX - 5, -30), (HCX + 5, -20)):
    hf.cyl((x, y, arch_z(x) + 1.0), 0.35, 1.4, "M_Isl_Metal", seg=10)
    hf.cyl((x, y, arch_z(x) + 1.8), 0.55, 0.25, "M_Isl_Metal", seg=10)
for x in (HCX - DOOR_W / 2 - 1.4, HCX + DOOR_W / 2 + 1.4):
    hf.box((x, HY1 + 0.25, DECK + 3.8), (0.8, 0.4, 0.3), "M_Isl_Metal")
    hf.box((x, HY1 + 0.3, DECK + 3.62), (0.7, 0.32, 0.06), "M_Isl_Lamp")
hf.seg((HX0 - 0.4, -30, DECK), (HX0 - 0.4, -30, ARCH_Z + 1.5), 0.2, "M_Isl_Metal")
hf.seg((HX0 - 0.4, -30, ARCH_Z + 1.5), (HX0 + 1.2, -30, ARCH_Z + 4.5), 0.2, "M_Isl_Metal")
hf.seg((HX0 - 0.4, -20, DECK + 1.2), (HX0 - 0.4, -20, ARCH_Z + 0.8), 0.15, "M_Isl_Metal")
hf.finish("Hangar_Fittings")
for k, x in enumerate((HCX - DOOR_W / 2 - 1.4, HCX + DOOR_W / 2 + 1.4)):
    empty(f"L_Lamp_HangarDoor_{k}", (x, HY1 + 0.9, DECK + 3.4))

# hangar interior: benches, shelves, crates, ceiling lamps
hi = B()
for y in (-32.6, -28.6):
    hi.boxr(HX0 + 0.5, HX0 + 1.3, y, y + 3.2, DECK, DECK + 2.4, "M_Isl_Metal")         # shelving
    for z in (DECK + 0.1, DECK + 1.05, DECK + 2.0):
        hi.boxr(HX0 + 0.45, HX0 + 1.35, y, y + 3.2, z, z + 0.06, "M_Isl_MetalLight")
    for k in range(3):
        hi.box((HX0 + 0.9, y + 0.6 + k * 1.0, DECK + 1.35), (0.6, 0.7, 0.5), "M_Isl_Wood")
hi.boxr(HX1 - 1.4, HX1 - 0.5, -33, -24, DECK, DECK + 0.95, "M_Isl_Metal")              # workbench
hi.boxr(HX1 - 1.45, HX1 - 0.45, -33, -24, DECK + 0.95, DECK + 1.02, "M_Isl_Wood")
for k in range(4):
    hi.box((HX1 - 0.9, -32 + k * 2.2, DECK + 1.2), (0.5, 0.7, 0.35), "M_Isl_Red" if k % 2 else "M_Isl_Metal")
hi.boxr(HX1 - 0.4, HX1 - 0.36, -33, -24, DECK + 1.3, DECK + 2.6, "M_Isl_MetalLight")      # tool wall
for k in range(8):
    hi.box((HX1 - 0.45, -32.6 + k * 1.1, DECK + 2.0), (0.06, 0.1, 0.6), "M_Isl_Metal")
# spare propeller on a stand + parts
hi.cyl((HCX - 2, -30.5, DECK + 0.4), 0.9, 0.8, "M_Isl_Metal", seg=8)
hi.cyl((HCX - 2, -30.5, DECK + 1.9), 0.35, 2.2, "M_Isl_Yellow", d=(0, 1, 0), seg=12)
for k in range(4):
    a = k * pi / 2 + 0.4
    hi.box((HCX - 2 + cos(a) * 0.9, -30.5, DECK + 1.9 + sin(a) * 0.9), (0.5, 0.12, 1.4), "M_Isl_Yellow", rz=0)
for x, y, s in ((HCX + 3, -31.5, 1.2), (HCX + 4.4, -31.5, 1.0), (HCX + 3.6, -31.5, 0.8), (HCX + 1.5, -21, 0.9)):
    hi.box((x, y, DECK + s / 2 + (1.0 if s == 0.8 else 0)), (s, s, s), "M_Isl_Wood")
hi.finish("Hangar_Interior")
li = B()
for y in (-31, -25, -19):
    li.box((HCX, y, ARCH_Z + HW - 1.0), (0.5, 1.6, 0.12), "M_Isl_Lamp")
    li.seg((HCX, y, ARCH_Z + HW - 0.95), (HCX, y, ARCH_Z + HW - T), 0.02, "M_Isl_Black", seg=4)
li.finish("NC_Hangar_Lamps")
for k, y in enumerate((-31, -25, -19)):
    empty(f"L_Inner_Hangar_{k}", (HCX, y, ARCH_Z + HW - 1.4))

# fuel tanks west of the hangar
ft = B()
for k, y in enumerate((-10.5, -4.5)):
    x = -41.0
    ft.cyl((x, y, DECK + 3.0), 2.3, 6.0, "M_Isl_White", seg=24)
    ft.sphere((x, y, DECK + 6.0), 2.3, "M_Isl_White", u=24, v=12, scale=(1, 1, 0.35))
    ft.cyl((x, y, DECK + 2.6), 2.33, 1.0, "M_Isl_Yellow", seg=24)
    ft.cyl((x, y, DECK + 0.3), 2.5, 0.6, "M_Isl_ConcreteDark", seg=24)
    ft.seg((x + 2.35, y + 0.5, DECK + 0.6), (x + 2.35, y + 0.5, DECK + 6.0), 0.04, "M_Isl_Metal", seg=4)
    ft.seg((x + 2.35, y - 0.5, DECK + 0.6), (x + 2.35, y - 0.5, DECK + 6.0), 0.04, "M_Isl_Metal", seg=4)
    ft.seg((x + 2.0, y, DECK + 1.0), (HX0, y if y > -15 else -16, DECK + 1.0), 0.14, "M_Isl_Metal", seg=8)
ft.seg((HX0 - 5.3, -4.5, DECK + 1.0), (HX0 - 5.3, -16.5, DECK + 1.0), 0.14, "M_Isl_Metal", seg=8)
ft.seg((HX0 - 5.3, -16.5, DECK + 1.0), (HX0 - 0.2, -16.5, DECK + 1.0), 0.14, "M_Isl_Metal", seg=8)
ft.finish("Fuel_Tanks")

# =================================================================== dive-gear building (two storeys, open gear bay)
GX0, GX1, GY0, GY1 = -13.0, 2.0, -34.5, -22.5
GH = 7.2
gb = B()
WT = 0.3
BAY0, BAY1, BAY_H = -10.0, -2.0, 3.6
gb.boxr(GX0, GX1, GY0, GY0 + WT, DECK, DECK + GH, "M_Isl_Wall")                          # back
gb.boxr(GX0, GX0 + WT, GY0, GY1, DECK, DECK + GH, "M_Isl_Wall")                          # sides
gb.boxr(GX1 - WT, GX1, GY0, GY1, DECK, DECK + GH, "M_Isl_Wall")
gb.boxr(GX0, BAY0, GY1 - WT, GY1, DECK, DECK + GH, "M_Isl_Wall")                         # front with the open bay
gb.boxr(BAY1, GX1, GY1 - WT, GY1, DECK, DECK + GH, "M_Isl_Wall")
gb.boxr(BAY0, BAY1, GY1 - WT, GY1, DECK + BAY_H, DECK + GH, "M_Isl_Wall")
gb.boxr(GX0 + WT, GX1 - WT, GY0 + WT, GY1 - WT, DECK + BAY_H + 0.2, DECK + BAY_H + 0.45, "M_Isl_Concrete")   # upper floor
gb.boxr(GX0 - 0.15, GX1 + 0.15, GY0 - 0.15, GY1 + 0.15, DECK + GH, DECK + GH + 0.35, "M_Isl_ConcreteDark")  # roof slab
gb.boxr(GX0 - 0.03, BAY0 - 0.3, GY1 - 0.02, GY1 + 0.04, DECK + 0.2, DECK + 0.75, "M_Isl_Yellow")
gb.boxr(BAY1 + 0.3, GX1 + 0.03, GY1 - 0.02, GY1 + 0.04, DECK + 0.2, DECK + 0.75, "M_Isl_Yellow")
gb.boxr(BAY0 - 0.3, BAY0, GY1 - 0.1, GY1 + 0.2, DECK, DECK + BAY_H + 0.3, "M_Isl_Metal")
gb.boxr(BAY1, BAY1 + 0.3, GY1 - 0.1, GY1 + 0.2, DECK, DECK + BAY_H + 0.3, "M_Isl_Metal")
gb.boxr(BAY0 - 0.3, BAY1 + 0.3, GY1 - 0.1, GY1 + 0.2, DECK + BAY_H, DECK + BAY_H + 0.3, "M_Isl_Metal")
# rooftop box, railing posts, ventilation
gb.boxr(-9.5, -4.5, -33.5, -29.5, DECK + GH + 0.35, DECK + GH + 2.4, "M_Isl_Wall")
gb.boxr(-9.7, -4.3, -33.7, -29.3, DECK + GH + 2.4, DECK + GH + 2.6, "M_Isl_ConcreteDark")
gb.cyl((-1.0, -31.0, DECK + GH + 0.9), 0.5, 1.1, "M_Isl_Metal", seg=10)
gb.cyl((-1.0, -31.0, DECK + GH + 1.5), 0.75, 0.2, "M_Isl_Metal", seg=10)
gb.finish("Gear_Building")
railing("Railing_Gear_Roof", [(GX0 + 0.2, GY0 + 0.2, DECK + GH + 0.35), (GX1 - 0.2, GY0 + 0.2, DECK + GH + 0.35),
                              (GX1 - 0.2, GY1 - 0.2, DECK + GH + 0.35), (GX0 + 0.2, GY1 - 0.2, DECK + GH + 0.35)], closed=True)
# windows + wall lamps + diving-mask emblem
gw = B()
for x in (GX0 + 1.4, GX1 - 2.2):
    gw.box((x, GY1 + 0.03, DECK + 5.6), (1.6, 0.06, 1.0), "M_Isl_Window")
    gw.box((x, GY1 + 0.03, DECK + 1.8), (1.4, 0.06, 0.9), "M_Isl_Window")
for x in (BAY0 - 0.9, BAY1 + 0.9):
    gw.box((x, GY1 + 0.2, DECK + 3.0), (0.7, 0.35, 0.25), "M_Isl_Metal")
    gw.box((x, GY1 + 0.25, DECK + 2.85), (0.6, 0.28, 0.05), "M_Isl_Lamp")
mx, mz, my = (BAY0 + BAY1) / 2, DECK + 5.5, GY1 + 0.05
for sx in (-1, 1):
    lens = [(mx + sx * 0.95 + cos(t) * 0.8, mz + sin(t) * 0.65) for t in [2 * pi * k / 20 for k in range(20)]]
    gw.prism_xz(lens, my, my + 0.05, "M_Isl_Emblem")
    lens_in = [(mx + sx * 0.95 + cos(t) * 0.55, mz + sin(t) * 0.42) for t in [2 * pi * k / 20 for k in range(20)]]
    gw.prism_xz(lens_in, my + 0.05, my + 0.08, "M_Isl_Wall")
gw.box((mx, my + 0.03, mz - 0.05), (0.5, 0.05, 0.35), "M_Isl_Emblem")
gw.box((mx, my + 0.03, mz + 0.2), (3.9, 0.05, 0.18), "M_Isl_Emblem")
gw.finish("NC_Gear_Windows")
for k, x in enumerate((BAY0 - 0.9, BAY1 + 0.9)):
    empty(f"L_Lamp_GearBay_{k}", (x, GY1 + 0.8, DECK + 2.6))
empty("L_Inner_GearBay", ((BAY0 + BAY1) / 2, -27.5, DECK + 3.0))
empty("L_Window_Gear_0", (GX0 + 1.4, GY1 + 1.0, DECK + 5.6))

# the gear bay: suits on a rack, tank racks, bench
gs = B()
gs.seg((BAY0 + 0.6, GY0 + 0.9, DECK + 2.55), (BAY1 - 0.6, GY0 + 0.9, DECK + 2.55), 0.04, "M_Isl_MetalLight", seg=6)
for k in range(5):
    x = BAY0 + 1.2 + k * 1.4
    y = GY0 + 1.05
    gs.seg((x, y - 0.1, DECK + 2.55), (x, y, DECK + 2.25), 0.02, "M_Isl_Metal", seg=4)
    gs.sphere((x, y, DECK + 1.75), 0.32, "M_Isl_Suit", u=10, v=8, scale=(1.05, 0.7, 1.5))        # torso
    gs.sphere((x, y, DECK + 2.3), 0.2, "M_Isl_Suit", u=10, v=8)                                  # hood
    for sx in (-1, 1):
        gs.seg((x + sx * 0.34, y, DECK + 2.0), (x + sx * 0.42, y, DECK + 1.3), 0.1, "M_Isl_Suit", seg=8)
        gs.seg((x + sx * 0.14, y, DECK + 1.3), (x + sx * 0.16, y, DECK + 0.55), 0.12, "M_Isl_Suit", seg=8)
    gs.box((x, y + 0.2, DECK + 1.8), (0.5, 0.05, 0.08), "M_Isl_Yellow")
gs.boxr(BAY0 + 0.5, BAY1 - 0.5, GY1 - 3.0, GY1 - 2.5, DECK, DECK + 0.45, "M_Isl_Wood")               # bench
gs.boxr(BAY0 + 0.5, BAY0 + 0.7, GY1 - 3.0, GY1 - 2.5, DECK, DECK + 0.45, "M_Isl_Metal")
gs.boxr(BAY1 - 0.7, BAY1 - 0.5, GY1 - 3.0, GY1 - 2.5, DECK, DECK + 0.45, "M_Isl_Metal")


def tank_rack(b, x0, y, n, facing_y=True):
    b.boxr(x0 - 0.2, x0 + n * 0.32 + 0.0, y - 0.25, y + 0.25, DECK, DECK + 0.08, "M_Isl_Metal")
    b.boxr(x0 - 0.2, x0 + n * 0.32 + 0.0, y - 0.28, y - 0.24, DECK + 0.4, DECK + 0.48, "M_Isl_Metal")
    for k in range(n):
        x = x0 + k * 0.32 + 0.06
        b.cyl((x, y, DECK + 0.42), 0.13, 0.7, "M_Isl_Yellow", seg=12)
        b.sphere((x, y, DECK + 0.77), 0.13, "M_Isl_Yellow", u=12, v=6, scale=(1, 1, 0.5))
        b.cyl((x, y, DECK + 0.88), 0.04, 0.12, "M_Isl_Black", seg=6)


tank_rack(gs, BAY1 + 1.0, GY1 + 0.7, 6)
tank_rack(gs, GX0 + 0.8, GY1 + 0.7, 5)
tank_rack(gs, BAY0 + 0.9, GY0 + 2.3, 7)
gs.finish("Gear_Bay_Props")

# =================================================================== gear tent (canopy, tables, crates; the tool table)
TX0, TX1, TY0, TY1 = 5.5, 14.5, -31.0, -23.5
tn = B()
for x in (TX0, TX1):
    for y in (TY0, TY1):
        tn.seg((x, y, DECK), (x, y, DECK + (3.0 if y == TY1 else 3.6)), 0.08, "M_Isl_Metal", seg=8)
tn.prism_xz([(TX0 - 0.6, DECK + 3.0), (TX1 + 0.6, DECK + 3.0), (TX1 + 0.6, DECK + 3.12), (TX0 - 0.6, DECK + 3.12)], TY1 + 0.6, TY1 + 0.6 + 0.01, "M_Isl_Fabric")
# sloped canvas: a thin quad prism from front (low) to back (high)
cv = [tn.bm.verts.new(p) for p in ((TX0 - 0.6, TY1 + 0.7, DECK + 2.95), (TX1 + 0.6, TY1 + 0.7, DECK + 2.95),
                                     (TX1 + 0.6, TY0 - 0.5, DECK + 3.75), (TX0 - 0.6, TY0 - 0.5, DECK + 3.75))]
cv2 = [tn.bm.verts.new(v.co + Vector((0, 0, 0.08))) for v in cv]
tn.bm.faces.new(cv[::-1]); tn.bm.faces.new(cv2)
for k in range(4):
    tn.bm.faces.new((cv[k], cv[(k + 1) % 4], cv2[(k + 1) % 4], cv2[k]))
tn.tag(cv + cv2, "M_Isl_Fabric")
tn.finish("Gear_Tent")


def table(b, x0, x1, y0, y1, h=0.92):
    b.boxr(x0, x1, y0, y1, DECK + h - 0.06, DECK + h, "M_Isl_Wood")
    for x in (x0 + 0.1, x1 - 0.1):
        for y in (y0 + 0.1, y1 - 0.1):
            b.boxr(x - 0.04, x + 0.04, y - 0.04, y + 0.04, DECK, DECK + h - 0.06, "M_Isl_Metal")


tt = B()
table(tt, TX0 + 0.6, TX0 + 3.4, TY0 + 1.0, TY0 + 2.0)
table(tt, TX1 - 3.6, TX1 - 0.6, TY0 + 1.0, TY0 + 2.0)
for x, y, s in ((TX0 + 1.1, TY0 + 1.5, 0.5), (TX0 + 1.8, TY0 + 1.5, 0.4), (TX1 - 1.2, TY0 + 1.5, 0.55)):
    tt.box((x, y, DECK + 0.92 + s / 2), (s, s * 0.8, s), "M_Isl_Wood")
for x, y in ((TX1 - 0.7, TY1 - 0.9), (TX1 - 1.6, TY1 - 0.9)):
    tt.box((x, y, DECK + 0.35), (0.8, 0.7, 0.7), "M_Isl_Metal")
    tt.box((x, y, DECK + 0.35), (0.82, 0.18, 0.72), "M_Isl_Yellow")
tt.finish("Gear_Tent_Props")
tool = B()
table(tool, TX0 + 3.8, TX0 + 5.6, TY1 - 1.6, TY1 - 0.6)
tool.finish("Tool_Table")
empty("SP_Tool_Table_Top", (TX0 + 4.7, TY1 - 1.1, DECK + 0.92))
empty("L_Inner_Tent", ((TX0 + TX1) / 2, (TY0 + TY1) / 2, DECK + 2.7))

# =================================================================== crates and cases around the dock
cc = B()


def case(x, y, w, d, hgt, rz=0.0, mat="M_Isl_Metal"):
    cc.box((x, y, DECK + hgt / 2), (w, d, hgt), mat, rz=rz)
    cc.box((x, y, DECK + hgt / 2), (w + 0.04, d * 0.2, hgt + 0.04), "M_Isl_Yellow", rz=rz)
    cc.box((x, y, DECK + hgt + 0.03), (w * 0.4, d * 0.5, 0.06), "M_Isl_Black", rz=rz)


case(-31.0, -11.0, 2.4, 1.4, 1.3, 0.05)
case(-31.0, -8.8, 1.8, 1.3, 1.1, -0.04)
case(-27.5, -10.4, 1.4, 1.2, 0.9, 0.3, "M_Isl_Wood")
case(-12.0, 4.0, 2.2, 1.3, 1.2, 0.0)
case(-12.2, 7.0, 1.4, 1.1, 0.9, 0.2, "M_Isl_Wood")
case(-13.0, -12.0, 1.6, 1.2, 1.0, 0.1)
case(10.5, 10.0, 2.0, 1.4, 1.1, 1.57)
case(11.0, 13.0, 1.2, 1.2, 0.8, 1.2, "M_Isl_Wood")
case(12.5, -14.0, 1.8, 1.3, 1.2, 0.0)
case(-20.0, 15.5, 2.0, 1.3, 1.2, 0.0)
cc.finish("Cases")

# =================================================================== lamp posts
lp = B()
LAMPS = [(-8.2, -10), (-8.2, 6), (8.4, -6), (8.4, 10), (-8.2, 17.6), (8.4, 17.6), (-26, -9), (-38, 12), (2.0, -17.5),
         (20.6, 2.0), (20.6, 20.0), (14.2, -18.5)]
for k, (x, y) in enumerate(LAMPS):
    lp.cyl((x, y, DECK + 0.15), 0.25, 0.3, "M_Isl_Metal", seg=10)
    lp.cyl((x, y, DECK + 2.3), 0.08, 4.3, "M_Isl_Metal", seg=8)
    lp.box((x, y, DECK + 4.5), (0.55, 0.55, 0.25), "M_Isl_Metal")
    lp.box((x, y, DECK + 4.32), (0.42, 0.42, 0.1), "M_Isl_Lamp")
    empty(f"L_Lamp_Post_{k}", (x, y, DECK + 4.0))
lp.finish("Lamp_Posts")

# =================================================================== radio tower
rt = B()
RX, RY, RH = -40.5, -27.0, 17.0
base = 2.0
legs = []
for sx in (-1, 1):
    for sy in (-1, 1):
        a = Vector((RX + sx * base, RY + sy * base, DECK))
        b2 = Vector((RX + sx * 0.8, RY + sy * 0.8, DECK + RH))
        rt.seg(a, b2, 0.1, "M_Isl_Metal", seg=6)
        legs.append((a, b2))
for k in range(6):
    t0, t1 = k / 6, (k + 1) / 6
    for i in range(4):
        a0, b0 = legs[i]
        a1, b1 = legs[[1, 3, 0, 2][i]]
        p0, p1 = a0.lerp(b0, t0), a1.lerp(b1, t1)
        rt.seg(p0, p1, 0.04, "M_Isl_Metal", seg=4)
        rt.seg(a0.lerp(b0, t1), a1.lerp(b1, t1), 0.04, "M_Isl_Metal", seg=4)
rt.boxr(RX - 1.6, RX + 1.6, RY - 1.6, RY + 1.6, DECK + RH - 3.2, DECK + RH, "M_Isl_ConcreteDark")
rt.boxr(RX - 1.8, RX + 1.8, RY - 1.8, RY + 1.8, DECK + RH, DECK + RH + 0.25, "M_Isl_Metal")
rt.box((RX, RY + 1.62, DECK + RH - 1.6), (1.8, 0.05, 0.8), "M_Isl_Window")
rt.cyl((RX + 0.6, RY, DECK + RH + 3.0), 0.08, 6.0, "M_Isl_Metal", seg=6)
rt.cyl((RX - 0.7, RY - 0.5, DECK + RH + 1.5), 0.06, 3.0, "M_Isl_Metal", seg=6)
dish_c = Vector((RX - 0.6, RY + 0.6, DECK + RH + 1.6))
ddir = Vector((0.6, 0.9, 0.5)).normalized()
rt.cyl(dish_c, 1.5, 0.45, "M_Isl_MetalLight", d=ddir, seg=20, r2=0.35)
rt.seg(dish_c, dish_c + ddir * 1.2, 0.04, "M_Isl_Metal", seg=4)
rt.seg(dish_c - ddir * 0.3, dish_c - ddir * 0.3 - Vector((0, 0, 1.4)), 0.12, "M_Isl_Metal", seg=6)
rt.sphere((RX + 0.6, RY, DECK + RH + 6.1), 0.16, "M_Isl_RedLight", u=10, v=6)
rt.finish("Radio_Tower")
empty("L_Red_RadioTower", (RX + 0.6, RY, DECK + RH + 6.4))
empty("L_Window_Radio", (RX, RY + 2.4, DECK + RH - 1.6))

# =================================================================== stairs up the cliff to the helipad
st = B()
RISE, RUN, NSTEP, SW = 0.2, 0.3, 40, 1.6
F1Y0, F1Y1 = -35.0, -33.4           # flight 1 runs +X
F2Y0, F2Y1 = -37.2, -35.6           # flight 2 runs -X, behind it
SX0 = 6.0
LX0, LX1 = SX0 + NSTEP * RUN, SX0 + NSTEP * RUN + 2.4      # mid landing
z_mid = DECK + NSTEP * RISE


def stair_flight(x_start, direction, y0, y1, z0, n):
    for k in range(n):
        x = x_start + direction * k * RUN
        xa, xb = sorted((x, x + direction * RUN))
        zt = z0 + (k + 1) * RISE
        st.boxr(xa, xb, y0, y1, zt - 0.12, zt, "M_Isl_Metal")
    # stringers
    xa = x_start; xb = x_start + direction * n * RUN
    for y in (y0, y1):
        st.seg((xa, y, z0 - 0.15), (xb, y, z0 + n * RISE - 0.15), 0.09, "M_Isl_Yellow", seg=4)


stair_flight(SX0, +1, F1Y0, F1Y1, DECK, NSTEP)
st.boxr(LX0, LX1, F2Y0, F1Y1, z_mid - 0.15, z_mid, "M_Isl_Metal")                            # mid landing
stair_flight(LX0, -1, F2Y0, F2Y1, z_mid, NSTEP)
z_top = z_mid + NSTEP * RISE
st.boxr(SX0 - 3.0, SX0, F2Y0 - 1.6, F2Y1, z_top - 0.15, z_top, "M_Isl_Metal")                 # top landing onto the plateau
# support posts
for x in (SX0 + 4, SX0 + 8, LX0 - 0.2, LX1 - 0.2):
    zt = DECK + (x - SX0) / RUN * RISE if x < LX0 else z_mid
    zt = min(zt, z_mid)
    st.seg((x, F1Y1 - 0.1, DECK), (x, F1Y1 - 0.1, zt - 0.1), 0.09, "M_Isl_Metal", seg=6)
for x in (SX0 + 3, SX0 + 7, LX0 - 2):
    zt = z_mid + (LX0 - x) / RUN * RISE
    st.seg((x, F2Y0 + 0.1, DECK), (x, F2Y0 + 0.1, zt - 0.1), 0.09, "M_Isl_Metal", seg=6)
st.finish("Cliff_Stairs")
# stair handrails
railing("Railing_Stairs_1", [(SX0, F1Y1 - 0.05, DECK), (LX0, F1Y1 - 0.05, z_mid)], post_every=2.4)
railing("Railing_Stairs_Landing", [(LX0, F1Y1 - 0.05, z_mid), (LX1 - 0.05, F1Y1 - 0.05, z_mid), (LX1 - 0.05, F2Y0 + 0.05, z_mid)])
railing("Railing_Stairs_2", [(LX0, F2Y1 + 0.05, z_mid), (SX0, F2Y1 + 0.05, z_top)], post_every=2.4)
railing("Railing_Stairs_Top", [(SX0 - 3.0, F2Y1 + 0.05, z_top), (SX0, F2Y1 + 0.05, z_top)])

# =================================================================== helipad, wind sock, lighthouse (on the plateau)
HPX, HPY, HPR = -8.0, -62.0, 10.0
hp = B()
hp.cyl((HPX, HPY, TOP + 0.12), HPR, 0.24, "M_Isl_ConcreteDark", seg=48)
ring_o = [(HPX + cos(t) * (HPR - 1.0), HPY + sin(t) * (HPR - 1.0)) for t in [2 * pi * k / 48 for k in range(48)]]
ring_i = [(HPX + cos(t) * (HPR - 1.7), HPY + sin(t) * (HPR - 1.7)) for t in [2 * pi * k / 48 for k in range(48)]]
for k in range(48):
    k2 = (k + 1) % 48
    hp.prism_xy([ring_o[k], ring_o[k2], ring_i[k2], ring_i[k]], TOP + 0.24, TOP + 0.255, "M_Isl_Yellow")
for dx in (-1.6, 1.6):
    hp.boxr(HPX + dx - 0.4, HPX + dx + 0.4, HPY - 2.8, HPY + 2.8, TOP + 0.24, TOP + 0.26, "M_Isl_White")
hp.boxr(HPX - 1.6, HPX + 1.6, HPY - 0.4, HPY + 0.4, TOP + 0.24, TOP + 0.26, "M_Isl_White")
hp.finish("Helipad")
hl = B()
for k in range(12):
    t = 2 * pi * k / 12
    hl.box((HPX + cos(t) * (HPR - 0.3), HPY + sin(t) * (HPR - 0.3), TOP + 0.32), (0.22, 0.22, 0.14), "M_Isl_Lamp")
hl.finish("NC_Helipad_Lights")
for k in range(4):
    t = 2 * pi * k / 4 + pi / 4
    empty(f"L_Lamp_Helipad_{k}", (HPX + cos(t) * (HPR - 0.5), HPY + sin(t) * (HPR - 0.5), TOP + 0.9))
ws = B()
wx, wy = HPX + HPR + 2.0, HPY + 4.0
ws.seg((wx, wy, TOP), (wx, wy, TOP + 5.0), 0.06, "M_Isl_Metal", seg=6)
for k in range(4):
    r0, r1 = 0.45 - k * 0.08, 0.45 - (k + 1) * 0.08
    ws.cyl((wx - 0.4 - k * 0.45, wy + 0.1, TOP + 4.85 - k * 0.07), r0, 0.45, "M_Isl_Red" if k % 2 == 0 else "M_Isl_White",
           d=(-1, 0.2, -0.15), seg=12, r2=r1)
ws.finish("NC_Wind_Sock")

LHX, LHY = 27.0, -70.0
lh = B()
lh.cyl((LHX, LHY, TOP + 0.4), 3.6, 0.8, "M_Isl_ConcreteDark", seg=24)
bands = 6
H_L = 13.0
for k in range(bands):
    z0 = TOP + 0.8 + k * H_L / bands
    r0 = 2.8 - 0.7 * k / bands
    r1 = 2.8 - 0.7 * (k + 1) / bands
    lh.cyl((LHX, LHY, z0 + H_L / bands / 2), r0, H_L / bands, "M_Isl_Red" if k % 2 == 0 else "M_Isl_White", seg=24, r2=r1)
ztop = TOP + 0.8 + H_L
lh.cyl((LHX, LHY, ztop + 0.15), 2.9, 0.3, "M_Isl_Black", seg=24)                         # gallery deck
for k in range(16):
    t = 2 * pi * k / 16
    lh.seg((LHX + cos(t) * 2.75, LHY + sin(t) * 2.75, ztop + 0.3), (LHX + cos(t) * 2.75, LHY + sin(t) * 2.75, ztop + 1.2), 0.03, "M_Isl_Black", seg=4)
lh.cyl((LHX, LHY, ztop + 1.2), 2.78, 0.06, "M_Isl_Black", seg=24)
lh.cyl((LHX, LHY, ztop + 1.55), 1.5, 2.5, "M_Isl_Lantern", seg=16)
for k in range(8):
    t = 2 * pi * k / 8
    lh.seg((LHX + cos(t) * 1.52, LHY + sin(t) * 1.52, ztop + 0.3), (LHX + cos(t) * 1.52, LHY + sin(t) * 1.52, ztop + 2.8), 0.05, "M_Isl_Black", seg=4)
lh.cyl((LHX, LHY, ztop + 3.0), 1.75, 0.4, "M_Isl_Red", seg=16)
lh.cyl((LHX, LHY, ztop + 3.7), 1.6, 1.0, "M_Isl_Red", seg=16, r2=0.15)
lh.seg((LHX, LHY, ztop + 4.2), (LHX, LHY, ztop + 5.0), 0.05, "M_Isl_Black", seg=4)
lh.box((LHX, LHY - 2.75, TOP + 1.9), (1.1, 0.25, 2.0), "M_Isl_Metal")                    # door
lh.box((LHX + 1.9, LHY - 1.9, TOP + 6.0), (0.5, 0.1, 0.7), "M_Isl_Window", rz=-pi / 4)
lh.finish("Lighthouse")
empty("L_Beacon_Lighthouse", (LHX, LHY, ztop + 1.6))

# =================================================================== pine trees and bushes


def pine(b, x, y, z, s, seed):
    r = random.Random(seed)
    b.cyl((x, y, z + 0.7 * s), 0.22 * s, 1.4 * s, "M_Isl_Bark", seg=7)
    tiers = 3 if s < 1.3 else 4
    for k in range(tiers):
        zc = z + (1.2 + k * 1.35) * s
        rr = (1.9 - k * 0.38) * s
        hgt = 2.2 * s
        b.cyl((x, y, zc + hgt / 2), rr, hgt, "M_Isl_Pine" if k % 2 == 0 else "M_Isl_PineDark", seg=9, r2=0.05 * s)


def inside(pts, x, y):
    c = False
    n = len(pts)
    for i in range(n):
        x1, y1 = pts[i]; x2, y2 = pts[(i + 1) % n]
        if (y1 > y) != (y2 > y) and x < (x2 - x1) * (y - y1) / (y2 - y1) + x1:
            c = not c
    return c


trees = B()
bushes = B()
rr = random.Random(5)
spots = []


def clear_of(x, y):
    if (Vector((x, y)) - Vector((HPX, HPY))).length < HPR + 3.0: return False
    if (Vector((x, y)) - Vector((LHX, LHY))).length < 6.5: return False
    if -2 < x < 10 and -46 < y < -36: return False                      # stair top
    return all((Vector((x, y)) - Vector(s)).length > 4.2 for s in spots)


inner_plateau = offset_poly(outline(plateau_keys, 4.0, 1.1, 1, (0, 1, 2, 3)), -3.0)
k = 0
while k < 34:
    x, y = rr.uniform(-75, 44), rr.uniform(-106, -38)
    if not inside(inner_plateau, x, y) or not clear_of(x, y):
        continue
    spots.append((x, y))
    pine(trees, x, y, TOP - 0.1, rr.uniform(1.0, 1.6), k)
    k += 1
inner_terrace = offset_poly(outline(terrace_keys, 4.0, 1.0, 2, (1,)), -2.5)
k = 0
while k < 9:
    x, y = rr.uniform(-75, -45), rr.uniform(-40, 20)
    if not inside(inner_terrace, x, y) or not clear_of(x, y):
        continue
    spots.append((x, y))
    pine(trees, x, y, 9.5, rr.uniform(1.0, 1.4), 100 + k)
    k += 1
for x, y in ((24, -30), (28, -22)):
    pine(trees, x, y, 7.7, 1.1, int(x * y))
trees.finish("Pines", flat=True)
for k in range(60):
    pts = inner_plateau if k < 40 else inner_terrace
    for _ in range(40):
        x, y = rr.uniform(-80, 46), rr.uniform(-108, 22)
        if inside(pts, x, y) and clear_of(x, y):
            break
    z = TOP if k < 40 else 9.6
    s = rr.uniform(0.6, 1.3)
    bushes.sphere((x, y, z + 0.2 * s), 0.9 * s, "M_Isl_GrassDark" if k % 3 else "M_Isl_Pine", u=8, v=5, scale=(1.3, 1.0, 0.7))
bushes.finish("NC_Bushes", flat=True)

# =================================================================== buoys marking the way out
by = B()
for k, (x, y) in enumerate(((-13.0, 46.0), (13.0, 46.0), (-15.0, 92.0), (15.0, 92.0))):
    by.cyl((x, y, SEA + 0.25), 1.0, 1.4, "M_Isl_Yellow", seg=16, r2=0.8)
    by.cyl((x, y, SEA - 0.9), 0.7, 1.2, "M_Isl_Yellow", seg=16, r2=0.3)
    for t in range(4):
        a = t * pi / 2
        by.seg((x + cos(a) * 0.5, y + sin(a) * 0.5, SEA + 0.9), (x + cos(a) * 0.15, y + sin(a) * 0.15, SEA + 2.4), 0.05, "M_Isl_Black", seg=4)
    by.cyl((x, y, SEA + 2.5), 0.25, 0.25, "M_Isl_Black", seg=10)
    by.sphere((x, y, SEA + 2.75), 0.2, "M_Isl_RedLight" if x < 0 else "M_Isl_Lantern", u=10, v=6)
    empty(f"L_Red_Buoy_{k}" if x < 0 else f"L_Green_Buoy_{k}", (x, y, SEA + 3.1))
by.finish("Buoys")

# =================================================================== markers
empty("SP_Dock_Start", (8.0, -19.0, DECK + 0.02), rot_z=pi * 0.75)
empty("SP_Helipad", (HPX, HPY + 6.0, TOP + 0.3))
empty("SP_Hangar", (HCX, -20.0, DECK + 0.02))
empty("SP_Gear_Bay", ((BAY0 + BAY1) / 2, -26.0, DECK + 0.02))
empty("SP_Stairs_Top", (SX0 - 1.5, -38.5, z_top + 0.02))
empty("SP_Pool_Edge_E", (POOL_X + 0.9, 0.0, DECK + 0.1))
for k, (x, y) in enumerate(((-30, 4), (-20, -4), (14, 4), (-40, 4))):
    empty(f"L_Flood_{k}", (x, y, DECK + 0.1))

# =================================================================== export
for o in scene.objects:
    if o.type == "MESH":
        me = o.data
        me.validate()
# the open seafloor now comes from ArtSource/Underwater/build_underwater.py (the island's own seabed is still generated
# above so the random layout of everything after it stays the same, but it is not exported)
for n in ("Seabed", "Seabed_Rocks"):
    if n in bpy.data.objects:
        bpy.data.objects.remove(bpy.data.objects[n], do_unlink=True)
tris = sum(len(p.vertices) - 2 for o in scene.objects if o.type == "MESH" for p in o.data.polygons)
print("ISLAND OBJECTS", len(scene.objects), "TRIS", tris)
os.makedirs(OUT, exist_ok=True)
bpy.ops.export_scene.fbx(filepath=FBX, use_selection=False, object_types={"EMPTY", "MESH"}, apply_unit_scale=True,
                         apply_scale_options="FBX_SCALE_ALL", axis_forward="-Z", axis_up="Y", mesh_smooth_type="OFF",
                         use_tspace=True, add_leaf_bones=False, path_mode="AUTO", embed_textures=False,
                         bake_space_transform=False)
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(HERE, "Island.blend"))
print("EXPORTED", FBX)
