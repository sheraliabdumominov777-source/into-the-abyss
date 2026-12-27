# Builds the Into The Abyss submarine (exterior + full interior) procedurally.
# Run: blender --background --factory-startup --python build_submarine.py
# Writes ArtSource/Submarine/Submarine.blend and Assets/Art/Submarine/Submarine.fbx
# Units: metres. Blender axes: bow = +Y, up = +Z, starboard = +X.
import bpy, bmesh, math, os, sys, random
from mathutils import Vector, Matrix
from math import radians as rad, sin, cos

HERE = os.path.dirname(os.path.abspath(__file__))
PROJECT = os.path.abspath(os.path.join(HERE, "..", ".."))
TEX = os.path.join(PROJECT, "Assets", "Art", "Submarine", "Textures")
FBX_PATH = os.path.join(PROJECT, "Assets", "Art", "Submarine", "Submarine.fbx")
BLEND_PATH = os.path.join(HERE, "Submarine.blend")
random.seed(4)

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
scene.unit_settings.system = "METRIC"
scene.unit_settings.scale_length = 1.0


# =================================================================== materials
def lin(h):
    h = h.lstrip("#")
    c = [int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)]
    return tuple([x / 12.92 if x <= 0.04045 else ((x + 0.055) / 1.055) ** 2.4 for x in c] + [1.0])


MATDEF = {  # name: (color, roughness, metallic, texture prefix, tile metres, emission strength)
    "M_Sub_Hull":        ("#3F4529", 0.6, 0.2, "Hull", 2.0, 0),
    "M_Sub_HullDark":    ("#2B2D2A", 0.55, 0.7, "DarkMetal", 1.0, 0),
    "M_Sub_Interior":    ("#7E8A78", 0.55, 0.1, "Interior", 2.0, 0),
    "M_Sub_Floor":       ("#4A4C48", 0.6, 0.8, "Floor", 1.0, 0),
    "M_Sub_Metal":       ("#6E716C", 0.5, 0.8, "DarkMetal", 1.0, 0),
    "M_Sub_Glass":       ("#18262C", 0.03, 0.0, None, 1.0, 0),
    "M_Sub_Rubber":      ("#151513", 0.85, 0.0, "Rubber", 0.5, 0),
    "M_Sub_Fabric":      ("#3E4636", 0.9, 0.0, "Fabric", 0.5, 0),
    "M_Sub_Crate":       ("#3B4127", 0.7, 0.1, "Crate", 1.0, 0),
    "M_Sub_Hazard":      ("#C9A018", 0.6, 0.2, "Hazard", 0.5, 0),
    "M_Sub_PaintRed":    ("#7A1712", 0.5, 0.2, None, 1.0, 0),
    "M_Sub_PaintYellow": ("#B08A14", 0.5, 0.2, None, 1.0, 0),
    "M_Sub_Appliance":   ("#A9ABA3", 0.4, 0.1, None, 1.0, 0),
    "M_Sub_Steel":       ("#A0A39F", 0.25, 0.95, None, 1.0, 0),
    "M_Sub_Copper":      ("#8A5A32", 0.4, 0.9, None, 1.0, 0),
    "M_Sub_Gauge":       ("#D8D4C4", 0.4, 0.0, None, 1.0, 0),
    "M_Sub_LightWarm":   ("#FFD9A0", 0.3, 0.0, None, 1.0, 6),
    "M_Sub_LightCool":   ("#CFE6FF", 0.3, 0.0, None, 1.0, 6),
    "M_Sub_LightRed":    ("#FF2A1A", 0.3, 0.0, None, 1.0, 6),
    "M_Sub_LightGreen":  ("#2AFF5A", 0.3, 0.0, None, 1.0, 6),
    "M_Sub_LightAmber":  ("#FF8A1A", 0.3, 0.0, None, 1.0, 8),
    "M_Sub_Trigger":     ("#FF00FF", 1.0, 0.0, None, 1.0, 0),
}
for s in ("Depth", "Oxygen", "Sonar", "Nav", "Engine", "Status"):
    MATDEF["M_Sub_Screen_" + s] = ("#FFFFFF", 0.2, 0.0, "Screen_" + s, 1.0, 2.5)

MAT = {}
for name, (col, rough, metal, tex, tile, emit) in MATDEF.items():
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    b = nt.nodes.get("Principled BSDF")
    b.inputs["Base Color"].default_value = lin(col)
    b.inputs["Roughness"].default_value = rough
    b.inputs["Metallic"].default_value = metal
    if name == "M_Sub_Glass":
        b.inputs["Alpha"].default_value = 0.3
        b.inputs["Transmission Weight"].default_value = 0.8
    if tex:
        tc = nt.nodes.new("ShaderNodeTexCoord")
        mp = nt.nodes.new("ShaderNodeMapping")
        sc = 1.0 / tile
        mp.inputs["Scale"].default_value = (sc, sc, sc)
        nt.links.new(tc.outputs["UV"], mp.inputs["Vector"])
        is_screen = tex.startswith("Screen")
        fn = os.path.join(TEX, f"T_Sub_{tex}.png" if is_screen else f"T_Sub_{tex}_A.png")
        if os.path.exists(fn):
            it = nt.nodes.new("ShaderNodeTexImage")
            it.image = bpy.data.images.load(fn, check_existing=True)
            nt.links.new(mp.outputs["Vector"], it.inputs["Vector"])
            nt.links.new(it.outputs["Color"], b.inputs["Base Color"])
            if is_screen:
                nt.links.new(it.outputs["Color"], b.inputs["Emission Color"])
                b.inputs["Emission Strength"].default_value = emit
        fnn = os.path.join(TEX, f"T_Sub_{tex}_N.png")
        if os.path.exists(fnn):
            itn = nt.nodes.new("ShaderNodeTexImage")
            itn.image = bpy.data.images.load(fnn, check_existing=True)
            itn.image.colorspace_settings.name = "Non-Color"
            nm = nt.nodes.new("ShaderNodeNormalMap")
            nt.links.new(mp.outputs["Vector"], itn.inputs["Vector"])
            nt.links.new(itn.outputs["Color"], nm.inputs["Color"])
            nt.links.new(nm.outputs["Normal"], b.inputs["Normal"])
    if emit and not (tex and tex.startswith("Screen")):
        b.inputs["Emission Color"].default_value = lin(col)
        b.inputs["Emission Strength"].default_value = emit
    MAT[name] = m


# =================================================================== collections / hierarchy
COLLS = {}
GROUP_OF = {}   # object name -> group; Unity rebuilds the hierarchy from Submarine_groups.json


def coll(name):
    if name not in COLLS:
        c = bpy.data.collections.new("SUB_" + name)
        scene.collection.children.link(c)
        COLLS[name] = c
    return COLLS[name]


CUTTERS = bpy.data.collections.new("Cutters")
scene.collection.children.link(CUTTERS)


# =================================================================== builder
Y_SHIFT = 0.0   # added to every finished mesh / empty (used to move the whole control room forward)
def dir_matrix(d):
    d = Vector(d).normalized()
    return Vector((0, 0, 1)).rotation_difference(d).to_matrix().to_4x4()


def faces_of(verts):
    return {f for v in verts for f in v.link_faces}


class B:
    """Accumulates primitives (in world space) into one bmesh with per-face materials."""

    def __init__(self):
        self.bm = bmesh.new()
        self.mats = []
        self.uv_override = False

    def mi(self, m):
        if m not in self.mats:
            self.mats.append(m)
        return self.mats.index(m)

    def tag(self, faces, m):
        i = self.mi(m)
        for f in faces:
            f.material_index = i
        return faces

    def box(self, c, s, m, rot=None):
        M = Matrix.Translation(Vector(c))
        if rot is not None:
            M = M @ (rot if isinstance(rot, Matrix) else Matrix.Rotation(rad(rot[2]), 4, "Z") @ Matrix.Rotation(rad(rot[1]), 4, "Y") @ Matrix.Rotation(rad(rot[0]), 4, "X"))
        M = M @ Matrix.Diagonal((s[0], s[1], s[2], 1))
        r = bmesh.ops.create_cube(self.bm, size=1.0, matrix=M)
        return self.tag(faces_of(r["verts"]), m)

    def boxr(self, x0, x1, y0, y1, z0, z1, m):
        return self.box(((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2), (abs(x1 - x0), abs(y1 - y0), abs(z1 - z0)), m)

    def cyl(self, c, r, d, m, dir=(0, 0, 1), seg=16, r2=None, cap=True):
        M = Matrix.Translation(Vector(c)) @ dir_matrix(dir)
        res = bmesh.ops.create_cone(self.bm, cap_ends=cap, cap_tris=False, segments=seg, radius1=r,
                                    radius2=r if r2 is None else r2, depth=d, matrix=M)
        return self.tag(faces_of(res["verts"]), m)

    def seg(self, a, b, r, m, seg=10, cap=True):
        a = Vector(a); b = Vector(b)
        return self.cyl((a + b) / 2, r, (b - a).length, m, dir=b - a, seg=seg, cap=cap)

    def pipe(self, pts, r, m, seg=10, joints=True):
        pts = [Vector(p) for p in pts]
        for i in range(len(pts) - 1):
            self.seg(pts[i], pts[i + 1], r, m, seg)
        if joints:
            for p in pts[1:-1]:
                self.sphere(p, r * 1.02, m, 10, 6)

    def sphere(self, c, r, m, u=16, v=10, scale=(1, 1, 1)):
        M = Matrix.Translation(Vector(c)) @ Matrix.Diagonal((scale[0], scale[1], scale[2], 1))
        res = bmesh.ops.create_uvsphere(self.bm, u_segments=u, v_segments=v, radius=r, matrix=M)
        return self.tag(faces_of(res["verts"]), m)

    def torus(self, c, R, r, m, dir=(0, 0, 1), seg=24, seg2=8):
        M = Matrix.Translation(Vector(c)) @ dir_matrix(dir)
        rings = []
        for i in range(seg):
            a = i / seg * math.tau
            ring = []
            for j in range(seg2):
                b = j / seg2 * math.tau
                p = Vector(((R + r * cos(b)) * cos(a), (R + r * cos(b)) * sin(a), r * sin(b)))
                ring.append(self.bm.verts.new(M @ p))
            rings.append(ring)
        fs = []
        for i in range(seg):
            for j in range(seg2):
                a0 = rings[i][j]; a1 = rings[(i + 1) % seg][j]; b1 = rings[(i + 1) % seg][(j + 1) % seg2]; b0 = rings[i][(j + 1) % seg2]
                fs.append(self.bm.faces.new((a0, a1, b1, b0)))
        return self.tag(fs, m)

    def prism(self, pts, plane, a0, a1, m):
        """Closed prism: 2D outline pts extruded along the axis normal to `plane` from a0 to a1."""
        def P(u, v, a):
            if plane == "XZ":
                return (u, a, v)
            if plane == "XY":
                return (u, v, a)
            return (a, u, v)  # YZ
        v0 = [self.bm.verts.new(P(u, v, a0)) for u, v in pts]
        v1 = [self.bm.verts.new(P(u, v, a1)) for u, v in pts]
        fs = [self.bm.faces.new(v0), self.bm.faces.new(v1)]
        n = len(pts)
        for i in range(n):
            fs.append(self.bm.faces.new((v0[i], v0[(i + 1) % n], v1[(i + 1) % n], v1[i])))
        bmesh.ops.recalc_face_normals(self.bm, faces=fs)
        return self.tag(fs, m)

    def ring_prism(self, outer, inner, plane, a0, a1, m):
        """Closed frame between two outlines with the same point count."""
        def P(u, v, a):
            return (u, a, v) if plane == "XZ" else ((u, v, a) if plane == "XY" else (a, u, v))
        n = len(outer)
        o0 = [self.bm.verts.new(P(*p, a0)) for p in outer]; o1 = [self.bm.verts.new(P(*p, a1)) for p in outer]
        i0 = [self.bm.verts.new(P(*p, a0)) for p in inner]; i1 = [self.bm.verts.new(P(*p, a1)) for p in inner]
        fs = []
        for k in range(n):
            k2 = (k + 1) % n
            fs.append(self.bm.faces.new((o0[k], o0[k2], i0[k2], i0[k])))
            fs.append(self.bm.faces.new((o1[k], i1[k], i1[k2], o1[k2])))
            fs.append(self.bm.faces.new((o0[k], o1[k], o1[k2], o0[k2])))
            fs.append(self.bm.faces.new((i0[k], i0[k2], i1[k2], i1[k])))
        bmesh.ops.recalc_face_normals(self.bm, faces=fs)
        return self.tag(fs, m)

    def quad(self, pts, m, uvs=None):
        vs = [self.bm.verts.new(p) for p in pts]
        f = self.bm.faces.new(vs)
        if uvs:
            self.uv_override = True
            uvl = self.bm.loops.layers.uv.verify()
            for loop, uv in zip(f.loops, uvs):
                loop[uvl].uv = uv
        return self.tag([f], m)

    def finish(self, name, group, pivot=None, uv="box", sharp=35):
        bm = self.bm
        if Y_SHIFT:
            bmesh.ops.translate(bm, vec=(0, Y_SHIFT, 0), verts=bm.verts[:])
            if pivot is not None:
                pivot = Vector(pivot) + Vector((0, Y_SHIFT, 0))
        if uv == "box":
            box_uv(bm)
        set_sharp(bm, sharp)
        me = bpy.data.meshes.new(name)
        bm.normal_update()
        bm.to_mesh(me)
        bm.free()
        for m in self.mats:
            me.materials.append(MAT[m])
        o = bpy.data.objects.new(name, me)
        coll(group).objects.link(o)
        GROUP_OF[name] = group
        if pivot is not None:
            pv = Vector(pivot)
            me.transform(Matrix.Translation(-pv))
            o.location = pv
        return o


def box_uv(bm, skip_existing=False):
    uvl = bm.loops.layers.uv.verify()
    for f in bm.faces:
        n = f.normal
        ax = max(range(3), key=lambda i: abs(n[i]))
        for l in f.loops:
            p = l.vert.co
            if ax == 0:
                l[uvl].uv = (p.y, p.z)
            elif ax == 1:
                l[uvl].uv = (p.x, p.z)
            else:
                l[uvl].uv = (p.x, p.y)


def set_sharp(bm, angle):
    for f in bm.faces:
        f.smooth = True
    lim = rad(angle)
    for e in bm.edges:
        if len(e.link_faces) != 2:
            e.smooth = False
        else:
            try:
                e.smooth = e.calc_face_angle() < lim
            except ValueError:
                e.smooth = False


def post(o, uv=True, sharp=35):
    """Recompute UVs (world-space box projection) and sharp edges on an existing object."""
    bm = bmesh.new()
    bm.from_mesh(o.data)
    if uv:
        mw = o.matrix_world.copy()
        bm.transform(mw)
        bm.normal_update()
        box_uv(bm)
        bm.transform(mw.inverted())
    bm.normal_update()
    set_sharp(bm, sharp)
    bm.to_mesh(o.data)
    bm.free()


def boolean(o, cutter, op="DIFFERENCE"):
    mod = o.modifiers.new("bool", "BOOLEAN")
    mod.operation = op
    mod.object = cutter
    mod.solver = "EXACT"
    dg = bpy.context.evaluated_depsgraph_get()
    me = bpy.data.meshes.new_from_object(o.evaluated_get(dg))
    o.modifiers.remove(mod)
    old = o.data
    o.data = me
    bpy.data.meshes.remove(old)
    me.name = o.name


def cutter_obj(builder, name):
    me = bpy.data.meshes.new(name)
    builder.bm.normal_update()
    builder.bm.to_mesh(me)
    builder.bm.free()
    o = bpy.data.objects.new(name, me)
    CUTTERS.objects.link(o)
    return o


def rrect(cx, cy, hw, hh, r, nc=6):
    """Rounded rectangle outline, counter-clockwise."""
    r = min(r, hw, hh)
    pts = []
    for (qx, qy, a0) in ((cx + hw - r, cy - hh + r, -90), (cx + hw - r, cy + hh - r, 0),
                         (cx - hw + r, cy + hh - r, 90), (cx - hw + r, cy - hh + r, 180)):
        for i in range(nc + 1):
            a = rad(a0 + 90 * i / nc)
            pts.append((qx + r * cos(a), qy + r * sin(a)))
    return pts


def empty(name, group, loc, rot=(0, 0, 0)):
    e = bpy.data.objects.new(name, None)
    e.empty_display_size = 0.25
    coll(group).objects.link(e)
    GROUP_OF[name] = group
    e.location = Vector(loc) + Vector((0, Y_SHIFT, 0))
    e.rotation_euler = tuple(rad(a) for a in rot)
    return e


# =================================================================== hull shape
P = 2.5          # superellipse exponent (boxy-round section like the reference)
TH = 0.15        # hull wall thickness
DB = 1.4         # bow extension: the control room was lengthened/widened by moving the bow taper forward
BOW0, BOW1, ST0, ST1 = 5.0 + DB, 10.8 + DB, -7.0, -11.3
BOW_CAP = ((0.0, 1.0), (0.14, 0.86), (0.26, 0.6), (0.34, 0.28), (0.37, 0.0))
ST_CAP = ((0.0, 1.0), (0.12, 0.85), (0.24, 0.55), (0.32, 0.18), (0.35, 0.0))


def cap_scale(d, prof):
    for (d0, s0), (d1, s1) in zip(prof[:-1], prof[1:]):
        if d <= d1:
            return s0 + (s1 - s0) * (d - d0) / (d1 - d0)
    return 0.0
FLOOR_Z = 0.6
CEIL_Z = 2.9
CTRL_CEIL_Z = 3.4
SHAFT = Vector((0.0, 6.0))
SHAFT_R = 0.48
TOWER_TOP = 5.3


def section(y, inner=False, inset=0.0):
    sc = 1.0
    if y > BOW1:
        sc = cap_scale(y - BOW1, BOW_CAP); y = BOW1
    elif y < ST1:
        sc = cap_scale(ST1 - y, ST_CAP); y = ST1
    if y > BOW0:
        t = min((y - BOW0) / (BOW1 - BOW0), 1.0)
        w = 2.7 - 0.8 * t ** 2; zt = 4.2 - 1.7 * t ** 1.4; zb = 0.55 * t ** 2.4
        zc = (zt + zb) / 2; hh = (zt - zb) / 2
    elif y < ST0:
        t = min((ST0 - y) / (ST0 - ST1), 1.0)
        e = max(0.0, 1 - t * t) ** 0.5
        w = 0.6 + 2.1 * e; hh = 0.55 + 1.55 * e; zc = 2.1 + 0.2 * (1 - e)
    else:
        w, zc, hh = 2.7, 2.1, 2.1
    w *= sc; hh *= sc
    d = (TH if inner else 0.0) + inset
    return w - d, zc, hh - d


def spt(a, w, zc, hh):
    c, s = cos(a), sin(a)
    return math.copysign(abs(c) ** (2 / P), c) * w, zc + math.copysign(abs(s) ** (2 / P), s) * hh


def inside(x, z, y, inner=False):
    w, zc, hh = section(y, inner)
    if w <= 0.01 or hh <= 0.01:
        return False
    return (abs(x) / w) ** P + (abs(z - zc) / hh) ** P <= 1.0


def ysurf(x, z, inner=False):
    """Bow surface: the y where the point (x,z) leaves the hull going forward."""
    lo, hi = BOW0 - 1.0, BOW1 + 0.4
    for _ in range(40):
        mid = (lo + hi) / 2
        if inside(x, z, mid, inner):
            lo = mid
        else:
            hi = mid
    return lo


def hull_x(y, z, inner=False):
    w, zc, hh = section(y, inner)
    q = 1 - (abs(z - zc) / hh) ** P
    return w * q ** (1 / P) if q > 0 else 0.0


def hull_ztop(y, x, inner=False):
    w, zc, hh = section(y, inner)
    q = 1 - (abs(x) / w) ** P
    return zc + hh * q ** (1 / P) if q > 0 else zc


def hull_zbot(y, x, inner=False):
    w, zc, hh = section(y, inner)
    q = 1 - (abs(x) / w) ** P
    return zc - hh * q ** (1 / P) if q > 0 else zc


def stations():
    ys = []
    # stern cap (scaled rings) handled separately
    for d, _ in ST_CAP[-2:0:-1]:
        ys.append(ST1 - d)
    y = ST1
    while y < ST0:
        ys.append(y); y += 0.25
    y = ST0
    while y < BOW0:
        ys.append(y); y += 0.5
    K = 24
    for k in range(K + 1):
        ys.append(BOW0 + k / K * (BOW1 - BOW0))
    for d, _ in BOW_CAP[1:-1]:
        ys.append(BOW1 + d)
    return ys


def loft(inner=False, N=96):
    bm = bmesh.new()
    uvl = bm.loops.layers.uv.verify()
    rings = []  # (y, verts, arc list)
    ys = stations()
    for y in ys:
        w, zc, hh = section(y, inner)
        if w < 0.06 or hh < 0.06:
            continue
        vs = []; pts = []
        for j in range(N):
            a = -math.pi / 2 + j / N * math.tau
            x, z = spt(a, w, zc, hh)
            pts.append(Vector((x, y, z)))
        arc = [0.0]
        for j in range(N):
            arc.append(arc[-1] + (pts[(j + 1) % N] - pts[j]).length)
        vs = [bm.verts.new(p) for p in pts]
        rings.append((y, vs, arc, zc))
    for k in range(len(rings) - 1):
        ya, va, aa, _ = rings[k]; yb, vb, ab, _ = rings[k + 1]
        for j in range(N):
            j2 = (j + 1) % N
            f = bm.faces.new((va[j], va[j2], vb[j2], vb[j]))
            uvs = ((ya, aa[j]), (ya, aa[j + 1]), (yb, ab[j + 1]), (yb, ab[j]))
            for l, uv in zip(f.loops, uvs):
                l[uvl].uv = uv
    # end fans
    for (y, vs, arc, zc), sign in ((rings[0], -1), (rings[-1], 1)):
        tip = bm.verts.new((0, y + sign * 0.03, zc))
        for j in range(N):
            j2 = (j + 1) % N
            f = bm.faces.new((vs[j], vs[j2], tip) if sign > 0 else (vs[j2], vs[j], tip))
            for l in f.loops:
                l[uvl].uv = (l.vert.co.y, arc[j] if l.vert is vs[j] else (arc[j + 1] if l.vert is vs[j2] else arc[j] + 0.01))
    bm.normal_update()
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    return bm


def bm_to_obj(bm, name, group, mats, collection=None):
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me); bm.free()
    for m in mats:
        me.materials.append(MAT[m])
    o = bpy.data.objects.new(name, me)
    if collection is not None:
        collection.objects.link(o)
    else:
        coll(group).objects.link(o)
        GROUP_OF[name] = group
    return o


def smooth_all(o):
    for p in o.data.polygons:
        p.use_smooth = True


# ---- hull objects
hull_outer = bm_to_obj(loft(False), "Hull_Outer", "Exterior", ["M_Sub_Hull"])
hull_inner = bm_to_obj(loft(True), "Hull_Inner", "Interior_Structure", ["M_Sub_Interior"])
VOL = bm_to_obj(loft(True), "InnerVolume", None, ["M_Sub_Interior"], CUTTERS)   # interior volume used for clipping props

# window cutters
# one wide panoramic window across the whole bow (was two small ports)
WINS = [(0.0, 2.70, 1.60, 0.64, 0.34)]      # (centre x, centre z, half width, half height, corner radius)
WIN = [rrect(*w) for w in WINS]
bc = B()
for w in WIN:
    bc.prism(w, "XZ", BOW0 + 2.0, BOW1 + 1.0, "M_Sub_Glass")
win_cut = cutter_obj(bc, "Cut_Windows")
bc = B(); bc.cyl((SHAFT.x, SHAFT.y, 4.6), SHAFT_R, 3.2, "M_Sub_Hull", seg=32)
shaft_cut = cutter_obj(bc, "Cut_Shaft")
def drop_plane_faces(o, axis, value, eps=1e-3):
    """Remove the cap faces a boolean leaves where a cutter ends inside a solid (we only want the holes)."""
    bm = bmesh.new(); bm.from_mesh(o.data)
    dead = [f for f in bm.faces if all(abs(v.co[axis] - value) < eps for v in f.verts)]
    bmesh.ops.delete(bm, geom=dead, context="FACES")
    bm.to_mesh(o.data); bm.free()
    return len(dead)


def rr_sdf(x, z, cx, cz, hw, hh, r):
    qx = abs(x - cx) - (hw - r); qz = abs(z - cz) - (hh - r)
    return math.hypot(max(qx, 0), max(qz, 0)) + min(max(qx, qz), 0) - r


def drop_tunnel_faces(o, eps=3e-3):
    """Remove the walls the window prisms / shaft cylinder leave inside the solid hull."""
    bm = bmesh.new(); bm.from_mesh(o.data)
    def on_cut(v):
        x, y, z = v.co
        if any(abs(rr_sdf(x, z, *w)) < eps for w in WINS):
            return True
        return abs(math.hypot(x - SHAFT.x, y - SHAFT.y) - SHAFT_R) < eps * 4
    dead = [f for f in bm.faces if all(on_cut(v) for v in f.verts)]
    bmesh.ops.delete(bm, geom=dead, context="FACES")
    bm.to_mesh(o.data); bm.free()
    return len(dead)


for o in (hull_outer, hull_inner):
    boolean(o, win_cut)
    boolean(o, shaft_cut)
    print("CAPS REMOVED", o.name, drop_plane_faces(o, 1, BOW0 + 2.0), drop_plane_faces(o, 2, 4.6 - 1.6))
    print("TUNNEL REMOVED", o.name, drop_tunnel_faces(o))
bm = bmesh.new(); bm.from_mesh(hull_inner.data); bmesh.ops.reverse_faces(bm, faces=bm.faces[:]); bm.to_mesh(hull_inner.data); bm.free()
smooth_all(hull_outer); smooth_all(hull_inner)


def clip(o):
    """Trim an interior object so it never pokes through the pressure hull."""
    boolean(o, VOL, "INTERSECT")
    post(o)
    return o


# =================================================================== bow windows: glass + frames
def proj(x, z, off=0.0, inner=False):
    return Vector((x, ysurf(x, z, inner) + off, z))


def scaled_outline(pts, f):
    cx = sum(p[0] for p in pts) / len(pts); cz = sum(p[1] for p in pts) / len(pts)
    return [(cx + (p[0] - cx) * f, cz + (p[1] - cz) * f) for p in pts], (cx, cz)



glass = B()
frames = B()
for (cx, cz, whw, whh, wr) in WINS:
    inner_o = rrect(cx, cz, whw, whh, wr)
    outer_o = rrect(cx, cz, whw + 0.12, whh + 0.12, wr + 0.12)
    # glass: concentric rings projected to the surface, slightly recessed; double sided
    for side, off in ((0, -0.07), (1, -0.09)):
        rings = []
        for f in (1.02, 0.9, 0.78, 0.66, 0.54, 0.42, 0.3, 0.18):
            o2, (gx, gz) = scaled_outline(inner_o, f)
            rings.append([glass.bm.verts.new(proj(x, z, off)) for x, z in o2])
        c = glass.bm.verts.new(proj(gx, gz, off))
        n = len(inner_o)
        fs = []
        for a, b2 in zip(rings[:-1], rings[1:]):
            for k in range(n):
                q = (a[k], a[(k + 1) % n], b2[(k + 1) % n], b2[k])
                fs.append(glass.bm.faces.new(q if side == 0 else q[::-1]))
        for k in range(n):
            q = (rings[-1][k], rings[-1][(k + 1) % n], c)
            fs.append(glass.bm.faces.new(q if side == 0 else q[::-1]))
        glass.tag(fs, "M_Sub_Glass")
    # frame: front band, outer lip, tunnel, interior band
    n = len(inner_o)
    fi = [frames.bm.verts.new(proj(x, z, 0.05)) for x, z in inner_o]
    fo = [frames.bm.verts.new(proj(x, z, 0.03)) for x, z in outer_o]
    lo = [frames.bm.verts.new(proj(x, z, -0.04)) for x, z in outer_o]
    ti = [frames.bm.verts.new(proj(x, z, -0.04, True)) for x, z in inner_o]
    bo = [frames.bm.verts.new(proj(x, z, -0.06, True)) for x, z in outer_o]
    fs = []
    for k in range(n):
        k2 = (k + 1) % n
        fs.append(frames.bm.faces.new((fi[k], fi[k2], fo[k2], fo[k])))      # front band
        fs.append(frames.bm.faces.new((fo[k], fo[k2], lo[k2], lo[k])))      # outer lip
        fs.append(frames.bm.faces.new((fi[k2], fi[k], ti[k], ti[k2])))      # tunnel
        fs.append(frames.bm.faces.new((ti[k], bo[k], bo[k2], ti[k2])))      # interior band
    frames.tag(fs, "M_Sub_HullDark")
    # bolts around the frame
    for k in range(0, n, 2):
        x = (inner_o[k][0] + outer_o[k][0]) / 2; z = (inner_o[k][1] + outer_o[k][1]) / 2
        p = proj(x, z, 0.06)
        frames.cyl(p, 0.018, 0.04, "M_Sub_Steel", dir=(0, 1, 0), seg=6)
o_glass = glass.finish("Window_Glass", "Exterior", uv="box", sharp=80)
o_frames = frames.finish("Window_Frames", "Exterior", sharp=40)


# =================================================================== exterior details
def bow_slab(b, outline, raise_, mat, rings=(1.0, 0.66, 0.33)):
    """A plate that follows the bow surface (projected along Y)."""
    n = len(outline)
    top = []
    for f in rings:
        o2, (cx, cz) = scaled_outline(outline, f)
        top.append([b.bm.verts.new(proj(x, z, raise_)) for x, z in o2])
    c = b.bm.verts.new(proj(cx, cz, raise_))
    base = [b.bm.verts.new(proj(x, z, -0.05)) for x, z in outline]
    fs = []
    for a, a2 in zip(top[:-1], top[1:]):
        for k in range(n):
            fs.append(b.bm.faces.new((a[k], a[(k + 1) % n], a2[(k + 1) % n], a2[k])))
    for k in range(n):
        fs.append(b.bm.faces.new((top[-1][k], top[-1][(k + 1) % n], c)))
        fs.append(b.bm.faces.new((base[k], base[(k + 1) % n], top[0][(k + 1) % n], top[0][k])))
    return b.tag(fs, mat)


ext = B()      # merged hull details (static clutter)
# central bow strip between the windows, with vent slots
# (no centre strip any more: the window spans the whole bow)
# lower bow plate + light bar (front view: horizontal light under the windows)
bow_slab(ext, rrect(0, 1.55, 0.75, 0.16, 0.08), 0.03, "M_Sub_HullDark")
bow_slab(ext, rrect(0, 1.05, 0.55, 0.2, 0.08), 0.025, "M_Sub_HullDark")
for i in range(7):
    ext.box(proj(-0.45 + i * 0.15, 1.05, 0.04), (0.08, 0.05, 0.3), "M_Sub_Rubber")
lights_ext = B()
lights_ext.box(proj(0, 1.55, 0.07), (0.9, 0.05, 0.07), "M_Sub_LightCool")
# bow side lamps (white running lights left and right of the windows, like the reference)
for sx in (-1, 1):
    p = proj(sx * 1.95, 1.95, 0.0)
    lights_ext.box(p + Vector((0, 0.03, 0)), (0.06, 0.08, 0.22), "M_Sub_LightCool")
    ext.box(p, (0.1, 0.06, 0.3), "M_Sub_HullDark")
# floodlights under the windows
for sx in (-1, 1):
    p = proj(sx * 1.55, 1.45, 0.0)
    ext.cyl(p + Vector((0, 0.08, 0)), 0.13, 0.24, "M_Sub_HullDark", dir=(0, 1, 0), seg=16)
    ext.torus(p + Vector((0, 0.2, 0)), 0.12, 0.018, "M_Sub_Steel", dir=(0, 1, 0), seg=16, seg2=6)
    lights_ext.cyl(p + Vector((0, 0.2, 0)), 0.1, 0.02, "M_Sub_LightCool", dir=(0, 1, 0), seg=16)
    empty(f"LP_Flood_{'L' if sx < 0 else 'R'}", "Lights", p + Vector((0, 0.3, 0)), rot=(-90 + 8, 0, sx * -8))

# side vent grilles, maintenance hatches, side pipes, side lights
for sx in (-1, 1):
    for (y0, y1) in ((-1.35, -0.1), (0.1, 1.35)):
        z0, z1 = 2.35, 2.95
        xs = hull_x((y0 + y1) / 2, (z0 + z1) / 2)
        ext.box((sx * (xs + 0.01), (y0 + y1) / 2, (z0 + z1) / 2), (0.08, y1 - y0, z1 - z0), "M_Sub_HullDark")
        for k in range(5):
            z = z0 + 0.08 + k * (z1 - z0 - 0.16) / 4
            ext.box((sx * (xs + 0.055), (y0 + y1) / 2, z), (0.03, y1 - y0 - 0.1, 0.05), "M_Sub_Rubber", rot=(0, sx * 25, 0))
    for (yc, zc) in ((-4.2, 2.0), (3.2, 2.0), (-2.6, 1.4)):
        xs = hull_x(yc, zc)
        ext.box((sx * (xs + 0.005), yc, zc), (0.04, 0.7, 0.6), "M_Sub_Hull")
        ext.box((sx * (xs + 0.03), yc, zc + 0.18), (0.03, 0.3, 0.04), "M_Sub_Steel")
        for dy in (-0.3, 0.3):
            for dz in (-0.25, 0.25):
                ext.cyl((sx * (xs + 0.03), yc + dy, zc + dz), 0.018, 0.03, "M_Sub_Steel", dir=(1, 0, 0), seg=6)
    # long horizontal side pipe with brackets
    zp = 1.55
    xp = hull_x(0, zp) + 0.07
    ext.seg((sx * xp, -6.2, zp), (sx * xp, 4.4, zp), 0.045, "M_Sub_HullDark", seg=10)
    for yb in (-5.8, -4.0, -2.0, 0.0, 2.0, 4.0):
        ext.box((sx * (xp - 0.04), yb, zp), (0.1, 0.06, 0.12), "M_Sub_HullDark")
    # upper secondary pipe
    zp2 = 3.35
    xp2 = hull_x(0, zp2) + 0.06
    ext.seg((sx * xp2, -5.0, zp2), (sx * xp2, 3.6, zp2), 0.03, "M_Sub_HullDark", seg=8)
    for yb in (-4.6, -2.0, 0.6, 3.2):
        ext.box((sx * (xp2 - 0.03), yb, zp2), (0.08, 0.05, 0.08), "M_Sub_HullDark")
    # small white side lights (reference: two lit dots low on the mid hull)
    for yl in (0.35, 0.75):
        xs = hull_x(yl, 1.15)
        lights_ext.box((sx * (xs + 0.02), yl, 1.15), (0.04, 0.22, 0.06), "M_Sub_LightCool")
    # rear side lights
    xs = hull_x(-8.2, 2.4)
    lights_ext.box((sx * (xs + 0.02), -8.2, 2.4), (0.04, 0.12, 0.06), "M_Sub_LightCool")
    lights_ext.box((sx * (xs + 0.02), -8.45, 2.4), (0.04, 0.08, 0.06), "M_Sub_LightRed")

# raised circumferential hull bands (frame lines like the reference)
def hull_band(b, y0, y1, off=0.018, N=96, skip_top=False):
    rings = []
    for y in (y0, y1):
        for o in (off, -0.03):
            w, zc, hh = section(y, inset=-o)
            rings.append([b.bm.verts.new((spt(-math.pi / 2 + j / N * math.tau, w, zc, hh)[0], y,
                                          spt(-math.pi / 2 + j / N * math.tau, w, zc, hh)[1])) for j in range(N)])
    a_out, a_in, b_out, b_in = rings
    fs = []
    for j in range(N):
        j2 = (j + 1) % N
        fs.append(b.bm.faces.new((a_out[j], a_out[j2], b_out[j2], b_out[j])))
        fs.append(b.bm.faces.new((a_in[j], a_in[j2], a_out[j2], a_out[j])))
        fs.append(b.bm.faces.new((b_out[j], b_out[j2], b_in[j2], b_in[j])))
    bmesh.ops.recalc_face_normals(b.bm, faces=fs)
    b.tag(fs, "M_Sub_Hull")


for yb in (-6.6, -4.6, -2.0, 2.2, 4.6):
    hull_band(ext, yb, yb + 0.1)
for yb in (7.2 + DB,):
    hull_band(ext, yb, yb + 0.08, off=0.012)

# keel skids
for sx in (-1, 1):
    zb = hull_zbot(0, 1.1)
    ext.boxr(sx * 1.0, sx * 1.22, -6.0, 5.0 + DB, -0.18, zb + 0.06, "M_Sub_HullDark")
    for yb in (-5.5, -3.0, -0.5, 2.0, 4.5, 4.5 + DB):
        ext.boxr(sx * 0.95, sx * 1.27, yb - 0.08, yb + 0.08, -0.2, zb + 0.08, "M_Sub_HullDark")
# bottom ballast grilles
for yb in (-3.5, 2.5):
    ext.boxr(-0.5, 0.5, yb - 0.6, yb + 0.6, -0.03, 0.05, "M_Sub_HullDark")
    for k in range(6):
        ext.boxr(-0.45, 0.45, yb - 0.5 + k * 0.2, yb - 0.44 + k * 0.2, -0.05, 0.0, "M_Sub_Rubber")

# ---- deck walkway, rails, gangway attach point
deck = B()
DECK_Z = 4.3
deck.boxr(-0.6, 0.6, -6.4, 4.6, DECK_Z - 0.06, DECK_Z, "M_Sub_Floor")
for yb in [-6.2 + i * 0.9 for i in range(12)]:
    deck.boxr(-0.55, 0.55, yb - 0.04, yb + 0.04, 4.05, DECK_Z - 0.06, "M_Sub_HullDark")
for sx in (-1, 1):
    deck.boxr(sx * 0.6, sx * 0.64, -6.4, 4.6, DECK_Z - 0.1, DECK_Z + 0.04, "M_Sub_Hazard")
o_deck = deck.finish("Deck_Walkway", "Exterior")

rails = B()
RAIL_H = 0.85
for sx in (-1, 1):
    segs = [(-6.2, 4.4)] if sx < 0 else [(-6.2, -0.75), (0.75, 4.4)]
    for (ya, yb) in segs:
        rails.seg((sx * 0.62, ya, DECK_Z + RAIL_H), (sx * 0.62, yb, DECK_Z + RAIL_H), 0.025, "M_Sub_HullDark")
        rails.seg((sx * 0.62, ya, DECK_Z + RAIL_H * 0.5), (sx * 0.62, yb, DECK_Z + RAIL_H * 0.5), 0.018, "M_Sub_HullDark")
        n = max(2, int((yb - ya) / 1.2) + 1)
        for k in range(n):
            y = ya + (yb - ya) * k / (n - 1)
            rails.seg((sx * 0.62, y, DECK_Z), (sx * 0.62, y, DECK_Z + RAIL_H), 0.022, "M_Sub_HullDark")
# curved pipe rail from the tower down to the deck (reference side view)
for sx in (-1, 1):
    rails.pipe([(sx * 0.75, 4.55, TOWER_TOP - 0.2), (sx * 0.75, 3.4, DECK_Z + 0.25), (sx * 0.75, -4.5, DECK_Z + 0.25),
                (sx * 0.75, -6.0, DECK_Z - 0.05)], 0.035, "M_Sub_HullDark")
o_rails = rails.finish("Deck_Rails", "Exterior")
empty("SP_GangwayAttach", "Gameplay", (0.62, 0.0, DECK_Z))

# ---- conning tower
tw = B()
tower_o = rrect(0, 5.8, 0.95, 1.2, 0.35, nc=6)
tower_in = rrect(0, 5.8, 0.89, 1.14, 0.29, nc=6)
# body + chamfered top
n = len(tower_o)
vb = [tw.bm.verts.new((x, y, 3.5)) for x, y in tower_o]
vm = [tw.bm.verts.new((x, y, TOWER_TOP - 0.07)) for x, y in tower_o]
vt = [tw.bm.verts.new((x, y, TOWER_TOP)) for x, y in tower_in]
fs = [tw.bm.faces.new(vb[::-1]), tw.bm.faces.new(vt)]
for k in range(n):
    k2 = (k + 1) % n
    fs.append(tw.bm.faces.new((vb[k], vb[k2], vm[k2], vm[k])))
    fs.append(tw.bm.faces.new((vm[k], vm[k2], vt[k2], vt[k])))
bmesh.ops.recalc_face_normals(tw.bm, faces=fs)
tw.tag(fs, "M_Sub_Hull")
o_tower = tw.finish("Tower", "Exterior")
bc = B(); bc.cyl((SHAFT.x, SHAFT.y, 4.6), SHAFT_R + 0.08, 3.2, "M_Sub_Hull", seg=32)
boolean(o_tower, cutter_obj(bc, "Cut_TowerShaft"))
post(o_tower)

td = B()
# tower front lights (two lit windows), side vents, grab rails, nav lights
for sx in (-1, 1):
    lights_ext.box((sx * 0.32, 7.0 + 0.01, 5.0), (0.22, 0.04, 0.08), "M_Sub_LightCool")
    td.box((sx * 0.32, 6.99, 5.0), (0.3, 0.04, 0.16), "M_Sub_HullDark")
    td.boxr(sx * 0.94, sx * 0.98, 5.2, 6.4, 4.35, 4.95, "M_Sub_HullDark")
    for k in range(4):
        td.boxr(sx * 0.96, sx * 1.0, 5.3, 6.3, 4.45 + k * 0.14, 4.5 + k * 0.14, "M_Sub_Rubber")
    td.cyl((sx * 0.97, 6.75, 4.9), 0.06, 0.08, "M_Sub_HullDark", dir=(1, 0, 0), seg=12)
    lights_ext.sphere((sx * 1.02, 6.75, 4.9), 0.045, "M_Sub_LightRed" if sx < 0 else "M_Sub_LightGreen", 10, 6)
    empty(f"LP_Nav{'Red' if sx < 0 else 'Green'}", "Lights", (sx * 1.1, 6.75, 4.9))
    # top side safety rails
    for y in (4.75, 5.8, 6.85):
        td.seg((sx * 0.86, y, TOWER_TOP), (sx * 0.86, y, TOWER_TOP + 0.55), 0.02, "M_Sub_HullDark")
    td.seg((sx * 0.86, 4.75, TOWER_TOP + 0.55), (sx * 0.86, 6.85, TOWER_TOP + 0.55), 0.022, "M_Sub_HullDark")
td.seg((-0.86, 6.85, TOWER_TOP + 0.55), (0.86, 6.85, TOWER_TOP + 0.55), 0.022, "M_Sub_HullDark")
td.seg((0, 6.85, TOWER_TOP), (0, 6.85, TOWER_TOP + 0.55), 0.02, "M_Sub_HullDark")
# hatch coaming
td.ring_prism(rrect(SHAFT.x, SHAFT.y, 0.64, 0.64, 0.64, nc=8), rrect(SHAFT.x, SHAFT.y, SHAFT_R, SHAFT_R, SHAFT_R, nc=8), "XY", TOWER_TOP - 0.02, TOWER_TOP + 0.15, "M_Sub_Hazard")
# antennas & masts (kept to the sides so the aft walkway stays clear)
for (x, y, h, r) in ((0.62, 6.55, 1.9, 0.035), (0.45, 6.62, 1.35, 0.025), (-0.62, 6.5, 1.6, 0.03)):
    td.cyl((x, y, TOWER_TOP + h / 2), r, h, "M_Sub_HullDark", seg=8, r2=r * 0.5)
    td.cyl((x, y, TOWER_TOP + 0.08), r * 2.2, 0.16, "M_Sub_HullDark", seg=10)
lights_ext.sphere((0.62, 6.55, TOWER_TOP + 1.92), 0.04, "M_Sub_LightRed", 8, 6)
empty("LP_Mast", "Lights", (0.62, 6.55, TOWER_TOP + 2.0))
td.box((-0.62, 5.0, TOWER_TOP + 0.22), (0.32, 0.4, 0.3), "M_Sub_HullDark")          # radar / sensor box
td.cyl((-0.62, 5.0, TOWER_TOP + 0.45), 0.12, 0.16, "M_Sub_HullDark", seg=16)
td.box((0.62, 4.95, TOWER_TOP + 0.12), (0.3, 0.3, 0.24), "M_Sub_HullDark")
lights_ext.box((0, 4.62, 5.05), (0.3, 0.04, 0.06), "M_Sub_LightWarm")                 # step light
empty("LP_Tower", "Lights", (0, 4.4, 5.6), rot=(-60, 0, 0))
# steps up the aft face of the tower
for k, (ya, yb, z) in enumerate(((4.25, 4.6, 5.05), (3.9, 4.25, 4.8), (3.55, 3.9, 4.55))):
    td.boxr(-0.45, 0.45, ya, yb, z - 0.06, z, "M_Sub_Floor")
    td.boxr(-0.45, 0.45, yb - 0.04, yb, z - 0.06, z + 0.003, "M_Sub_Hazard")
    for sx in (-1, 1):
        td.boxr(sx * 0.45, sx * 0.49, ya, yb, DECK_Z, z, "M_Sub_HullDark")
for sx in (-1, 1):
    td.pipe([(sx * 0.5, 3.55, DECK_Z + 0.9), (sx * 0.5, 4.55, TOWER_TOP + 0.6)], 0.022, "M_Sub_Steel")
    td.seg((sx * 0.5, 3.55, DECK_Z), (sx * 0.5, 3.55, DECK_Z + 0.9), 0.02, "M_Sub_Steel")
o_tower_det = td.finish("Tower_Details", "Exterior")

# hatch lid (hinged at the forward edge, opens upward)
HINGE = Vector((0, SHAFT.y + 0.66, TOWER_TOP + 0.19))
hl = B()
hl.cyl((SHAFT.x, SHAFT.y, TOWER_TOP + 0.19), 0.66, 0.08, "M_Sub_Hull", seg=32)
hl.torus((SHAFT.x, SHAFT.y, TOWER_TOP + 0.15), 0.6, 0.03, "M_Sub_Rubber", seg=32, seg2=6)
hl.torus((SHAFT.x, SHAFT.y, TOWER_TOP + 0.33), 0.2, 0.02, "M_Sub_PaintRed", seg=20, seg2=6)
for a in range(4):
    ang = a * math.pi / 2
    hl.seg((SHAFT.x, SHAFT.y, TOWER_TOP + 0.33), (SHAFT.x + cos(ang) * 0.2, SHAFT.y + sin(ang) * 0.2, TOWER_TOP + 0.33), 0.012, "M_Sub_PaintRed", seg=6)
hl.cyl((SHAFT.x, SHAFT.y, TOWER_TOP + 0.28), 0.04, 0.1, "M_Sub_Steel", seg=10)
hl.torus((SHAFT.x, SHAFT.y, TOWER_TOP + 0.08), 0.18, 0.016, "M_Sub_PaintRed", seg=20, seg2=6)  # inside wheel
hl.cyl((SHAFT.x, SHAFT.y, TOWER_TOP + 0.12), 0.035, 0.1, "M_Sub_Steel", seg=10)
for sx in (-0.3, 0.3):
    hl.cyl((sx, HINGE.y, HINGE.z), 0.05, 0.16, "M_Sub_HullDark", dir=(1, 0, 0), seg=10)
o_hatch = hl.finish("Hatch_Top_Lid", "Exterior", pivot=HINGE)
hinge_fixed = B()
for sx in (-0.45, 0.45):
    hinge_fixed.cyl((sx, HINGE.y, HINGE.z), 0.05, 0.12, "M_Sub_HullDark", dir=(1, 0, 0), seg=10)
    hinge_fixed.boxr(sx - 0.05, sx + 0.05, HINGE.y - 0.05, HINGE.y + 0.12, TOWER_TOP, HINGE.z, "M_Sub_HullDark")
hinge_fixed.seg((-0.5, HINGE.y, HINGE.z), (0.5, HINGE.y, HINGE.z), 0.02, "M_Sub_Steel", seg=8)

# ---- stern: V-tail + ventral fin, stern cap light
fins = B()
def fin(root, tip_dir, span, chord_root, chord_tip, thick, mat):
    root = Vector(root); d = Vector(tip_dir).normalized()
    pts = []
    for (s, y0, c) in ((0, 0, chord_root), (span, -0.35, chord_tip)):
        base = root + d * s + Vector((0, y0, 0))
        pts.append((base, c))
    side = d.cross(Vector((0, 1, 0))).normalized() * thick / 2
    vs = []
    for base, c in pts:
        for dy, sd in ((0.0, 1), (-c, 1), (-c, -1), (0.0, -1)):
            vs.append(fins.bm.verts.new(base + Vector((0, dy, 0)) + side * sd * (0.3 if dy != 0 else 1)))
    a, b2 = vs[:4], vs[4:]
    fs = [fins.bm.faces.new(a[::-1]), fins.bm.faces.new(b2)]
    for k in range(4):
        fs.append(fins.bm.faces.new((a[k], a[(k + 1) % 4], b2[(k + 1) % 4], b2[k])))
    bmesh.ops.recalc_face_normals(fins.bm, faces=fs)
    fins.tag(fs, mat)

for sx in (-1, 1):
    a = rad(35)
    y0 = -9.3
    root = Vector((sx * 0.4, y0, hull_ztop(y0, 0.4) - 0.1))
    fin(root, (sx * sin(a), 0, cos(a)), 1.25, 1.6, 0.9, 0.12, "M_Sub_Hull")
    lights_ext.sphere(root + Vector((sx * sin(a), 0, cos(a))) * 1.25 + Vector((0, -0.8, 0)), 0.04, "M_Sub_LightRed", 8, 6)
fin((0, -9.4, hull_zbot(-9.4, 0) + 0.1), (0, 0, -1), 0.75, 1.4, 0.9, 0.12, "M_Sub_Hull")
o_fins = fins.finish("Fins", "Exterior")
ext.cyl((0, ST1 - 0.3, section(ST1)[1]), 0.12, 0.12, "M_Sub_HullDark", dir=(0, 1, 0), seg=16)
lights_ext.cyl((0, ST1 - 0.37, section(ST1)[1]), 0.08, 0.03, "M_Sub_LightCool", dir=(0, 1, 0), seg=16)
empty("LP_NavWhite", "Lights", (0, ST1 - 0.5, section(ST1)[1]))

# ---- engines: exactly two pods, bottom-left and bottom-right at the stern
for side, sx in (("L", -1), ("R", 1)):
    eng = B()
    cx, cz = sx * 2.3, 0.55
    eng.cyl((cx, -9.45, cz), 0.62, 2.3, "M_Sub_Hull", dir=(0, 1, 0), seg=28)                 # nacelle body
    eng.cyl((cx, -7.95, cz), 0.62, 0.7, "M_Sub_Hull", dir=(0, 1, 0), seg=28, r2=0.22)        # nose cone
    eng.sphere((cx, -7.6, cz), 0.22, "M_Sub_HullDark", 16, 8)
    for yr in (-8.6, -9.2, -9.8, -10.3):
        eng.cyl((cx, yr, cz), 0.65, 0.08, "M_Sub_HullDark", dir=(0, 1, 0), seg=28)           # bands
    for k in range(8):
        ang = k / 8 * math.tau
        eng.box((cx + cos(ang) * 0.6, -9.45, cz + sin(ang) * 0.6), (0.05, 1.9, 0.05), "M_Sub_HullDark",
                )
    # duct shroud
    duct_o = [(cx + cos(a) * 0.82, cz + sin(a) * 0.82) for a in [k / 32 * math.tau for k in range(32)]]
    duct_i = [(cx + cos(a) * 0.68, cz + sin(a) * 0.68) for a in [k / 32 * math.tau for k in range(32)]]
    eng.ring_prism(duct_o, duct_i, "XZ", -10.4, -11.75, "M_Sub_HullDark")
    eng.torus((cx, -10.4, cz), 0.75, 0.08, "M_Sub_HullDark", dir=(0, 1, 0), seg=32, seg2=8)
    eng.cyl((cx, -11.0, cz), 0.3, 1.0, "M_Sub_HullDark", dir=(0, 1, 0), seg=20, r2=0.24)    # hub
    for k in range(4):                                                                     # stator vanes
        ang = k / 4 * math.tau + rad(45)
        eng.box((cx + cos(ang) * 0.5, -11.45, cz + sin(ang) * 0.5), (0.04, 0.3, 0.42), "M_Sub_HullDark",
                rot=(0, -math.degrees(ang) + 90, 0))
    # pylon to hull
    top = hull_zbot(-9.3, cx * 0.8) + 0.25
    eng.prism([(-8.0, cz), (-8.6, top), (-10.4, top), (-10.3, cz)], "YZ", cx - sx * 0.1 - 0.12, cx - sx * 0.1 + 0.12, "M_Sub_Hull")
    # horizontal stabiliser on the outboard side
    eng.boxr(cx + sx * 0.55, cx + sx * 1.25, -10.4, -9.2, cz - 0.04, cz + 0.04, "M_Sub_Hull")
    lights_ext.box((cx + sx * 1.24, -9.8, cz), (0.03, 0.3, 0.05), "M_Sub_LightRed" if sx < 0 else "M_Sub_LightGreen")
    eng.finish(f"Engine_{side}", "Exterior")
    # glow core (orange ring inside the duct, like the reference rear view)
    gl = B()
    gl.ring_prism([(cx + cos(a) * 0.67, cz + sin(a) * 0.62) for a in [k / 32 * math.tau for k in range(32)]],
                  [(cx + cos(a) * 0.36, cz + sin(a) * 0.36) for a in [k / 32 * math.tau for k in range(32)]],
                  "XZ", -11.5, -11.54, "M_Sub_HullDark")
    gl.ring_prism([(cx + cos(a) * 0.3, cz + sin(a) * 0.3) for a in [k / 32 * math.tau for k in range(32)]],
                  [(cx + cos(a) * 0.22, cz + sin(a) * 0.22) for a in [k / 32 * math.tau for k in range(32)]],
                  "XZ", -11.55, -11.58, "M_Sub_LightAmber")
    gl.cyl((cx, -11.56, cz), 0.07, 0.04, "M_Sub_LightAmber", dir=(0, 1, 0), seg=16)
    gl.finish(f"Engine_{side}_Glow", "Exterior")
    empty(f"LP_Engine_{side}", "Lights", (cx, -12.2, cz))
    # propeller (separate, pivot on the hub so it can spin around its axis)
    pr = B()
    for k in range(5):
        ang = k / 5 * math.tau
        M = Matrix.Translation((cx, -10.85, cz)) @ Matrix.Rotation(ang, 4, "Y") @ Matrix.Rotation(rad(30), 4, "Z")
        r = bmesh.ops.create_cube(pr.bm, size=1.0, matrix=M @ Matrix.Translation((0, 0, 0.42)) @ Matrix.Diagonal((0.24, 0.03, 0.44, 1)))
        pr.tag(faces_of(r["verts"]), "M_Sub_Copper")
    pr.cyl((cx, -10.85, cz), 0.2, 0.25, "M_Sub_Copper", dir=(0, 1, 0), seg=16)
    pr.finish(f"Engine_{side}_Propeller", "Exterior", pivot=(cx, -10.85, cz))

o_ext = ext.finish("Hull_Details", "Exterior")
o_hinge = hinge_fixed.finish("Hatch_Hinge", "Exterior")
o_lights = lights_ext.finish("Exterior_Lights", "Exterior")

exec(open(os.path.join(HERE, "build_submarine_interior.py"), encoding="utf-8").read())

# =================================================================== cleanup + export
for o in list(CUTTERS.objects):
    bpy.data.objects.remove(o, do_unlink=True)
bpy.data.collections.remove(CUTTERS)

for o in scene.objects:
    if o.type == "MESH":
        bm = bmesh.new(); bm.from_mesh(o.data)
        ng = [f for f in bm.faces if len(f.verts) > 4]
        if ng:
            bmesh.ops.triangulate(bm, faces=ng, quad_method="BEAUTY", ngon_method="BEAUTY")
        bm.to_mesh(o.data); bm.free()
tris = 0
for o in scene.objects:
    if o.type == "MESH":
        tris += sum(len(p.vertices) - 2 for p in o.data.polygons)
print("OBJECTS", len([o for o in scene.objects if o.type == "MESH"]), "TRIS", tris)

os.makedirs(os.path.dirname(FBX_PATH), exist_ok=True)
bpy.ops.export_scene.fbx(
    filepath=FBX_PATH, use_selection=False, object_types={"EMPTY", "MESH"},
    apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL", axis_forward="-Z", axis_up="Y",
    use_mesh_modifiers=True, mesh_smooth_type="OFF", use_tspace=True, add_leaf_bones=False,
    path_mode="AUTO", embed_textures=False, bake_space_transform=False)
import json
with open(os.path.join(HERE, "Submarine_groups.json"), "w") as fh:
    json.dump({o.name: GROUP_OF.get(o.name, "Exterior") for o in scene.objects}, fh, indent=1)
bpy.ops.wm.save_as_mainfile(filepath=BLEND_PATH)
print("EXPORTED", FBX_PATH)
