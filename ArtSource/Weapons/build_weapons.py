# Into The Abyss - hand-held dive weapons (cartoon style: worn yellow / grey / black with cyan glow parts).
# Run:  blender --background --factory-startup --python build_weapons.py
# Writes Assets/Art/Weapons/Weapons.fbx, Weapons.json (muzzle / off-hand points) and ArtSource/Weapons/Weapons.blend.
#
# Convention (Blender): the grip (where the right hand holds it) is at the origin, the barrel points along +Y, up is +Z.
# In Unity (bakeAxisConversion) that is: forward +Z, up +Y. Weapons.json gives points in Unity's local space.
import bpy, bmesh, json, math, os
from math import sin, cos, radians as rad, pi
from mathutils import Vector, Matrix

HERE = os.path.dirname(os.path.abspath(__file__))
PROJ = os.path.abspath(os.path.join(HERE, "..", ".."))
OUT = os.path.join(PROJ, "Assets", "Art", "Weapons")
FBX = os.path.join(OUT, "Weapons.fbx")

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene

MATDEF = {"M_Wpn_Yellow": "E0A41E", "M_Wpn_Grey": "B9B6AC", "M_Wpn_Dark": "33373D", "M_Wpn_Black": "17181B",
          "M_Wpn_Steel": "A3A8AD", "M_Wpn_Glow": "4FE6FF", "M_Wpn_Glass": "6FD8E8", "M_Wpn_Rope": "C9A53A"}
MATS = {}
for n, h in MATDEF.items():
    m = bpy.data.materials.new(n)
    m.use_nodes = True
    c = [int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)]
    m.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = tuple([x ** 2.2 for x in c] + [1.0])
    MATS[n] = m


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

    def box(self, c, s, m, rx=0.0, bevel=True):
        M = Matrix.Translation(Vector(c)) @ Matrix.Rotation(rad(rx), 4, "X") @ Matrix.Diagonal((*s, 1))
        before = set(self.bm.faces)
        r = bmesh.ops.create_cube(self.bm, size=1.0, matrix=M)
        verts = r["verts"]
        if bevel:
            edges = list({e for v in verts for e in v.link_edges})
            off = min(0.012, 0.22 * min(s))
            bmesh.ops.bevel(self.bm, geom=verts + edges, offset=off, segments=1, affect="EDGES", profile=0.5)
        i = self.mi(m)
        new = [f for f in self.bm.faces if f not in before]
        for f in new:
            f.material_index = i
        return list({v for f in new for v in f.verts})

    def boxr(self, x0, x1, y0, y1, z0, z1, m, **k):
        return self.box(((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2), (x1 - x0, y1 - y0, z1 - z0), m, **k)

    def cyl(self, c, r, depth, m, d=(0, 1, 0), seg=16, r2=None):
        d = Vector(d).normalized()
        M = Matrix.Translation(Vector(c)) @ Vector((0, 0, 1)).rotation_difference(d).to_matrix().to_4x4()
        res = bmesh.ops.create_cone(self.bm, cap_ends=True, segments=seg, radius1=r, radius2=r if r2 is None else r2, depth=depth, matrix=M)
        self.tag(res["verts"], m)
        return res["verts"]

    def seg(self, a, b, r, m, seg=8, r2=None):
        a, b = Vector(a), Vector(b)
        return self.cyl((a + b) / 2, r, (b - a).length, m, d=b - a, seg=seg, r2=r2)

    def sphere(self, c, r, m, u=16, v=10, scale=(1, 1, 1)):
        res = bmesh.ops.create_uvsphere(self.bm, u_segments=u, v_segments=v, radius=r,
                                        matrix=Matrix.Translation(Vector(c)) @ Matrix.Diagonal((*scale, 1)))
        self.tag(res["verts"], m)
        return res["verts"]

    def torus(self, c, R, r, m, axis=(0, 1, 0), seg=16, seg2=6):
        axis = Vector(axis).normalized()
        rot = Vector((0, 0, 1)).rotation_difference(axis).to_matrix()
        rings = []
        for i in range(seg):
            a = i * 2 * pi / seg
            ring = []
            for j in range(seg2):
                b = j * 2 * pi / seg2
                p = Vector(((R + r * cos(b)) * cos(a), (R + r * cos(b)) * sin(a), r * sin(b)))
                ring.append(self.bm.verts.new(rot @ p + Vector(c)))
            rings.append(ring)
        for i in range(seg):
            for j in range(seg2):
                self.bm.faces.new((rings[i][j], rings[(i + 1) % seg][j], rings[(i + 1) % seg][(j + 1) % seg2], rings[i][(j + 1) % seg2]))
        vs = [v for ring in rings for v in ring]
        self.tag(vs, m)
        return vs

    def prism_yz(self, pts, x0, x1, m):
        """Outline in (y, z) extruded along X (blades, emblems)."""
        a = [self.bm.verts.new((x0, y, z)) for y, z in pts]
        b = [self.bm.verts.new((x1, y, z)) for y, z in pts]
        n = len(pts)
        self.bm.faces.new(a[::-1]); self.bm.faces.new(b)
        for k in range(n):
            self.bm.faces.new((a[k], a[(k + 1) % n], b[(k + 1) % n], b[k]))
        self.tag(a + b, m)
        return a + b

    def prism_xz(self, pts, y0, y1, m):
        a = [self.bm.verts.new((x, y0, z)) for x, z in pts]
        b = [self.bm.verts.new((x, y1, z)) for x, z in pts]
        n = len(pts)
        self.bm.faces.new(a); self.bm.faces.new(b[::-1])
        for k in range(n):
            self.bm.faces.new((a[(k + 1) % n], a[k], b[k], b[(k + 1) % n]))
        self.tag(a + b, m)
        return a + b

    def finish(self, name):
        bm = self.bm
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
        ng = [f for f in bm.faces if len(f.verts) > 4]
        if ng:
            bmesh.ops.triangulate(bm, faces=ng)
        uvl = bm.loops.layers.uv.verify()
        bm.normal_update()
        for f in bm.faces:
            n = f.normal
            ax = max(range(3), key=lambda i: abs(n[i]))
            for l in f.loops:
                co = l.vert.co
                u, v = [(co.y, co.z), (co.x, co.z), (co.x, co.y)][ax]
                l[uvl].uv = (u * 4, v * 4)
        for e in bm.edges:
            if len(e.link_faces) == 2:
                e.smooth = e.calc_face_angle(0) < rad(40)
        me = bpy.data.meshes.new(name)
        bm.to_mesh(me); bm.free()
        for p in me.polygons:
            p.use_smooth = True
        for m in self.mats:
            me.materials.append(MATS[m])
        o = bpy.data.objects.new(name, me)
        scene.collection.objects.link(o)
        return o


INFO = {}


def info(name, muzzle, off_hand=None, kind="", spear=None):
    u = lambda p: [p[0], p[2], p[1]]         # Blender (x, y, z) -> Unity local (x, y, z)
    INFO[name] = {"muzzle": u(muzzle), "offHand": u(off_hand) if off_hand else None, "kind": kind, "spear": u(spear) if spear else None}


def grip(b, z_top=-0.01, length=0.13, back=-0.02, tilt=16, m="M_Wpn_Black", foot=True):
    c = (0, back, z_top - length / 2)
    b.box(c, (0.038, 0.058, length), m, rx=-tilt)
    if foot:
        b.box((0, back - length / 2 * sin(rad(tilt)) - 0.004, z_top - length - 0.004), (0.042, 0.064, 0.022), "M_Wpn_Yellow", rx=-tilt)
    b.box((0, 0.045, z_top - 0.03), (0.012, 0.05, 0.012), "M_Wpn_Black")           # trigger guard
    b.box((0, 0.03, z_top - 0.018), (0.008, 0.012, 0.028), "M_Wpn_Dark", rx=-20)     # trigger


def stock(b, y_back=-0.44, y_front=-0.1, z=0.04):
    b.boxr(-0.022, 0.022, y_back + 0.04, y_front, z + 0.02, z + 0.06, "M_Wpn_Grey")           # top bar
    b.boxr(-0.02, 0.02, y_back + 0.04, y_front - 0.06, z - 0.09, z - 0.06, "M_Wpn_Dark")      # lower bar
    b.seg((0, y_front - 0.06, z - 0.075), (0, y_front, z - 0.0), 0.016, "M_Wpn_Dark")
    b.boxr(-0.026, 0.026, y_back, y_back + 0.05, z - 0.11, z + 0.07, "M_Wpn_Yellow")            # butt pad
    b.boxr(-0.028, 0.028, y_back - 0.008, y_back + 0.004, z - 0.10, z + 0.06, "M_Wpn_Black")


def harpoon_head(b, y, z, scale=1.0, m="M_Wpn_Steel"):
    b.cyl((0, y + 0.04 * scale, z), 0.014 * scale, 0.08 * scale, m, seg=8, r2=0.0005)
    for s in (-1, 1):
        b.seg((0, y + 0.01 * scale, z), (s * 0.03 * scale, y - 0.03 * scale, z), 0.005 * scale, m, seg=5, r2=0.001)
        b.seg((0, y + 0.03 * scale, z), (s * 0.022 * scale, y - 0.005 * scale, z + 0.0), 0.004 * scale, m, seg=5, r2=0.001)


# ------------------------------------------------------------------ 1. harpoon rifle
b = B()
stock(b)
b.boxr(-0.04, 0.04, -0.12, 0.22, 0.03, 0.12, "M_Wpn_Yellow")
b.boxr(-0.042, 0.042, -0.12, 0.2, -0.01, 0.04, "M_Wpn_Grey")
b.boxr(-0.043, 0.043, 0.02, 0.12, 0.07, 0.1, "M_Wpn_Dark")
b.cyl((0.044, -0.04, 0.08), 0.018, 0.004, "M_Wpn_Dark", d=(1, 0, 0), seg=12)
grip(b)
b.cyl((0, 0.32, 0.06), 0.046, 0.2, "M_Wpn_Glow", seg=20)                        # glowing chamber
for y in (0.225, 0.285, 0.355, 0.415):
    b.cyl((0, y, 0.06), 0.052, 0.014, "M_Wpn_Dark", seg=20)
b.boxr(-0.022, 0.022, 0.24, 0.4, -0.03, 0.015, "M_Wpn_Dark")                    # rail / foregrip under the chamber
b.box((0, 0.3, -0.05), (0.03, 0.05, 0.07), "M_Wpn_Black", rx=8)
b.cyl((0, 0.47, 0.06), 0.05, 0.1, "M_Wpn_Yellow", seg=16)
b.cyl((0, 0.55, 0.06), 0.026, 0.1, "M_Wpn_Dark", seg=12)
b.boxr(-0.03, 0.03, 0.58, 0.64, 0.035, 0.085, "M_Wpn_Dark")
b.boxr(-0.026, 0.026, -0.02, 0.1, 0.12, 0.15, "M_Wpn_Dark")                     # scope mount + scope
b.boxr(-0.034, 0.034, -0.03, 0.11, 0.15, 0.22, "M_Wpn_Yellow")
b.boxr(-0.036, 0.036, 0.11, 0.13, 0.152, 0.218, "M_Wpn_Dark")
b.cyl((0, 0.131, 0.185), 0.024, 0.006, "M_Wpn_Glow", seg=16)
# the loaded spear is P_Spear, placed by Unity at "spear" (hidden while empty)
for k in range(5):                                                               # coiled hose under the body
    b.torus((0, 0.06 + k * 0.025, -0.045), 0.025, 0.007, "M_Wpn_Black", axis=(0, 1, 0), seg=12, seg2=5)
b.finish("W_HarpoonRifle")
info("W_HarpoonRifle", (0, 0.66, 0.06), (0, 0.3, -0.04), "harpoon", spear=(0, 0.97, 0.06))

# ------------------------------------------------------------------ 2. pulse pistol
b = B()
b.boxr(-0.032, 0.032, -0.06, 0.2, 0.03, 0.095, "M_Wpn_Grey")
b.boxr(-0.034, 0.034, 0.04, 0.17, 0.06, 0.1, "M_Wpn_Yellow")
b.boxr(-0.034, 0.034, -0.06, 0.02, 0.06, 0.1, "M_Wpn_Dark")
b.cyl((0, 0.205, 0.065), 0.036, 0.03, "M_Wpn_Dark", seg=20)
b.cyl((0, 0.222, 0.065), 0.026, 0.006, "M_Wpn_Glow", seg=20)
b.boxr(-0.02, 0.02, 0.1, 0.19, 0.0, 0.03, "M_Wpn_Dark")
for k in range(3):
    b.boxr(-0.022, 0.022, 0.11 + k * 0.025, 0.12 + k * 0.025, -0.006, 0.0, "M_Wpn_Black")
b.box((0.035, 0.08, 0.045), (0.004, 0.06, 0.008), "M_Wpn_Glow")
grip(b, z_top=0.03, length=0.12, back=-0.03)
b.finish("W_PulsePistol")
info("W_PulsePistol", (0, 0.23, 0.065), None, "pulse")

# ------------------------------------------------------------------ 3. dive knife (blade forward along +Y)
b = B()
b.cyl((0, -0.03, 0), 0.02, 0.12, "M_Wpn_Black", seg=12, r2=0.018)
for y in (-0.07, -0.04, -0.01):
    b.cyl((0, y, 0), 0.021, 0.008, "M_Wpn_Dark", seg=12)
b.cyl((0, -0.095, 0), 0.024, 0.02, "M_Wpn_Yellow", seg=12)
b.box((0, 0.035, 0), (0.03, 0.014, 0.07), "M_Wpn_Yellow")
blade = [(0.04, -0.018), (0.2, -0.02), (0.27, 0.012), (0.24, 0.022), (0.04, 0.022)]
b.prism_yz(blade, -0.004, 0.004, "M_Wpn_Steel")
for k in range(6):
    y = 0.07 + k * 0.022
    b.prism_yz([(y, 0.021), (y + 0.011, 0.034), (y + 0.022, 0.021)], -0.003, 0.003, "M_Wpn_Steel")
b.finish("W_DiveKnife")
info("W_DiveKnife", (0, 0.27, 0.0), None, "knife")

# ------------------------------------------------------------------ 4. twin pulse shotgun
b = B()
stock(b, y_back=-0.46, y_front=-0.12)
b.boxr(-0.045, 0.045, -0.13, 0.3, 0.0, 0.11, "M_Wpn_Grey")
b.boxr(-0.047, 0.047, -0.13, 0.05, 0.08, 0.125, "M_Wpn_Yellow")
b.boxr(-0.048, 0.048, 0.08, 0.2, 0.05, 0.09, "M_Wpn_Black")
grip(b, z_top=0.0)
for z in (0.08, 0.025):
    b.cyl((0, 0.47, z), 0.03, 0.36, "M_Wpn_Dark", seg=16)
    b.cyl((0, 0.45, z), 0.032, 0.18, "M_Wpn_Glow", seg=16)
    for y in (0.37, 0.41, 0.45, 0.49, 0.53):
        b.cyl((0, y, z), 0.035, 0.012, "M_Wpn_Dark", seg=16)
    b.cyl((0, 0.67, z), 0.035, 0.06, "M_Wpn_Dark", seg=16)
    b.cyl((0, 0.701, z), 0.022, 0.004, "M_Wpn_Black", seg=16)
b.boxr(-0.05, 0.05, 0.58, 0.64, 0.0, 0.11, "M_Wpn_Yellow")
b.boxr(-0.026, 0.026, 0.3, 0.42, -0.05, -0.0, "M_Wpn_Yellow")                   # pump / foregrip
b.boxr(-0.02, 0.02, 0.02, 0.06, 0.125, 0.15, "M_Wpn_Dark")
b.finish("W_PulseShotgun")
info("W_PulseShotgun", (0, 0.71, 0.055), (0, 0.36, -0.04), "shotgun")

# ------------------------------------------------------------------ 5. reel harpoon (long spear on a line)
b = B()
b.boxr(-0.035, 0.035, -0.12, 0.2, 0.0, 0.08, "M_Wpn_Grey")
b.boxr(-0.037, 0.037, -0.04, 0.16, 0.05, 0.09, "M_Wpn_Yellow")
b.boxr(-0.037, 0.037, -0.13, -0.08, 0.0, 0.09, "M_Wpn_Yellow")
grip(b, z_top=0.0, back=-0.04)
b.box((0.038, 0.06, 0.04), (0.004, 0.1, 0.008), "M_Wpn_Glow")
for z in (0.075, 0.015):
    b.seg((0, 0.2, z), (0, 1.0, z), 0.011, "M_Wpn_Dark", seg=8)
b.boxr(-0.02, 0.02, 0.97, 1.0, 0.005, 0.085, "M_Wpn_Dark")
b.boxr(-0.022, 0.022, 0.4, 0.52, -0.03, 0.02, "M_Wpn_Black")                   # foregrip on the rails
# the spear is P_SpearLong, placed by Unity at "spear"
b.cyl((0, 0.05, -0.075), 0.055, 0.075, "M_Wpn_Dark", d=(1, 0, 0), seg=20)      # reel
b.cyl((0, 0.05, -0.075), 0.048, 0.06, "M_Wpn_Rope", d=(1, 0, 0), seg=20)
b.cyl((0.04, 0.05, -0.075), 0.02, 0.012, "M_Wpn_Yellow", d=(1, 0, 0), seg=12)
b.seg((0, 0.09, -0.03), (0, 0.2, 0.0), 0.004, "M_Wpn_Rope", seg=5)
b.seg((0, 0.2, 0.0), (0, 0.98, 0.04), 0.003, "M_Wpn_Rope", seg=4)
b.seg((0, -0.02, 0.1), (0, 0.16, 0.1), 0.006, "M_Wpn_Dark")
b.finish("W_ReelHarpoon")
info("W_ReelHarpoon", (0, 1.0, 0.045), (0, 0.46, -0.01), "reel", spear=(0, 1.02, 0.045))

# ------------------------------------------------------------------ 6. torpedo launcher
b = B()
stock(b, y_back=-0.48, y_front=-0.14, z=0.06)
b.boxr(-0.06, 0.06, -0.15, 0.12, 0.02, 0.16, "M_Wpn_Grey")
b.boxr(-0.062, 0.062, -0.15, -0.06, 0.08, 0.17, "M_Wpn_Yellow")
grip(b, z_top=0.02)
b.cyl((0, 0.32, 0.12), 0.09, 0.42, "M_Wpn_Grey", seg=24)
b.cyl((0, 0.5, 0.12), 0.092, 0.16, "M_Wpn_Glass", seg=24)
for y in (0.12, 0.41, 0.6):
    b.cyl((0, y, 0.12), 0.097, 0.04, "M_Wpn_Yellow", seg=24)
b.cyl((0, 0.66, 0.12), 0.09, 0.06, "M_Wpn_Dark", seg=24)
b.cyl((0, 0.75, 0.12), 0.075, 0.13, "M_Wpn_Steel", seg=24, r2=0.012)            # shark nose of the loaded torpedo
b.box((0, 0.74, 0.19), (0.008, 0.06, 0.04), "M_Wpn_Steel")
b.boxr(-0.028, 0.028, 0.1, 0.56, 0.2, 0.225, "M_Wpn_Dark")                      # carry handle
for y in (0.12, 0.54):
    b.boxr(-0.02, 0.02, y - 0.02, y + 0.02, 0.17, 0.22, "M_Wpn_Dark")
b.box((0.093, 0.32, 0.09), (0.006, 0.16, 0.014), "M_Wpn_Glow")
b.boxr(-0.03, 0.03, 0.26, 0.38, -0.04, 0.04, "M_Wpn_Dark")                       # front handle
b.finish("W_TorpedoLauncher")
info("W_TorpedoLauncher", (0, 0.82, 0.12), (0, 0.32, -0.03), "torpedo")

# ------------------------------------------------------------------ 7/8. grenades
for name, emblem in (("W_ShockGrenade", "bolt"), ("W_SonarGrenade", "rings")):
    b = B()
    b.cyl((0, 0, 0), 0.042, 0.11, "M_Wpn_Yellow", d=(0, 0, 1), seg=20)
    b.cyl((0, 0, -0.065), 0.04, 0.025, "M_Wpn_Dark", d=(0, 0, 1), seg=20)
    b.cyl((0, 0, 0.068), 0.038, 0.03, "M_Wpn_Dark", d=(0, 0, 1), seg=20)
    b.cyl((0, 0, -0.06), 0.043, 0.008, "M_Wpn_Glow", d=(0, 0, 1), seg=20)
    b.cyl((0, 0, 0.087), 0.015, 0.02, "M_Wpn_Dark", d=(0, 0, 1), seg=10)
    b.torus((0.0, 0.0, 0.103), 0.014, 0.003, "M_Wpn_Steel", axis=(0, 1, 0), seg=12, seg2=4)
    b.box((0.022, 0, 0.065), (0.012, 0.02, 0.06), "M_Wpn_Dark")                 # lever
    if emblem == "bolt":
        b.prism_xz([(-0.012, 0.03), (0.008, 0.03), (-0.002, 0.003), (0.012, 0.003), (-0.01, -0.03), (-0.002, -0.004), (-0.014, -0.004)], -0.044, -0.04, "M_Wpn_Black")
    else:
        for r in (0.008, 0.017, 0.026):
            b.torus((0, -0.042, 0.0), r, 0.0025, "M_Wpn_Black", axis=(0, 1, 0), seg=16, seg2=4)
    b.finish(name)
    info(name, (0, 0.0, 0.0), None, "grenade")

# ------------------------------------------------------------------ 9. sea mine
b = B()
b.sphere((0, 0, 0), 0.09, "M_Wpn_Dark", u=20, v=12)
b.cyl((0, 0, 0), 0.093, 0.025, "M_Wpn_Yellow", d=(0, 0, 1), seg=24)
for k in range(6):
    a = k * 2 * pi / 6
    d = Vector((cos(a), sin(a), 0.25 if k % 2 else -0.25)).normalized()
    b.seg(d * 0.08, d * 0.12, 0.012, "M_Wpn_Dark", seg=8)
    b.cyl(tuple(d * 0.125), 0.02, 0.02, "M_Wpn_Yellow", d=tuple(d), seg=10)
    b.cyl(tuple(d * 0.137), 0.012, 0.006, "M_Wpn_Glow", d=tuple(d), seg=10)
b.torus((0, -0.088, 0), 0.03, 0.006, "M_Wpn_Glow", axis=(0, 1, 0), seg=18, seg2=5)
b.cyl((0, -0.09, 0), 0.026, 0.01, "M_Wpn_Yellow", seg=16)
b.finish("W_SeaMine")
info("W_SeaMine", (0, 0, 0), None, "mine")

# ------------------------------------------------------------------ ammo crate (origin at the bottom centre)
b = B()
b.boxr(-0.32, 0.32, -0.22, 0.22, 0.0, 0.3, "M_Wpn_Dark")
b.boxr(-0.335, 0.335, -0.235, 0.235, 0.3, 0.36, "M_Wpn_Yellow")
for x in (-0.25, 0.25):
    b.boxr(x - 0.03, x + 0.03, -0.232, 0.232, 0.02, 0.3, "M_Wpn_Yellow")
for y in (-0.232, 0.232):
    b.boxr(-0.12, 0.12, y - 0.004, y + 0.004, 0.1, 0.22, "M_Wpn_Glow")
for x in (-0.345, 0.345):
    b.boxr(x - 0.012, x + 0.012, -0.08, 0.08, 0.2, 0.235, "M_Wpn_Black")
b.finish("W_AmmoCrate")

# ------------------------------------------------------------------ projectiles
b = B()
b.seg((0, -0.36, 0), (0, 0.0, 0), 0.008, "M_Wpn_Steel")
harpoon_head(b, 0.01, 0)
b.cyl((0, -0.34, 0), 0.012, 0.03, "M_Wpn_Yellow", seg=8)
b.finish("P_Spear")
b = B()
b.seg((0, -0.82, 0), (0, 0.0, 0), 0.0075, "M_Wpn_Steel")
harpoon_head(b, 0.02, 0, 1.3)
b.cyl((0, -0.8, 0), 0.012, 0.03, "M_Wpn_Yellow", seg=8)
b.finish("P_SpearLong")
b = B()
b.cyl((0, -0.05, 0), 0.06, 0.3, "M_Wpn_Grey", seg=20)
b.cyl((0, 0.15, 0), 0.06, 0.12, "M_Wpn_Steel", seg=20, r2=0.01)
b.cyl((0, 0.02, 0), 0.063, 0.03, "M_Wpn_Yellow", seg=20)
b.box((0, 0.13, 0.07), (0.008, 0.05, 0.035), "M_Wpn_Steel")
for k in range(4):
    a = k * pi / 2 + pi / 4
    b.box((cos(a) * 0.07, -0.18, sin(a) * 0.07), (0.01, 0.06, 0.05), "M_Wpn_Dark")
b.cyl((0, -0.205, 0), 0.03, 0.01, "M_Wpn_Glow", seg=12)
b.finish("P_Torpedo")

os.makedirs(OUT, exist_ok=True)
with open(os.path.join(OUT, "Weapons.json"), "w") as f:
    json.dump(INFO, f, indent=1)
bpy.ops.export_scene.fbx(filepath=FBX, use_selection=False, object_types={"MESH"}, apply_unit_scale=True,
                         apply_scale_options="FBX_SCALE_ALL", axis_forward="-Z", axis_up="Y", mesh_smooth_type="FACE",
                         use_tspace=True, add_leaf_bones=False, path_mode="AUTO", embed_textures=False)
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(HERE, "Weapons.blend"))
print("WEAPONS", len(scene.objects), "EXPORTED", FBX)
