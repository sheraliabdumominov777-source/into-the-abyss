# Builds the cartoon scuba diver player character for "Into The Abyss".
# Run: blender --background --factory-startup --python build_diver.py -- <out_dir> <fbx_path>
import bpy, bmesh, math, sys, os
from mathutils import Vector, Matrix, Quaternion

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
OUT_DIR = argv[0] if len(argv) > 0 else os.path.dirname(os.path.abspath(__file__))
FBX_PATH = argv[1] if len(argv) > 1 else os.path.join(OUT_DIR, "Diver.fbx")

# ---------------------------------------------------------------- scene reset
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
scene.render.fps = 30

def srgb(h):
    h = h.lstrip("#")
    c = [int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)]
    lin = [x / 12.92 if x <= 0.04045 else ((x + 0.055) / 1.055) ** 2.4 for x in c]
    return (*lin, 1.0)

# ---------------------------------------------------------------- materials
MATS = [  # name, color, roughness, emission
    ("M_Suit",    "#1F5FD9", 0.55, 0),
    ("M_Dark",    "#17181F", 0.7, 0),
    ("M_Accent",  "#F5C21B", 0.45, 0),
    ("M_Visor",   "#1E6BFF", 0.05, 0.35),
    ("M_Metal",   "#8E949E", 0.3, 0),
    ("M_Screen",  "#3FD6FF", 0.2, 2.0),
    ("M_Tank",    "#F5C21B", 0.35, 0),
    ("M_Outline", "#05060A", 1.0, 0),
]
MI = {}
mats = []
for i, (n, col, rough, emit) in enumerate(MATS):
    m = bpy.data.materials.new(n)
    m.use_nodes = True
    b = m.node_tree.nodes.get("Principled BSDF")
    b.inputs["Base Color"].default_value = srgb(col)
    b.inputs["Roughness"].default_value = rough
    if emit:
        b.inputs["Emission Color"].default_value = srgb(col)
        b.inputs["Emission Strength"].default_value = emit
    if n == "M_Metal":
        b.inputs["Metallic"].default_value = 0.8
    if n == "M_Outline":
        m.use_backface_culling = True
    MI[n] = i
    mats.append(m)

# ---------------------------------------------------------------- skeleton
deg = math.radians
A = deg(24)  # arm angle out from vertical
def arm_pts(side):
    s = 1 if side == "L" else -1
    sh = Vector((0.205 * s, 0.0, 0.92))
    d = Vector((math.sin(A) * s, 0, -math.cos(A)))
    el = sh + d * 0.19
    wr = el + d * 0.18
    ha = wr + d * 0.10
    return sh, el, wr, ha

BONES = {  # name: (head, tail, parent)
    "Root":  ((0, 0, 0), (0, 0, 0.15), None),
    "Hips":  ((0, 0, 0.56), (0, 0, 0.66), "Root"),
    "Spine": ((0, 0, 0.66), (0, 0, 0.80), "Hips"),
    "Chest": ((0, 0, 0.80), (0, 0, 0.98), "Spine"),
    "Neck":  ((0, 0, 0.98), (0, 0, 1.04), "Chest"),
    "Head":  ((0, 0, 1.04), (0, 0, 1.46), "Neck"),
}
for side, s in (("L", 1), ("R", -1)):
    sh, el, wr, ha = arm_pts(side)
    BONES[f"UpperArm.{side}"] = (tuple(sh), tuple(el), "Chest")
    BONES[f"LowerArm.{side}"] = (tuple(el), tuple(wr), f"UpperArm.{side}")
    BONES[f"Hand.{side}"] = (tuple(wr), tuple(ha), f"LowerArm.{side}")
    x = 0.105 * s
    BONES[f"UpperLeg.{side}"] = ((x, 0, 0.54), (x, 0, 0.33), "Hips")
    BONES[f"LowerLeg.{side}"] = ((x, 0, 0.33), (x, 0, 0.13), f"UpperLeg.{side}")
    BONES[f"Foot.{side}"] = ((x, 0, 0.13), (x, -0.12, 0.05), f"LowerLeg.{side}")
    BONES[f"Fin.{side}"] = ((x, -0.12, 0.05), (x, -0.36, 0.03), f"Foot.{side}")
BONE_NAMES = list(BONES.keys())
BI = {n: i for i, n in enumerate(BONE_NAMES)}

# ---------------------------------------------------------------- geometry builder
bm = bmesh.new()
dl = bm.verts.layers.deform.verify()

def finish(verts, mat, weights):
    """weights: bone name, or callable(v)->{bone: w}"""
    vs = set(verts)
    faces = {f for v in verts for f in v.link_faces if all(x in vs for x in f.verts)}
    for f in faces:
        f.material_index = MI[mat]
        f.smooth = True
    for v in verts:
        w = weights(v) if callable(weights) else {weights: 1.0}
        for b, val in w.items():
            v[dl][BI[b]] = val
    return verts

def xform(verts, loc, scale=(1, 1, 1), rot=None):
    M = Matrix.Translation(Vector(loc))
    if rot is not None:
        M = M @ (rot.to_matrix().to_4x4() if isinstance(rot, Quaternion) else rot)
    M = M @ Matrix.Diagonal((*scale, 1))
    bmesh.ops.transform(bm, matrix=M, verts=verts)

def sphere(loc, scale, mat, bone, rot=None, seg=24, rings=14):
    r = bmesh.ops.create_uvsphere(bm, u_segments=seg, v_segments=rings, radius=1.0)
    v = r["verts"]; xform(v, loc, scale, rot)
    return finish(v, mat, bone)

def cyl(loc, radius, depth, mat, bone, rot=None, seg=20, r2=None, scale_xy=(1, 1)):
    r = bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=seg,
                              radius1=radius, radius2=r2 if r2 is not None else radius, depth=depth)
    v = r["verts"]; xform(v, loc, (scale_xy[0], scale_xy[1], 1), rot)
    return finish(v, mat, bone)

def box(loc, size, mat, bone, rot=None, bevel=0.012, taper=None):
    r = bmesh.ops.create_cube(bm, size=1.0)
    v = r["verts"]
    if taper:  # taper(v) mutates unit cube vertex
        for vv in v: taper(vv)
    if bevel > 0:
        edges = list({e for vv in v for e in vv.link_edges})
        sx = min(size)
        bmesh.ops.bevel(bm, geom=edges + v, offset=min(bevel / sx, 0.45), segments=3,
                        profile=0.5, affect='EDGES', clamp_overlap=True)
    # recollect verts of this new piece: everything without a deform weight yet
    v = [vv for vv in bm.verts if not vv[dl].keys()]
    xform(v, loc, size, rot)
    return finish(v, mat, bone)

def track(direction):
    return Vector(direction).normalized().to_track_quat('Z', 'Y')

def capsule(p0, p1, r, mat, bone, extra=0.3, seg=20):
    p0, p1 = Vector(p0), Vector(p1)
    mid = (p0 + p1) / 2
    L = (p1 - p0).length
    return sphere(mid, (r, r, L / 2 + r * extra), mat, bone, rot=track(p1 - p0), seg=seg)

def bez(p0, p1, p2, p3, t):
    u = 1 - t
    return p0 * u ** 3 + p1 * 3 * u * u * t + p2 * 3 * u * t * t + p3 * t ** 3

def tube(ctrl, radius, mat, wfunc, steps=24, seg=10):
    ctrl = [Vector(c) for c in ctrl]
    pts = [bez(*ctrl, i / steps) for i in range(steps + 1)]
    rings = []
    for i, p in enumerate(pts):
        tan = (pts[min(i + 1, steps)] - pts[max(i - 1, 0)]).normalized()
        q = tan.to_track_quat('Z', 'Y')
        ring = []
        for k in range(seg):
            a = 2 * math.pi * k / seg
            off = q @ Vector((math.cos(a) * radius, math.sin(a) * radius, 0))
            nv = bm.verts.new(p + off)
            nv[dl]  # ensure layer
            ring.append(nv)
        rings.append(ring)
    for i in range(steps):
        for k in range(seg):
            a, b = rings[i][k], rings[i][(k + 1) % seg]
            c, d = rings[i + 1][(k + 1) % seg], rings[i + 1][k]
            bm.faces.new((a, b, c, d))
    bm.faces.new(list(reversed(rings[0])))
    bm.faces.new(rings[-1])
    verts = [v for r in rings for v in r]
    t_of = {}
    for i, r in enumerate(rings):
        for v in r: t_of[v] = i / steps
    return finish(verts, mat, lambda v: wfunc(t_of[v]))

# ---- HEAD / HELMET (bone Head)
H = "Head"
HC = Vector((0, 0, 1.22))
sphere(HC, (0.27, 0.26, 0.265), "M_Dark", H, seg=32, rings=20)                   # helmet shell
sphere(HC + Vector((0, 0.005, 0.004)), (0.075, 0.268, 0.268), "M_Accent", H, seg=24, rings=20)  # yellow center stripe
sphere(Vector((0, -0.165, 1.225)), (0.245, 0.13, 0.17), "M_Dark", H, seg=32, rings=16)       # visor frame
sphere(Vector((0, -0.19, 1.228)), (0.215, 0.115, 0.142), "M_Visor", H, seg=32, rings=16)      # visor glass
sphere(Vector((-0.08, -0.29, 1.27)), (0.045, 0.012, 0.03), "M_Screen", H,
       rot=Matrix.Rotation(deg(-25), 4, 'Y'), seg=12, rings=8)                                # visor glint
for s in (1, -1):
    rotx = Matrix.Rotation(deg(90), 4, 'Y')
    cyl(Vector((0.262 * s, 0.0, 1.21)), 0.095, 0.07, "M_Accent", H, rot=rotx, seg=24)      # ear pod
    cyl(Vector((0.30 * s, 0.0, 1.21)), 0.05, 0.02, "M_Dark", H, rot=rotx, seg=20)          # pod center
    box(Vector((0.262 * s, 0.0, 1.31)), (0.05, 0.05, 0.06), "M_Accent", H)                 # pod top block
# regulator mouthpiece
rotf = Matrix.Rotation(deg(90), 4, 'X')
cyl(Vector((0, -0.215, 1.03)), 0.075, 0.09, "M_Dark", H, rot=rotf, seg=24)
cyl(Vector((0, -0.265, 1.03)), 0.05, 0.03, "M_Metal", H, rot=rotf, seg=20)
cyl(Vector((0, -0.28, 1.03)), 0.032, 0.02, "M_Dark", H, rot=rotf, seg=16)
for s in (1, -1):
    cyl(Vector((0.08 * s, -0.215, 1.02)), 0.032, 0.06, "M_Dark", H,
        rot=Matrix.Rotation(deg(90), 4, 'Y'), seg=14)

# ---- TORSO
sphere(Vector((0, 0, 0.6)), (0.17, 0.135, 0.1), "M_Dark", "Hips")                         # shorts/pelvis
sphere(Vector((0, 0, 0.78)), (0.2, 0.15, 0.22), "M_Suit", "Spine", seg=28, rings=18)     # torso
sphere(Vector((0, 0, 0.78)), (0.055, 0.153, 0.215), "M_Dark", "Spine")                   # center panel
for s in (1, -1):
    sphere(Vector((0.135 * s, 0, 0.75)), (0.07, 0.152, 0.17), "M_Dark", "Spine")            # side panels
# belt
cyl(Vector((0, 0, 0.635)), 0.188, 0.05, "M_Dark", "Hips", seg=28, scale_xy=(1, 0.75))
box(Vector((0, -0.145, 0.635)), (0.08, 0.025, 0.055), "M_Metal", "Hips")
for s in (1, -1):
    box(Vector((0.13 * s, -0.1, 0.615)), (0.07, 0.05, 0.075), "M_Dark", "Hips",
        rot=Matrix.Rotation(deg(-30 * s), 4, 'Z'))
    box(Vector((0.13 * s, -0.125, 0.635)), (0.05, 0.012, 0.025), "M_Accent", "Hips",
        rot=Matrix.Rotation(deg(-30 * s), 4, 'Z'), bevel=0.004)
# chest strap + buckle
cyl(Vector((0, 0, 0.88)), 0.19, 0.045, "M_Dark", "Chest", seg=28, scale_xy=(1, 0.79))
box(Vector((0, -0.125, 0.88)), (0.1, 0.03, 0.06), "M_Accent", "Chest")
box(Vector((0, -0.14, 0.88)), (0.05, 0.01, 0.025), "M_Dark", "Chest", bevel=0.003)
# shoulder straps
for s in (1, -1):
    tube([(0.11 * s, -0.12, 0.88), (0.13 * s, -0.16, 1.0), (0.13 * s, 0.13, 1.02), (0.1 * s, 0.13, 0.88)],
         0.022, "M_Dark", lambda t: {"Chest": 1.0}, steps=16, seg=8)
    sphere(Vector((0.2 * s, 0.0, 0.94)), (0.085, 0.09, 0.06), "M_Accent", "Chest",
           rot=Matrix.Rotation(deg(-20 * s), 4, 'Y'))                                       # shoulder pads
# neck collar
cyl(Vector((0, 0, 1.0)), 0.1, 0.06, "M_Dark", "Chest", seg=24)

# ---- TANK (back)
T = "Chest"
cyl(Vector((0, 0.215, 0.8)), 0.11, 0.34, "M_Tank", T, seg=28)
sphere(Vector((0, 0.215, 0.97)), (0.11, 0.11, 0.06), "M_Tank", T)
sphere(Vector((0, 0.215, 0.63)), (0.11, 0.11, 0.04), "M_Tank", T)
for z in (0.69, 0.92):
    cyl(Vector((0, 0.215, z)), 0.114, 0.04, "M_Dark", T, seg=28)
cyl(Vector((0, 0.215, 1.05)), 0.03, 0.06, "M_Metal", T, seg=14)
cyl(Vector((0, 0.215, 1.085)), 0.045, 0.02, "M_Dark", T, rot=Matrix.Rotation(deg(90), 4, 'Y'), seg=14)
# triangle logo on tank
cyl(Vector((0, 0.322, 0.805)), 0.045, 0.012, "M_Dark", T, rot=Matrix.Rotation(deg(90), 4, 'X'), seg=3)
cyl(Vector((0, 0.327, 0.80)), 0.02, 0.012, "M_Tank", T, rot=Matrix.Rotation(deg(90), 4, 'X'), seg=3)

# ---- HOSES (blend Head -> Chest)
for s in (1, -1):
    tube([(0.1 * s, -0.215, 1.02), (0.3 * s, -0.2, 0.98), (0.27 * s, 0.25, 1.0), (0.03 * s, 0.215, 1.08)],
         0.022, "M_Dark", lambda t: {"Head": max(0.0, 1 - t * 2.5), "Chest": min(1.0, t * 2.5)},
         steps=28, seg=10)

# ---- ARMS
for side, s in (("L", 1), ("R", -1)):
    sh, el, wr, ha = arm_pts(side)
    capsule(sh, el, 0.068, "M_Suit", f"UpperArm.{side}")
    sphere(el, (0.062, 0.062, 0.062), "M_Dark", f"LowerArm.{side}")                       # elbow
    capsule(el, wr, 0.06, "M_Suit", f"LowerArm.{side}")
    cyl(wr - (wr - el).normalized() * 0.03, 0.064, 0.05, "M_Dark", f"LowerArm.{side}",
        rot=track(wr - el), seg=18)                                                          # cuff
    d = (ha - wr).normalized()
    sphere(wr + d * 0.06, (0.062, 0.05, 0.075), "M_Dark", f"Hand.{side}",
           rot=track(d), seg=18)                                                             # glove
    sphere(wr + d * 0.03 + Vector((0, -0.05, 0)), (0.022, 0.022, 0.04), "M_Dark", f"Hand.{side}",
           rot=track(d + Vector((0, -0.6, 0))), seg=12)                                     # thumb
    for f in range(3):                                                                       # finger bumps
        sphere(wr + d * 0.115 + Vector((0, -0.03 + f * 0.03, 0)), (0.022, 0.022, 0.03), "M_Dark",
               f"Hand.{side}", seg=10, rings=8)
# wrist computer (left)
sh, el, wr, ha = arm_pts("L")
dd = (wr - el).normalized()
q = track(dd)
pc = el + dd * 0.1 + Vector((0.055, -0.01, 0.0))
box(pc, (0.03, 0.07, 0.08), "M_Metal", "LowerArm.L", rot=q)
box(pc + Vector((0.016, -0.0, 0.0)), (0.012, 0.055, 0.06), "M_Screen", "LowerArm.L", rot=q, bevel=0.004)
# wrist band right (blue light)
sh, el, wr, ha = arm_pts("R")
dd = (wr - el).normalized()
box(el + dd * 0.1 + Vector((-0.055, -0.01, 0)), (0.02, 0.05, 0.05), "M_Screen", "LowerArm.R", rot=track(dd), bevel=0.006)

# ---- LEGS
for side, s in (("L", 1), ("R", -1)):
    x = 0.105 * s
    capsule((x, 0, 0.55), (x, 0, 0.34), 0.085, "M_Suit", f"UpperLeg.{side}")
    sphere(Vector((x, -0.04, 0.33)), (0.07, 0.06, 0.07), "M_Dark", f"LowerLeg.{side}")      # knee pad
    capsule((x, 0, 0.33), (x, 0, 0.16), 0.072, "M_Suit", f"LowerLeg.{side}")
    cyl(Vector((x, 0, 0.21)), 0.078, 0.05, "M_Dark", f"LowerLeg.{side}", seg=20)          # shin strap
    # boot
    def boot_taper(v):
        if v.co.y < 0: v.co.x *= 0.85
    box(Vector((x, -0.035, 0.075)), (0.13, 0.19, 0.13), "M_Dark", f"Foot.{side}", bevel=0.04, taper=boot_taper)
    box(Vector((x, -0.005, 0.135)), (0.135, 0.14, 0.03), "M_Accent", f"Foot.{side}", bevel=0.01)
    # fin
    def fin_taper(v):
        if v.co.y < 0: v.co.x *= 1.3
    box(Vector((x + s * 0.03, -0.26, 0.032)), (0.18, 0.34, 0.042), "M_Suit", f"Fin.{side}", bevel=0.012, taper=fin_taper)
    for k in (-1, 1):
        box(Vector((x + s * 0.03 + k * 0.055, -0.28, 0.054)), (0.032, 0.28, 0.01), "M_Accent", f"Fin.{side}",
            rot=Matrix.Rotation(deg(-7 * k), 4, 'Z'), bevel=0.003)
    box(Vector((x, -0.11, 0.05)), (0.16, 0.06, 0.05), "M_Suit", f"Fin.{side}", bevel=0.015)  # fin pocket

# ---------------------------------------------------------------- outline (inverted hull)
bm.normal_update()
OUT_T = 0.011
orig_faces = list(bm.faces)
vmap = {}
for v in list(bm.verts):
    nv = bm.verts.new(v.co + v.normal * OUT_T)
    for gi, w in v[dl].items():
        nv[dl][gi] = w
    vmap[v] = nv
for f in orig_faces:
    if f.material_index in (MI["M_Screen"],):
        continue
    nf = bm.faces.new([vmap[v] for v in reversed(f.verts)])
    nf.material_index = MI["M_Outline"]
    nf.smooth = True
bmesh.ops.delete(bm, geom=[v for v in vmap.values() if not v.link_faces], context='VERTS')

me = bpy.data.meshes.new("DiverMesh")
bm.to_mesh(me)
bm.free()
for m in mats:
    me.materials.append(m)
try:
    me.set_sharp_from_angle(angle=deg(48))
except Exception as e:
    print("sharp-from-angle unavailable:", e)

body = bpy.data.objects.new("Diver_Body", me)
scene.collection.objects.link(body)
for n in BONE_NAMES:
    body.vertex_groups.new(name=n)

# ---------------------------------------------------------------- armature
arm_data = bpy.data.armatures.new("DiverRig")
arm = bpy.data.objects.new("Diver", arm_data)
scene.collection.objects.link(arm)
bpy.context.view_layer.objects.active = arm
arm.select_set(True)
bpy.ops.object.mode_set(mode='EDIT')
for n in BONE_NAMES:
    h, t, p = BONES[n]
    eb = arm_data.edit_bones.new(n)
    eb.head, eb.tail = Vector(h), Vector(t)
    eb.roll = 0
    if p:
        eb.parent = arm_data.edit_bones[p]
        eb.use_connect = False
bpy.ops.object.mode_set(mode='OBJECT')
body.parent = arm
mod = body.modifiers.new("Armature", 'ARMATURE')
mod.object = arm

# ---------------------------------------------------------------- animation
REST = {pb.name: pb.bone.matrix_local.to_quaternion() for pb in arm.pose.bones}
for pb in arm.pose.bones:
    pb.rotation_mode = 'QUATERNION'

def wq(x=0, y=0, z=0):
    """rotation in armature-space axes (degrees), applied X then Y then Z"""
    return (Quaternion((0, 0, 1), deg(z)) @ Quaternion((0, 1, 0), deg(y)) @ Quaternion((1, 0, 0), deg(x)))

def pose(name, x=0, y=0, z=0, loc=None):
    pb = arm.pose.bones[name]
    R = REST[name]
    pb.rotation_quaternion = R.inverted() @ wq(x, y, z) @ R
    if loc is not None:
        pb.location = R.inverted() @ Vector(loc)

def clear_pose():
    for pb in arm.pose.bones:
        pb.rotation_quaternion = (1, 0, 0, 0)
        pb.location = (0, 0, 0)

S, C = math.sin, math.cos
def P(f, n, k=1.0, o=0.0):
    return 2 * math.pi * (f / n) * k + o

def anim_idle(f, n):
    p = P(f, n)
    pose("Hips", loc=(0, 0, -0.006 + 0.006 * S(p)))
    pose("Spine", x=1.5 * S(p))
    pose("Chest", x=-1.5 * S(p + 0.6))
    pose("Head", x=-2 * S(p + 1.0), z=6 * S(p * 1 + 0.3), y=3 * S(p * 2))
    for sd, s in (("L", 1), ("R", -1)):
        pose(f"UpperArm.{sd}", y=-s * (3 + 3 * S(p + 0.5)), x=2 * S(p))
        pose(f"LowerArm.{sd}", x=-12 - 4 * S(p + 0.8))
        pose(f"UpperLeg.{sd}", y=-s * 2)
        pose(f"Foot.{sd}", y=s * 2)
    # little toe-tap with the right fin
    tap = max(0.0, S(P(f, n, 2)))
    pose("Fin.R", x=-18 * tap ** 3)
    pose("Fin.L", x=0)

def walk_cycle(f, n, amp, knee, lean, bob, arm_amp, elbow):
    p = P(f, n)
    pose("Hips", y=6 * S(p) * amp, z=-10 * S(p) * amp, x=lean * 0.3,
         loc=(0, 0, -0.01 + bob * C(2 * p)))
    pose("Spine", x=lean * 0.7, z=6 * S(p) * amp)
    pose("Chest", z=4 * S(p) * amp, y=-3 * S(p))
    pose("Head", x=-lean * 0.8, y=-5 * S(p) * amp, z=0)
    for sd, s, ph in (("L", 1, 0.0), ("R", -1, math.pi)):
        sp = S(p + ph); cp = C(p + ph)
        ul = -32 * amp * sp - lean * 0.5
        ll = 6 + knee * max(0.0, cp)
        pose(f"UpperLeg.{sd}", x=ul, y=-s * 3)
        pose(f"LowerLeg.{sd}", x=ll)
        pose(f"Foot.{sd}", x=-(ul + ll) * 0.55 - 8 * max(0.0, cp))
        pose(f"Fin.{sd}", x=14 * max(0.0, -cp) - 10 * max(0.0, cp))   # flippers slap
        pose(f"UpperArm.{sd}", x=arm_amp * sp, y=-s * 8)
        pose(f"LowerArm.{sd}", x=-elbow - 10 * max(0.0, -sp))

def anim_walk(f, n): walk_cycle(f, n, 1.0, 55, 4, 0.022, 28, 18)
def anim_run(f, n): walk_cycle(f, n, 1.45, 85, 16, 0.04, 55, 70)

def anim_swim_idle(f, n):
    p = P(f, n)
    pose("Hips", x=8, loc=(0, 0, 0.035 * S(p)))
    pose("Spine", x=4 * S(p + 0.5))
    pose("Head", x=-6, z=8 * S(p * 1 + 1.2))
    for sd, s, ph in (("L", 1, 0.0), ("R", -1, math.pi)):
        q = p + ph
        pose(f"UpperLeg.{sd}", x=-25 - 22 * S(q), y=-s * 8)
        pose(f"LowerLeg.{sd}", x=40 + 28 * C(q))
        pose(f"Foot.{sd}", x=25 + 15 * S(q + 0.8))
        pose(f"Fin.{sd}", x=18 * S(q + 1.6))
        pose(f"UpperArm.{sd}", y=-s * (50 + 10 * S(2 * p)), x=-10 + 15 * S(2 * p + ph * 0))
        pose(f"LowerArm.{sd}", x=-25, z=s * 25 * S(2 * p))
        pose(f"Hand.{sd}", z=s * 30 * S(2 * p + 0.6))

def anim_swim(f, n):
    p = P(f, n)
    pose("Hips", x=78 + 3 * S(2 * p), y=4 * S(p), loc=(0, 0, 0.012 * S(2 * p)))
    pose("Spine", x=3 * S(2 * p + 0.6))
    pose("Neck", x=-30)
    pose("Head", x=-38, z=3 * S(p))
    for sd, s, ph in (("L", 1, 0.0), ("R", -1, math.pi)):
        q = p + ph
        pose(f"UpperLeg.{sd}", x=18 * S(q), y=-s * 4)
        pose(f"LowerLeg.{sd}", x=10 + 14 * max(0.0, S(q + 1.2)))
        pose(f"Foot.{sd}", x=55 + 12 * S(q + 0.9))
        pose(f"Fin.{sd}", x=16 * S(q + 1.8))
        pose(f"UpperArm.{sd}", x=25, y=s * 18 + s * 3 * S(p))
        pose(f"LowerArm.{sd}", x=-6)

def anim_wave(f, n):
    p = P(f, n)
    bounce = abs(S(p * 1.5))
    pose("Hips", loc=(0, 0, 0.012 * bounce), y=-3)
    pose("Spine", y=4)
    pose("Head", y=-10 + 6 * S(p * 3), z=-8)
    pose("UpperArm.R", y=112, x=-12)
    pose("LowerArm.R", y=22 + 22 * S(p * 3))
    pose("Hand.R", y=10 * S(p * 3 + 0.4))
    pose("UpperArm.L", y=-6, x=-35)          # hand on belly / hip
    pose("LowerArm.L", x=-75, z=-20)
    pose("UpperLeg.L", y=-3); pose("UpperLeg.R", y=6)
    pose("Fin.L", x=-12 * max(0.0, S(p * 3)))

ANIMS = [("Idle", anim_idle, 60), ("Walk", anim_walk, 32), ("Run", anim_run, 20),
         ("SwimIdle", anim_swim_idle, 60), ("Swim", anim_swim, 30), ("Wave", anim_wave, 45)]

arm.animation_data_create()
actions = {}
for name, fn, n in ANIMS:
    act = bpy.data.actions.new(name)
    act.use_fake_user = True
    arm.animation_data.action = act
    for f in range(n + 1):
        clear_pose()
        fn(f % n, n)
        for pb in arm.pose.bones:
            pb.keyframe_insert("rotation_quaternion", frame=f, group=pb.name)
            pb.keyframe_insert("location", frame=f, group=pb.name)
    act.use_frame_range = True
    act.frame_start, act.frame_end = 0, n
    act.use_cyclic = True
    actions[name] = act
    print("action", name, "slots:", [s.identifier for s in getattr(act, "slots", [])])

arm.animation_data.action = actions["Idle"]
scene.frame_start, scene.frame_end = 0, 60
clear_pose()

# ---------------------------------------------------------------- face Unity +Z
# Modeled facing Blender -Y; turn the whole rig 180 degrees and bake it so the
# character faces +Z (forward) in Unity.
arm.animation_data.action = None
clear_pose()
arm.rotation_euler = (0, 0, math.pi)
bpy.context.view_layer.update()
for o in scene.objects: o.select_set(True)
bpy.context.view_layer.objects.active = arm
bpy.ops.object.transform_apply(location=False, rotation=True, scale=False)
arm.animation_data.action = actions["Idle"]
print("FIN.L head after turn", arm.data.bones["Fin.L"].head_local, arm.data.bones["Fin.L"].tail_local)

# ---------------------------------------------------------------- save + export
os.makedirs(OUT_DIR, exist_ok=True)
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT_DIR, "Diver.blend"))
os.makedirs(os.path.dirname(FBX_PATH), exist_ok=True)
for o in scene.objects: o.select_set(True)
bpy.ops.export_scene.fbx(
    filepath=FBX_PATH, use_selection=False, object_types={'ARMATURE', 'MESH'},
    apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL', axis_forward='-Z', axis_up='Y',
    use_armature_deform_only=False, add_leaf_bones=False, primary_bone_axis='Y', secondary_bone_axis='X',
    mesh_smooth_type='FACE', use_mesh_modifiers=False,
    bake_anim=True, bake_anim_use_all_bones=True, bake_anim_use_nla_strips=False,
    bake_anim_use_all_actions=True, bake_anim_force_startend_keying=True, bake_anim_simplify_factor=0.0,
    path_mode='STRIP', embed_textures=False)
print("EXPORTED", FBX_PATH, "verts", len(me.vertices), "tris", sum(len(p.vertices) - 2 for p in me.polygons))
