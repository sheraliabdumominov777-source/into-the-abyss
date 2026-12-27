"""Main menu backdrop: the giant maw of the abyss (arched plated head, rows of teeth, glowing yellow eye slits,
tentacles) and the rocks the diver stands on. Background art for the menu only, not a game monster.

blender --background --factory-startup --python ArtSource/Menu/build_menu_backdrop.py
-> Assets/Art/Menu/MenuBackdrop.fbx (+ .blend next to this script)
The mouth faces Blender -Y (front view).
"""
import bpy, bmesh, math, os, random
from mathutils import Vector, Matrix

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.normpath(os.path.join(HERE, "..", ".."))
OUT_DIR = os.path.join(ROOT, "Assets", "Art", "Menu")
os.makedirs(OUT_DIR, exist_ok=True)
FBX_PATH = os.path.join(OUT_DIR, "MenuBackdrop.fbx")
BLEND_PATH = os.path.join(HERE, "MenuBackdrop.blend")

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
rnd = random.Random(7)

MATS = {}


def mat(name, color, emit=None):
    if name in MATS:
        return MATS[name]
    m = bpy.data.materials.new(name)
    m.diffuse_color = (*color, 1)
    m.use_nodes = True
    b = m.node_tree.nodes.get("Principled BSDF")
    b.inputs["Base Color"].default_value = (*color, 1)
    b.inputs["Roughness"].default_value = 0.7
    if emit:
        b.inputs["Emission Color"].default_value = (*emit, 1)
        b.inputs["Emission Strength"].default_value = 6.0
    MATS[name] = m
    return m


M_SHELL = mat("MB_Shell", (0.16, 0.24, 0.29))
M_PLATE = mat("MB_Plate", (0.22, 0.31, 0.36))
M_RUST = mat("MB_Rust", (0.42, 0.22, 0.12))
M_MOUTH = mat("MB_Mouth", (0.02, 0.04, 0.06))
M_GUM = mat("MB_Gum", (0.10, 0.12, 0.15))
M_TOOTH = mat("MB_Tooth", (0.42, 0.48, 0.50))
M_EYE = mat("MB_Eye", (1.0, 0.72, 0.1), emit=(1.0, 0.66, 0.08))
M_TENT = mat("MB_Tentacle", (0.13, 0.21, 0.26))
M_ROCK = mat("MB_Rock", (0.17, 0.21, 0.25))
M_ROCKTOP = mat("MB_RockTop", (0.24, 0.29, 0.33))
M_FLOOR = mat("MB_Floor", (0.08, 0.14, 0.17))


def obj_from_bm(name, bm, material, parent=None, smooth=False):
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    o = bpy.data.objects.new(name, me)
    scene.collection.objects.link(o)
    if isinstance(material, list):
        for m in material:
            o.data.materials.append(m)
    else:
        o.data.materials.append(material)
    for p in o.data.polygons:
        p.use_smooth = smooth
    if parent:
        o.parent = parent
    return o


def empty(name, loc=(0, 0, 0), parent=None):
    e = bpy.data.objects.new(name, None)
    scene.collection.objects.link(e)
    e.location = loc
    if parent:
        e.parent = parent
    return e


# ====================================================================== the head
# A big arched shell: half an ellipsoid, open at the front where the mouth is.
root = empty("MenuMaw")
RX, RY, RZ = 16.0, 12.0, 15.0          # half sizes (wide, deep, tall)
MOUTH_W, MOUTH_H = 9.5, 7.2           # mouth ellipse half sizes in the front face
MOUTH_Z = 0.8                          # mouth centre height


def shell():
    bm = bmesh.new()
    seg_u, seg_v = 48, 24
    verts = []
    for j in range(seg_v + 1):
        v = j / seg_v * (math.pi * 0.5 + 0.25)         # from the top down past the equator
        row = []
        for i in range(seg_u):
            u = i / seg_u * math.tau
            x = math.sin(v) * math.cos(u) * RX
            y = math.sin(v) * math.sin(u) * RY
            z = math.cos(v) * RZ - 3.0
            # plates: slight ridges
            ridge = 1.0 + 0.025 * math.cos(u * 12) * math.sin(v * 3)
            row.append(bm.verts.new((x * ridge, y * ridge, z)))
        verts.append(row)
    for j in range(seg_v):
        for i in range(seg_u):
            a, b = verts[j][i], verts[j][(i + 1) % seg_u]
            c, d = verts[j + 1][(i + 1) % seg_u], verts[j + 1][i]
            # leave the mouth open: front faces (y < 0) inside the mouth ellipse
            cx = (a.co.x + c.co.x) / 2
            cz = (a.co.z + c.co.z) / 2
            cy = (a.co.y + c.co.y) / 2
            if cy < 0 and (cx / MOUTH_W) ** 2 + ((cz - MOUTH_Z) / MOUTH_H) ** 2 < 1.0:
                continue
            bm.faces.new((a, b, c, d))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return obj_from_bm("Maw_Shell", bm, M_SHELL, root, smooth=True)


shell()


def ring_point(t, sx=1.0, sz=1.0, inset=0.0):
    """Point on the mouth rim (t: 0..2pi, 0 = right), pushed onto the shell front."""
    x = math.cos(t) * MOUTH_W * sx
    z = MOUTH_Z + math.sin(t) * MOUTH_H * sz
    # the shell's front y at (x, z)
    zz = (z + 3.0) / RZ
    k = 1.0 - (x / RX) ** 2 - zz ** 2
    y = -RY * math.sqrt(max(0.02, k))
    return Vector((x, y + inset, z))


# lip: a thick rim of plates around the mouth
def lip():
    bm = bmesh.new()
    n = 64
    rings = []
    for s, (sc, dy) in enumerate([(1.0, -0.6), (1.08, -1.4), (1.16, -0.4)]):
        rings.append([bm.verts.new(ring_point(i / n * math.tau, sc, sc, dy)) for i in range(n)])
    for r in range(len(rings) - 1):
        for i in range(n):
            bm.faces.new((rings[r][i], rings[r][(i + 1) % n], rings[r + 1][(i + 1) % n], rings[r + 1][i]))
    return obj_from_bm("Maw_Lip", bm, M_PLATE, root, smooth=True)


lip()


# the dark throat behind the teeth
def throat():
    bm = bmesh.new()
    n = 48
    front = [bm.verts.new(ring_point(i / n * math.tau, 0.98, 0.98, 0.3)) for i in range(n)]
    back = bm.verts.new((0, 4.0, MOUTH_Z - 1.0))
    mid = [bm.verts.new((v.co.x * 0.6, v.co.y * 0.2 + 1.5, MOUTH_Z + (v.co.z - MOUTH_Z) * 0.6)) for v in front]
    for i in range(n):
        j = (i + 1) % n
        bm.faces.new((front[i], front[j], mid[j], mid[i]))
        bm.faces.new((mid[i], mid[j], back))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bmesh.ops.reverse_faces(bm, faces=bm.faces)
    return obj_from_bm("Maw_Throat", bm, M_MOUTH, root, smooth=True)


throat()


# teeth: upper row hangs down, lower row points up, a second smaller row behind
def tooth(bm, base, tip, width):
    d = (tip - base).normalized()
    side = d.cross(Vector((0, 1, 0)))
    if side.length < 1e-3:
        side = Vector((1, 0, 0))
    side.normalize()
    fwd = side.cross(d).normalized()
    b0 = bm.verts.new(base + side * width)
    b1 = bm.verts.new(base - side * width * 0.5 + fwd * width * 0.8)
    b2 = bm.verts.new(base - side * width * 0.5 - fwd * width * 0.8)
    t = bm.verts.new(tip)
    for f in ((b0, b1, t), (b1, b2, t), (b2, b0, t), (b0, b2, b1)):
        bm.faces.new(f)


def teeth():
    bm = bmesh.new()
    rnd2 = random.Random(3)
    for row, (scale, inset, lenk) in enumerate([(0.97, -0.2, 1.0), (0.86, 1.2, 0.7)]):
        count = 9 if row == 0 else 7
        for k in range(count):
            # upper arc (t from 20deg to 160deg) and lower arc (200..340)
            for upper in (True, False):
                t0, t1 = (math.radians(14), math.radians(166)) if upper else (math.radians(206), math.radians(334))
                t = t0 + (t1 - t0) * (k + 0.5) / count
                base = ring_point(t, scale, scale, inset)
                centre = Vector((0, base.y + 1.5, MOUTH_Z))
                inward = (centre - base)
                inward.y = 0
                inward.normalize()
                mid = 1.0 - abs((k + 0.5) / count - 0.5) * 1.2
                L = (3.0 if upper else 2.4) * lenk * (0.7 + 0.6 * mid) * (0.85 + 0.3 * rnd2.random())
                tip = base + inward * L + Vector((0, 0.4, 0))
                tooth(bm, base, tip, 0.75 * lenk * (0.8 + 0.4 * mid))
    obj_from_bm("Maw_Teeth", bm, M_TOOTH, root)


teeth()


# plates: a segmented armour arch above the mouth, and a few ridges over the dome
def bands():
    bm = bmesh.new()
    segs = 9
    for k in range(segs):
        t0 = math.radians(4) + (math.radians(172) * k / segs)
        t1 = math.radians(4) + (math.radians(172) * (k + 0.92) / segs)
        quads = []
        for (sc, dy) in [(1.22, -0.9), (1.62, -0.7)]:
            quads.append([bm.verts.new(ring_point(t0 + (t1 - t0) * i / 3, sc, sc * 1.05, dy)) for i in range(4)])
        for i in range(3):
            bm.faces.new((quads[0][i], quads[0][i + 1], quads[1][i + 1], quads[1][i]))
    for b in (-2, -1, 0, 1, 2):
        u0 = b * 0.3
        pts = []
        for st in range(16):
            v = -0.25 + st / 15 * 1.5
            x = math.sin(u0) * RX * 1.02
            yv = math.sin(v) * RY * 1.03 * math.cos(u0 * 0.7)
            zv = (math.cos(v) * RZ * math.cos(u0 * 0.9)) - 3.0 + 0.2
            pts.append(Vector((x, yv, zv)))
        prev = None
        for pt in pts:
            a = bm.verts.new(pt + Vector((-0.8, 0, 0)))
            c = bm.verts.new(pt + Vector((0.8, 0, 0)))
            if prev:
                bm.faces.new((prev[0], prev[1], c, a))
            prev = (a, c)
    obj_from_bm("Maw_Bands", bm, M_PLATE, root)


bands()


# eyes: yellow slits along the arch, three a side
def eyes():
    bm = bmesh.new()
    for side in (-1, 1):
        for k, t in enumerate([math.radians(a) for a in (18, 40, 62)]):
            tt = t if side > 0 else math.pi - t
            p = ring_point(tt, 1.12, 1.12, -0.6)
            tang = Vector((-math.sin(tt) * MOUTH_W, 0, math.cos(tt) * MOUTH_H)).normalized()
            L, W = 1.5 - k * 0.15, 0.32
            out = Vector((0, -1, 0))
            n = 10
            ring = []
            for i in range(n):
                a = i / n * math.tau
                q = p + tang * math.cos(a) * L + tang.cross(out).normalized() * math.sin(a) * W + out * 0.25
                ring.append(bm.verts.new(q))
            c = bm.verts.new(p + out * 0.45)
            for i in range(n):
                bm.faces.new((ring[i], ring[(i + 1) % n], c))
    obj_from_bm("Maw_Eyes", bm, M_EYE, root, smooth=True)


eyes()


# ====================================================================== tentacles (each its own object, origin at the root)
def tentacle(name, start, ctrl, end, r0, r1):
    cu = bpy.data.curves.new(name, "CURVE")
    cu.dimensions = "3D"
    sp = cu.splines.new("BEZIER")
    sp.bezier_points.add(2)
    pts = [Vector(start), Vector(ctrl), Vector(end)]
    for i, p in enumerate(pts):
        bp = sp.bezier_points[i]
        bp.co = p - Vector(start)
        bp.handle_left_type = bp.handle_right_type = "AUTO"
        bp.radius = [1.0, 0.65, 0.25][i]
    cu.bevel_depth = r0
    cu.bevel_resolution = 3
    cu.resolution_u = 16
    o = bpy.data.objects.new(name, cu)
    scene.collection.objects.link(o)
    o.location = start
    o.data.materials.append(M_TENT)
    bpy.context.view_layer.objects.active = o
    o.select_set(True)
    bpy.ops.object.convert(target="MESH")
    o = bpy.context.view_layer.objects.active
    o.select_set(False)
    for p in o.data.polygons:
        p.use_smooth = True
    # suckers / plate rings
    o.parent = root
    o.matrix_parent_inverse = root.matrix_world.inverted()
    return o


T = [
    ("Tentacle_L1", (-11, 6, 4), (-26, 2, 26), (-10, -6, 30)),
    ("Tentacle_L2", (-13, 4, -1), (-34, -6, 8), (-30, -18, 22)),
    ("Tentacle_L3", (-12, 2, -4), (-30, -14, -6), (-42, -10, 6)),
    ("Tentacle_R1", (11, 6, 4), (24, 4, 28), (36, -4, 22)),
    ("Tentacle_R2", (13, 4, -1), (32, -8, 4), (40, -20, 16)),
    ("Tentacle_R3", (12, 2, -4), (26, -16, -8), (44, -14, -4)),
    ("Tentacle_B1", (-4, 9, 8), (-8, 18, 30), (8, 14, 40)),
    ("Tentacle_B2", (5, 9, 8), (16, 20, 26), (24, 8, 40)),
]
for name, a, c, b in T:
    tentacle(name, a, c, b, 2.2 if "B" not in name else 1.8, 0.2)


# ====================================================================== rocks + floor (the diver's ledge)
def rock(name, loc, size, seed, flat=0.55):
    r = random.Random(seed)
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=1, radius=1.0)
    for v in bm.verts:
        v.co.x *= size[0] * (0.85 + 0.3 * r.random())
        v.co.y *= size[1] * (0.85 + 0.3 * r.random())
        v.co.z *= size[2] * (0.75 + 0.3 * r.random())
        if v.co.z > size[2] * flat:
            v.co.z = size[2] * flat + (v.co.z - size[2] * flat) * 0.25
    o = obj_from_bm(name, bm, [M_ROCK, M_ROCKTOP])
    for p in o.data.polygons:
        if p.normal.z > 0.6:
            p.material_index = 1
    o.location = loc
    o.rotation_euler = (0, 0, r.random() * math.tau)
    return o


rocks = empty("MenuRocks")
spots = [
    ((0, 0, -0.6), (3.2, 2.6, 1.6)),        # the ledge under the diver
    ((-3.4, 1.0, -1.0), (2.6, 2.2, 1.3)),
    ((3.2, -0.6, -1.2), (2.4, 2.0, 1.4)),
    ((-7.5, -2.5, -0.8), (3.4, 2.6, 2.0)),
    ((7.8, -2.0, -0.2), (3.6, 2.8, 2.6)),
    ((-11, 2, -1.5), (4.0, 3.0, 2.0)),
    ((11.5, 3, -0.5), (3.0, 3.0, 3.2)),
    ((-1.5, -3.5, -1.8), (2.2, 1.6, 1.0)),
    ((1.8, -4.2, -1.9), (2.4, 1.8, 1.1)),
    ((-5, 6, -1.6), (3.0, 2.0, 1.2)),
    ((6, 7, -1.4), (3.2, 2.2, 1.4)),
]
for i, (loc, size) in enumerate(spots):
    rk = rock(f"Rock_{i:02d}", loc, size, 100 + i)
    rk.parent = rocks

bm = bmesh.new()
bmesh.ops.create_grid(bm, x_segments=24, y_segments=24, size=120)
for v in bm.verts:
    v.co.z = -2.2 + 1.2 * math.sin(v.co.x * 0.08) * math.cos(v.co.y * 0.07) + rnd.random() * 0.6
fl = obj_from_bm("Seafloor", bm, M_FLOOR, smooth=True)
fl.parent = rocks

# ====================================================================== export
for o in scene.objects:
    o.select_set(False)
bpy.ops.export_scene.fbx(
    filepath=FBX_PATH, use_selection=False, object_types={"EMPTY", "MESH"},
    apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL", axis_forward="-Z", axis_up="Y",
    use_mesh_modifiers=True, mesh_smooth_type="FACE", use_tspace=False, add_leaf_bones=False,
    path_mode="AUTO", embed_textures=False, bake_space_transform=False)
bpy.ops.wm.save_as_mainfile(filepath=BLEND_PATH)
tris = sum(len(o.data.polygons) for o in scene.objects if o.type == "MESH")
print(f"[MenuBackdrop] exported {len([o for o in scene.objects if o.type == 'MESH'])} meshes, ~{tris} faces -> {FBX_PATH}")
