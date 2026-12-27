# Builds the hand-held repair tools and the open-water test environment (seabed + rocks).
# Run: blender --background --factory-startup --python build_props.py
# Writes Assets/Art/Submarine/Tools/SubTools.fbx, Assets/Art/Submarine/TestScene/Seabed.fbx and ArtSource/Submarine/Props.blend
#
# Tool convention (Blender): the grip is at the origin, the handle runs along +Z, the working end / face points to +Y.
# In Unity (bakeAxisConversion) that becomes: handle along +Y, face along +Z.
# Seabed: Blender X = Unity X, Blender Y = Unity Z (out to sea), Blender Z = Unity Y (up). Sea surface at Unity y = 5.2.
import bpy, bmesh, math, os, random
from math import sin, cos, radians as rad
from mathutils import Vector, Matrix, noise

HERE = os.path.dirname(os.path.abspath(__file__))
PROJ = os.path.abspath(os.path.join(HERE, "..", ".."))
TOOLS_FBX = os.path.join(PROJ, "Assets", "Art", "Submarine", "Tools", "SubTools.fbx")
SEABED_FBX = os.path.join(PROJ, "Assets", "Art", "Submarine", "TestScene", "Seabed.fbx")

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene

MATS = {}


def mat(name, rgb, metal=0.0, rough=0.5):
    if name in MATS:
        return MATS[name]
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    b = m.node_tree.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = (*rgb, 1)
    b.inputs["Metallic"].default_value = metal
    b.inputs["Roughness"].default_value = rough
    MATS[name] = m
    return m


for n, c, me, r in (("M_Sub_Steel", (0.55, 0.56, 0.55), 0.95, 0.25), ("M_Sub_Rubber", (0.02, 0.02, 0.02), 0, 0.85),
                    ("M_Sub_PaintRed", (0.35, 0.03, 0.02), 0.2, 0.5), ("M_Sub_PaintYellow", (0.6, 0.42, 0.04), 0.2, 0.5),
                    ("M_Sub_HullDark", (0.05, 0.05, 0.05), 0.9, 0.4), ("M_Sub_Copper", (0.5, 0.25, 0.1), 0.9, 0.4),
                    ("M_Sub_LightAmber", (1, 0.5, 0.1), 0, 0.4), ("M_Env_Seabed", (0.1, 0.1, 0.08), 0, 0.9),
                    ("M_Env_Rock", (0.06, 0.06, 0.07), 0, 0.85)):
    mat(n, c, me, r)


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

    def _m(self, c, d=(0, 0, 1), rot=None):
        d = Vector(d).normalized()
        q = Vector((0, 0, 1)).rotation_difference(d).to_matrix().to_4x4()
        if rot is not None:
            q = q @ rot
        return Matrix.Translation(c) @ q

    def box(self, c, s, m, rot=None):
        M = Matrix.Translation(c) @ (rot if rot is not None else Matrix()) @ Matrix.Diagonal((*s, 1))
        r = bmesh.ops.create_cube(self.bm, size=1.0, matrix=M)
        self.tag(r["verts"], m)

    def cyl(self, c, r, depth, m, d=(0, 0, 1), seg=16, r2=None):
        res = bmesh.ops.create_cone(self.bm, cap_ends=True, segments=seg, radius1=r, radius2=r if r2 is None else r2,
                                    depth=depth, matrix=self._m(Vector(c), d))
        self.tag(res["verts"], m)

    def seg(self, a, b, r, m, seg=10, r2=None):
        a, b = Vector(a), Vector(b)
        self.cyl((a + b) / 2, r, (b - a).length, m, d=b - a, seg=seg, r2=r2)

    def torus(self, c, R, r, m, d=(0, 0, 1), seg=24, seg2=8, arc=(0, 360)):
        M = self._m(Vector(c), d)
        rings = []
        for i in range(seg + 1):
            a = rad(arc[0] + (arc[1] - arc[0]) * i / seg)
            ring = []
            for j in range(seg2):
                b = j / seg2 * math.tau
                p = Vector(((R + r * cos(b)) * cos(a), (R + r * cos(b)) * sin(a), r * sin(b)))
                ring.append(self.bm.verts.new(M @ p))
            rings.append(ring)
        vs = [v for ring in rings for v in ring]
        for i in range(seg):
            for j in range(seg2):
                j2 = (j + 1) % seg2
                self.bm.faces.new((rings[i][j], rings[i + 1][j], rings[i + 1][j2], rings[i][j2]))
        self.tag(vs, m)

    def sphere(self, c, r, m, u=12, v=8, scale=(1, 1, 1)):
        res = bmesh.ops.create_uvsphere(self.bm, u_segments=u, v_segments=v, radius=r,
                                        matrix=Matrix.Translation(c) @ Matrix.Diagonal((*scale, 1)))
        self.tag(res["verts"], m)

    def prism(self, pts, z0, z1, m, rot=None):
        """Extrude a 2-D outline in the XZ plane (x, z) between y = z0..z1."""
        bot = [self.bm.verts.new((x, z0, z)) for x, z in pts]
        top = [self.bm.verts.new((x, z1, z)) for x, z in pts]
        n = len(pts)
        self.bm.faces.new(bot[::-1]); self.bm.faces.new(top)
        for k in range(n):
            self.bm.faces.new((bot[k], bot[(k + 1) % n], top[(k + 1) % n], top[k]))
        if rot is not None:
            bmesh.ops.transform(self.bm, matrix=rot, verts=bot + top)
        self.tag(bot + top, m)

    def finish(self, name, smooth_angle=40):
        bm = self.bm
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
        uvl = bm.loops.layers.uv.verify()
        for f in bm.faces:                                  # box UV, 1 unit = 1 m / 0.25 for small props
            n = f.normal
            ax = max(range(3), key=lambda i: abs(n[i]))
            for l in f.loops:
                co = l.vert.co
                u, v = [(co.y, co.z), (co.x, co.z), (co.x, co.y)][ax]
                l[uvl].uv = (u * 4, v * 4)
        for e in bm.edges:
            if len(e.link_faces) == 2:
                e.smooth = e.calc_face_angle(0) < rad(smooth_angle)
        me = bpy.data.meshes.new(name)
        bm.to_mesh(me); bm.free()
        for p in me.polygons:
            p.use_smooth = True
        for m in self.mats:
            me.materials.append(MATS[m])
        o = bpy.data.objects.new(name, me)
        scene.collection.objects.link(o)
        return o


# =================================================================== repair tools
TOOLS = []

# ---- wrench (heavy adjustable pipe wrench: the one you fix leaking pipes and engine fittings with)
w = B()
w.box((0, 0, 0.09), (0.03, 0.018, 0.34), "M_Sub_PaintRed")                 # I-beam handle
w.box((0, 0, 0.09), (0.012, 0.024, 0.34), "M_Sub_PaintRed")
w.box((0, 0, -0.03), (0.034, 0.026, 0.12), "M_Sub_Rubber")                 # grip sleeve
w.cyl((0, 0, -0.09), 0.012, 0.01, "M_Sub_Steel", d=(0, 1, 0), seg=10)      # hanging hole rim
w.box((0, 0, 0.29), (0.05, 0.03, 0.08), "M_Sub_Steel")                     # frame
w.box((0.0, 0, 0.37), (0.022, 0.026, 0.1), "M_Sub_Steel")                   # hook jaw shank
w.box((0.032, 0, 0.415), (0.064, 0.028, 0.028), "M_Sub_Steel")             # fixed jaw
w.box((0.03, 0, 0.345), (0.06, 0.03, 0.022), "M_Sub_Steel")                # sliding jaw
for k in range(5):
    w.box((0.032, 0, 0.358 + k * 0.006), (0.058, 0.032, 0.002), "M_Sub_HullDark")
w.cyl((-0.018, 0, 0.31), 0.017, 0.035, "M_Sub_Steel", d=(0, 0, 1), seg=14)   # adjuster knurl
for k in range(8):
    a = k / 8 * math.tau
    w.box((-0.018 + cos(a) * 0.017, sin(a) * 0.017, 0.31), (0.004, 0.004, 0.034), "M_Sub_HullDark")
TOOLS.append(w.finish("Tool_Wrench"))

# ---- hammer (lump / club hammer with a steel head, for knocking dented plates back and seating bolts)
h = B()
h.seg((0, 0, -0.1), (0, 0, 0.26), 0.015, "M_Sub_Copper", seg=12, r2=0.012)   # wooden-look handle (copper-brown)
h.seg((0, 0, -0.1), (0, 0, 0.05), 0.019, "M_Sub_Rubber", seg=12)            # grip
h.cyl((0, 0, -0.105), 0.021, 0.012, "M_Sub_Rubber", seg=12)
h.box((0, 0.005, 0.29), (0.038, 0.13, 0.045), "M_Sub_HullDark")             # head
h.cyl((0, 0.075, 0.29), 0.024, 0.022, "M_Sub_Steel", d=(0, 1, 0), seg=14)   # striking face
h.cyl((0, -0.06, 0.29), 0.022, 0.018, "M_Sub_Steel", d=(0, 1, 0), seg=14)
h.box((0, 0.0, 0.29), (0.04, 0.03, 0.05), "M_Sub_Steel")                     # wedge ring
TOOLS.append(h.finish("Tool_Hammer"))

# ---- welding torch (pistol grip, angled neck, nozzle; gas hose runs down from the grip)
t = B()
t.box((0, 0, 0.0), (0.035, 0.045, 0.13), "M_Sub_HullDark")                  # grip
t.box((0, 0.012, -0.002), (0.037, 0.022, 0.12), "M_Sub_Rubber")
t.box((0, 0.03, 0.02), (0.012, 0.014, 0.04), "M_Sub_PaintYellow")           # trigger
t.box((0, 0.01, 0.075), (0.04, 0.07, 0.03), "M_Sub_HullDark")              # head block
t.seg((0, 0.03, 0.08), (0, 0.14, 0.12), 0.013, "M_Sub_Copper", seg=10)      # neck
t.seg((0, 0.14, 0.12), (0, 0.2, 0.115), 0.016, "M_Sub_Steel", seg=12, r2=0.009)   # nozzle cone
t.cyl((0, 0.205, 0.115), 0.007, 0.012, "M_Sub_LightAmber", d=(0, 1, -0.1), seg=8)  # glowing tip
t.cyl((0.02, -0.005, 0.075), 0.012, 0.03, "M_Sub_PaintRed", d=(1, 0, 0), seg=10)  # gas valve
t.seg((0, -0.005, -0.065), (0, -0.02, -0.18), 0.011, "M_Sub_Rubber", seg=8)  # hose stub
t.torus((0, -0.005, -0.07), 0.014, 0.004, "M_Sub_Steel", seg=12, seg2=4)
TOOLS.append(t.finish("Tool_Welder"))

for o in TOOLS:
    o.select_set(True)

# =================================================================== seabed heightfield
SURFACE = 5.2
LAND = 5.6
DOCK_CX, DOCK_HW = -3.5, 8.5     # dock basin centre x and half width (gate opening)


def smooth(e0, e1, x):
    t = min(max((x - e0) / (e1 - e0), 0.0), 1.0)
    return t * t * (3 - 2 * t)


def height(x, z):
    d = max(-1.0 - 0.17 * max(0.0, z - 35.0), -24.0)
    trench = -32.0 * math.exp(-((z - 245.0) / 38.0) ** 2) * (0.65 + 0.35 * cos(x / 55.0))
    base = d + trench
    base += smooth(330, 405, z) * 34.0 + smooth(140, 205, abs(x)) * 34.0
    nv = noise.fractal(Vector((x / 38.0, z / 38.0, 0.3)), 0.6, 2.1, 5) * 3.0
    ridge = (1 - abs(noise.noise(Vector((x / 22.0, z / 22.0, 1.7))))) ** 3 * 2.5
    base += nv + ridge * smooth(60, 120, z)
    coast = 1.0 - smooth(28.0, 37.0, z)
    landed = base + (LAND - base) * coast
    ch = 1.0 - smooth(DOCK_HW - 0.5, DOCK_HW + 6.0, abs(x - DOCK_CX))
    channel_floor = -0.08 + (base + 0.08) * smooth(30.0, 85.0, z)
    channel_floor = min(channel_floor, -0.08)
    return landed + (channel_floor - landed) * ch


X0, X1, Z0, Z1, STEP = -228.0, 228.0, 27.6, 432.0, 3.0
nx = int((X1 - X0) / STEP) + 1
nz = int((Z1 - Z0) / STEP) + 1
bm = bmesh.new()
grid = []
for j in range(nz):
    z = Z0 + j * STEP
    row = []
    for i in range(nx):
        x = X0 + i * STEP
        row.append(bm.verts.new((x, z, height(x, z))))
    grid.append(row)
for j in range(nz - 1):
    for i in range(nx - 1):
        bm.faces.new((grid[j][i], grid[j][i + 1], grid[j + 1][i + 1], grid[j + 1][i]))
uvl = bm.loops.layers.uv.verify()
for f in bm.faces:
    for l in f.loops:
        l[uvl].uv = (l.vert.co.x / 8.0, l.vert.co.y / 8.0)
me = bpy.data.meshes.new("Seabed")
bm.to_mesh(me); bm.free()
for p in me.polygons:
    p.use_smooth = True
me.materials.append(MATS["M_Env_Seabed"])
seabed = bpy.data.objects.new("Seabed", me)
scene.collection.objects.link(seabed)

# =================================================================== rocks (unit size, scaled + scattered in Unity)
ROCKS = [seabed]
random.seed(3)
for k in range(6):
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=4, radius=0.5)
    off = Vector((random.random() * 50, random.random() * 50, random.random() * 50))
    sc = Vector((random.uniform(0.8, 1.3), random.uniform(0.8, 1.3), random.uniform(0.55, 1.0)))
    for v in bm.verts:
        p = v.co.copy()
        n = p.normalized()
        dsp = noise.fractal(p * 2.2 + off, 0.55, 2.0, 5) * 0.16 + noise.noise(p * 6 + off) * 0.03
        facet = abs(noise.noise(p * 1.3 + off * 2)) * 0.12                     # chunky faceted planes
        v.co = p + n * (dsp - facet)
        v.co.x *= sc.x; v.co.y *= sc.y; v.co.z *= sc.z
        if v.co.z < -0.25 * sc.z:                                                   # flat-ish base
            v.co.z = -0.25 * sc.z + (v.co.z + 0.25 * sc.z) * 0.25
    uvl = bm.loops.layers.uv.verify()
    bm.normal_update()
    for f in bm.faces:
        ax = max(range(3), key=lambda i: abs(f.normal[i]))
        for l in f.loops:
            co = l.vert.co
            l[uvl].uv = [(co.y, co.z), (co.x, co.z), (co.x, co.y)][ax]
    me = bpy.data.meshes.new(f"Rock_{k + 1:02d}")
    bm.to_mesh(me); bm.free()
    for p in me.polygons:
        p.use_smooth = True
    me.materials.append(MATS["M_Env_Rock"])
    o = bpy.data.objects.new(me.name, me)
    o.location = (k * 2.0 - 5, -6, 0)
    scene.collection.objects.link(o)
    ROCKS.append(o)


# =================================================================== export
def export(objs, path):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    bpy.ops.object.select_all(action="DESELECT")
    saved = {}
    for o in objs:
        saved[o.name] = o.location.copy()
        o.location = (0, 0, 0) if o.name != "Seabed" else o.location
        o.select_set(True)
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={"MESH"}, apply_unit_scale=True,
                             apply_scale_options="FBX_SCALE_ALL", axis_forward="-Z", axis_up="Y", mesh_smooth_type="OFF",
                             use_tspace=True, add_leaf_bones=False, path_mode="AUTO", embed_textures=False,
                             bake_space_transform=False)
    for o in objs:
        o.location = saved[o.name]
    print("EXPORTED", path)


for k, o in enumerate(TOOLS):
    o.location = (k * 0.3, 0, 0)
export(TOOLS, TOOLS_FBX)
export(ROCKS, SEABED_FBX)
tris = sum(len(p.vertices) - 2 for o in scene.objects for p in o.data.polygons)
print("PROPS TRIS", tris)
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(HERE, "Props.blend"))
