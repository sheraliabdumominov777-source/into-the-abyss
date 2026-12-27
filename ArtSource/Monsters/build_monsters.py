# Into The Abyss - sea monsters (stylised, stone-plated bodies, glowing eyes and lights), after Sherali's two creature sheets.
# Run:  blender --background --factory-startup --python build_monsters.py
# Writes Assets/Art/Monsters/Monsters.fbx (flat: one mesh per body part, origin at the part's joint),
#        Assets/Art/Monsters/Monsters.json (the part tree, joints, animation roles, lights) and ArtSource/Monsters/Monsters.blend.
#
# Convention (Blender): the creature faces +Y, up is +Z, centred on the origin. Unity rebuilds each creature's part tree
# from the JSON and animates the joints procedurally (tail waves, jaws, fins, tentacles, legs).
import bpy, bmesh, json, math, os, random
from math import sin, cos, radians as rad, pi
from mathutils import Vector, Matrix

HERE = os.path.dirname(os.path.abspath(__file__))
PROJ = os.path.abspath(os.path.join(HERE, "..", ".."))
OUT = os.path.join(PROJ, "Assets", "Art", "Monsters")
FBX = os.path.join(OUT, "Monsters.fbx")
os.makedirs(OUT, exist_ok=True)

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
random.seed(7)

MATDEF = {
    "M_Mon_Slate": "56606B", "M_Mon_SlateDark": "363C45", "M_Mon_Rust": "6E4A3C", "M_Mon_FinRed": "7E3A3A",
    "M_Mon_Olive": "343A2E", "M_Mon_Purple": "3F3149", "M_Mon_Bone": "BDB8AA", "M_Mon_BoneDark": "6F6A60",
    "M_Mon_Flesh": "3B1418", "M_Mon_Teeth": "DCD2BC", "M_Mon_Jelly": "4E7F98", "M_Mon_Shell": "7F7B72",
    "M_Mon_Iso": "6C3F27", "M_Mon_Kraken": "4D2731", "M_Mon_Ghost": "63808F", "M_Mon_Black": "121418",
    "M_Mon_GlowCyan": "4FE6FF", "M_Mon_GlowOrange": "FFA13A", "M_Mon_GlowYellow": "FFC93A", "M_Mon_GlowRed": "FF2E2E",
    "M_Mon_GlowPurple": "B04CFF", "M_Mon_GlowEye": "A8F7FF",
}
MATS = {}
for n, h in MATDEF.items():
    m = bpy.data.materials.new(n)
    m.use_nodes = True
    c = [int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)]
    bsdf = m.node_tree.nodes["Principled BSDF"]
    bsdf.inputs["Base Color"].default_value = tuple([x ** 2.2 for x in c] + [1.0])
    if "Glow" in n:
        bsdf.inputs["Emission Color"].default_value = tuple([x ** 2.2 for x in c] + [1.0])
        bsdf.inputs["Emission Strength"].default_value = 4.0
    MATS[n] = m


def V(p):
    return Vector(p)


# ===================================================================== mesh builder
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

    def tube(self, pts, rads, m, sides=10, up=(0, 0, 1), sq=1.0, cap=True, twist=0.0):
        """Rings along a polyline. rads: float or (half width, half height); 0 makes a pointed tip."""
        pts = [V(p) for p in pts]
        up = V(up).normalized()
        rings = []
        made = []
        for k, p in enumerate(pts):
            r = rads[k]
            rw, rh = (r, r) if isinstance(r, (int, float)) else r
            if k == 0:
                t = pts[1] - pts[0]
            elif k == len(pts) - 1:
                t = pts[-1] - pts[-2]
            else:
                t = (pts[k + 1] - pts[k - 1])
            t.normalize()
            side = t.cross(up)
            if side.length < 1e-4:
                side = t.cross(V((0, 1, 0)) if abs(t.y) < 0.9 else V((1, 0, 0)))
            side.normalize()
            u = side.cross(t).normalized()
            if rw < 1e-5 and rh < 1e-5:
                v = self.bm.verts.new(p)
                rings.append([v]); made.append(v)
                continue
            ring = []
            for j in range(sides):
                a = 2 * pi * j / sides + twist + pi / sides
                c, s = cos(a), sin(a)
                c = math.copysign(abs(c) ** sq, c); s = math.copysign(abs(s) ** sq, s)
                v = self.bm.verts.new(p + side * (rw * c) + u * (rh * s))
                ring.append(v); made.append(v)
            rings.append(ring)
        for k in range(len(rings) - 1):
            a, b = rings[k], rings[k + 1]
            if len(a) == 1 and len(b) == 1:
                continue
            if len(a) == 1:
                for j in range(sides):
                    self.bm.faces.new((a[0], b[(j + 1) % sides], b[j]))
            elif len(b) == 1:
                for j in range(sides):
                    self.bm.faces.new((a[j], a[(j + 1) % sides], b[0]))
            else:
                for j in range(sides):
                    self.bm.faces.new((a[j], a[(j + 1) % sides], b[(j + 1) % sides], b[j]))
        if cap:
            if len(rings[0]) > 1:
                self.bm.faces.new(rings[0][::-1])
            if len(rings[-1]) > 1:
                self.bm.faces.new(rings[-1])
        self.tag(made, m)
        return made

    def cone(self, base, d, length, r, m, seg=6):
        d = V(d).normalized()
        c = V(base) + d * (length / 2)
        M = Matrix.Translation(c) @ V((0, 0, 1)).rotation_difference(d).to_matrix().to_4x4()
        res = bmesh.ops.create_cone(self.bm, cap_ends=True, segments=seg, radius1=r, radius2=0.0, depth=length, matrix=M)
        self.tag(res["verts"], m)
        return res["verts"]

    def sphere(self, c, r, m, u=10, v=7, scale=(1, 1, 1)):
        res = bmesh.ops.create_uvsphere(self.bm, u_segments=u, v_segments=v, radius=r,
                                        matrix=Matrix.Translation(V(c)) @ Matrix.Diagonal((*scale, 1)))
        self.tag(res["verts"], m)
        return res["verts"]

    def torus(self, c, R, r, m, axis=(0, 1, 0), seg=16, seg2=6):
        axis = V(axis).normalized()
        rot = V((0, 0, 1)).rotation_difference(axis).to_matrix()
        rings = []
        for i in range(seg):
            a = i * 2 * pi / seg
            ring = [self.bm.verts.new(rot @ V(((R + r * cos(b)) * cos(a), (R + r * cos(b)) * sin(a), r * sin(b))) + V(c))
                    for b in [j * 2 * pi / seg2 for j in range(seg2)]]
            rings.append(ring)
        for i in range(seg):
            for j in range(seg2):
                self.bm.faces.new((rings[i][j], rings[(i + 1) % seg][j], rings[(i + 1) % seg][(j + 1) % seg2], rings[i][(j + 1) % seg2]))
        vs = [v for ring in rings for v in ring]
        self.tag(vs, m)
        return vs

    def plate(self, pts, normal, thick, m):
        """A flat outline (3D points on a plane) given thickness along normal (fins, membranes)."""
        n = V(normal).normalized() * (thick / 2)
        a = [self.bm.verts.new(V(p) - n) for p in pts]
        b = [self.bm.verts.new(V(p) + n) for p in pts]
        k = len(pts)
        self.bm.faces.new(a[::-1]); self.bm.faces.new(b)
        for i in range(k):
            self.bm.faces.new((a[i], a[(i + 1) % k], b[(i + 1) % k], b[i]))
        self.tag(a + b, m)
        return a + b

    def finish(self, name, pivot):
        bm = self.bm
        pv = V(pivot)
        for v in bm.verts:
            v.co -= pv
        bmesh.ops.remove_doubles(bm, verts=bm.verts[:], dist=0.00001)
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
                l[uvl].uv = (u, v)
        for e in bm.edges:
            if len(e.link_faces) == 2:
                e.smooth = e.calc_face_angle(0) < rad(34)
        me = bpy.data.meshes.new(name)
        bm.to_mesh(me); bm.free()
        for p in me.polygons:
            p.use_smooth = True
        for m in self.mats:
            me.materials.append(MATS[m])
        o = bpy.data.objects.new(name, me)
        o.location = pv
        scene.collection.objects.link(o)
        return o


def U(p):
    return [round(p[0], 4), round(p[2], 4), round(p[1], 4)]          # Blender (x, y, z) -> Unity (x, y, z)


CREATURES = []


class Creature:
    def __init__(self, name, sheet, length):
        self.name, self.sheet, self.length = name, sheet, length
        self.parts = {}          # name -> dict
        self.order = []
        self.lights = []
        self.extra = {}

    def part(self, pname, parent=None, pivot=(0, 0, 0), anim="static", **params):
        if pname not in self.parts:
            self.parts[pname] = {"b": B(), "parent": parent, "pivot": V(pivot), "anim": anim, "params": params}
            self.order.append(pname)
        return self.parts[pname]["b"]

    def light(self, pname, pos, color, rng, intensity):
        self.lights.append({"part": pname, "pos": U(V(pos) - self.parts[pname]["pivot"]), "color": color, "range": rng, "intensity": intensity})

    def finish(self):
        out = []
        for pn in self.order:
            p = self.parts[pn]
            o = p["b"].finish(f"{self.name}__{pn}", p["pivot"])
            o["creature"] = self.name
            prm = p["params"]
            out.append({"name": pn, "parent": p["parent"] or "", "pivot": U(p["pivot"]), "anim": p["anim"],
                        "i": prm.get("i", 0), "side": prm.get("side", 0), "k": prm.get("k", 0), "amp": prm.get("amp", 1.0)})
        mins = Vector((1e9, 1e9, 1e9)); maxs = Vector((-1e9, -1e9, -1e9))
        for o in scene.objects:
            if o.get("creature") == self.name:
                for v in o.data.vertices:
                    w = o.location + v.co
                    for i in range(3):
                        mins[i] = min(mins[i], w[i]); maxs[i] = max(maxs[i], w[i])
        c = (mins + maxs) / 2
        d = {"name": self.name, "sheet": self.sheet, "length": self.length, "parts": out, "lights": self.lights,
             "centre": U(c), "size": U(maxs - mins)}
        d.update(self.extra)
        CREATURES.append(d)


# ===================================================================== shared pieces
def eye(b, p, r, glow="M_Mon_GlowEye", socket="M_Mon_Black"):
    b.sphere(p, r * 1.35, socket, u=8, v=6)
    q = V(p) + (V(p) - V((0, p[1], p[2]))).normalized() * (r * 0.5) if abs(p[0]) > 1e-3 else V(p) + V((0, r * 0.5, 0))
    b.sphere(q, r, glow, u=8, v=6)


def teeth_row(b, pts, d, length, r, m="M_Mon_Teeth", jitter=0.25):
    for k, p in enumerate(pts):
        f = 1.0 + (random.random() - 0.5) * 2 * jitter
        b.cone(p, d if not callable(d) else d(p), length * f, r * f, m, seg=5)


def spiky_outline(base0, base1, tip_pts, n_spikes, depth):
    """Fin outline: from base0 out through tip points back to base1, with a ragged trailing edge."""
    pts = [base0] + tip_pts + [base1]
    return pts


def fin_yz(b, pts_yz, x, thick, m):
    return b.plate([(x, y, z) for y, z in pts_yz], (1, 0, 0), thick, m)


def fin_ragged(b, root_a, root_b, tip, rays, m, normal, thick, droop=0.0):
    """A spined fin: root edge a-b, rays fanning to a ragged edge that passes through tip."""
    A, Bv, T = V(root_a), V(root_b), V(tip)
    pts = [A]
    for k in range(rays + 1):
        t = k / rays
        edge = A.lerp(T, t * 2) if t <= 0.5 else T.lerp(Bv + (T - Bv) * 0.25, (t - 0.5) * 2)
        pts.append(edge)
        if 0 < k < rays:
            inner = edge.lerp((A + Bv) / 2, 0.22)
            pts.append(inner)
    pts.append(Bv)
    return b.plate(pts, normal, thick, m)


def body_profile(L, W, H, prof):
    """prof: list of (s along body 0 tail .. 1 snout, width factor, height factor, z offset factor)."""
    return [((0, (s - 0.45) * L, dz * H), (wf * W, hf * H)) for s, wf, hf, dz in prof]


def chain_tube(C, prefix, parent, pts, rads, m, sides=8, anim="tent", k=0, extra=None, first_i=0, up=(0, 0, 1)):
    """A jointed chain: part i spans pts[i]..pts[i+1], pivot at pts[i], parented to the previous one."""
    par = parent
    names = []
    for i in range(len(pts) - 1):
        nm = f"{prefix}{i + 1:02d}"
        b = C.part(nm, par, pts[i], anim, i=i + first_i, k=k)
        a0, a1 = V(pts[i]), V(pts[i + 1])
        ext = (a1 - a0) * 0.12
        b.tube([a0 - ext * 0.5, a1 + (ext if i < len(pts) - 2 else ext * 0)], [rads[i], rads[i + 1]], m, sides=sides, up=up)
        if extra:
            extra(b, i, a0, a1, rads[i], rads[i + 1])
        par = nm
        names.append(nm)
    return names


# ===================================================================== generic fish
def fish(C, L, W, H, mat, *, finmat=None, jaw=0.0, mouth_z=-0.1, snout=1.0, teeth=0, tooth_len=0.08, eye_r=0.03,
         eye_at=(0.86, 0.25), dorsal="shark", caudal="shark", pect=True, ragged=False, tail_parts=2, prof=None, tail_w=0.32):
    """Body + head (+ hinged lower jaw), two-part tail with caudal fin, pectoral fins. Returns key points."""
    finmat = finmat or mat
    prof = prof or [(0.30, 0.55, 0.55, 0.0), (0.45, 0.85, 0.85, 0.0), (0.60, 1.0, 1.0, 0.02), (0.72, 1.0, 0.98, 0.04),
                    (0.84, 0.85, 0.82, 0.05), (0.93, 0.6, 0.55, 0.02), (1.0, 0.22, 0.18, -0.05)]
    y_of = lambda s: (s - 0.45) * L
    body = C.part("Body", None, (0, 0, 0), "body")
    hinge_s = 1.0 - jaw if jaw > 0 else 2.0
    zm = mouth_z * H
    # upper body / skull
    pts, rads = [], []
    for s, wf, hf, dz in prof:
        y = y_of(s); w = wf * W; h = hf * H; zc = dz * H
        if s > hinge_s:
            top = zc + h
            bot = zm
            h2 = max((top - bot) / 2, 0.02 * H)
            pts.append((0, y, (top + bot) / 2)); rads.append((w, h2))
        else:
            pts.append((0, y, zc)); rads.append((w, h))
    body.tube(pts, rads, mat, sides=12, sq=0.9)
    # plate seams: slightly proud dark bands
    for s in (0.42, 0.56, 0.70):
        wf, hf = [(p[1], p[2]) for p in prof if p[0] >= s][0]
        y = y_of(s)
        body.tube([(0, y - 0.012 * L, 0), (0, y + 0.012 * L, 0)], [(wf * W * 1.03, hf * H * 1.03)] * 2, "M_Mon_SlateDark" if mat != "M_Mon_Purple" else "M_Mon_Black", sides=12, sq=0.9)
    info = {"hinge": None, "mouth": V((0, y_of(1.0), zm))}
    if jaw > 0:
        ys = y_of(hinge_s)
        jp = (0, ys, zm)
        j = C.part("Jaw", "Body", jp, "jaw")
        jpts, jr = [], []
        for s, wf, hf, dz in prof:
            if s < hinge_s - 0.04:
                continue
            y = y_of(min(s, 0.995))
            w = wf * W * 0.96
            bot = dz * H - hf * H
            top = zm
            h2 = max((top - bot) / 2, 0.03 * H)
            jpts.append((0, y, (top + bot) / 2)); jr.append((w, h2))
        j.tube(jpts, jr, mat, sides=12, sq=0.9)
        # mouth inside (dark flesh), visible when the jaw opens
        body.tube([(0, ys - 0.02 * L, zm + 0.05 * H), (0, y_of(0.97), zm + 0.02 * H)], [(W * 0.7, H * 0.28), (W * 0.18, H * 0.08)], "M_Mon_Flesh", sides=10)
        j.tube([(0, ys, zm - 0.03 * H), (0, y_of(0.97), zm - 0.01 * H)], [(W * 0.68, H * 0.12), (W * 0.15, H * 0.04)], "M_Mon_Flesh", sides=10)
        if teeth:
            up_pts, lo_pts = [], []
            for k in range(teeth):
                t = (k + 0.5) / teeth
                s = hinge_s + 0.02 + t * (0.99 - hinge_s - 0.02)
                wf = [p[1] for p in prof if p[0] >= s][0] if any(p[0] >= s for p in prof) else prof[-1][1]
                y = y_of(s)
                w = wf * W * 0.82
                for sd in (-1, 1):
                    up_pts.append((sd * w, y, zm + 0.01 * H))
                    lo_pts.append((sd * w * 0.94, y - 0.01 * L, zm - 0.01 * H))
            teeth_row(body, up_pts, (0, 0.15, -1), tooth_len * L, tooth_len * L * 0.22)
            teeth_row(j, lo_pts, (0, 0.2, 1), tooth_len * L * 0.85, tooth_len * L * 0.2)
        info["hinge"] = V(jp)
    # eyes
    es, ez = eye_at
    ys = y_of(es)
    wf = [p[1] for p in prof if p[0] >= es][0]
    for sd in (-1, 1):
        eye(body, (sd * wf * W * 0.86, ys, ez * H), eye_r * L)
    # dorsal fin
    if dorsal:
        r0, r1, tip = (0, y_of(0.68), H * 0.92), (0, y_of(0.46), H * 0.85), (0, y_of(0.44), H * (1.75 if dorsal == "shark" else 1.6))
        if ragged:
            fin_ragged(body, r0, r1, tip, 5, finmat, (1, 0, 0), 0.025 * W)
        else:
            body.plate([r0, tip, (0, y_of(0.5), H * 1.55), r1], (1, 0, 0), 0.04 * W, finmat)
    # pectoral fins (flap)
    if pect:
        for sd, nm in ((-1, "FinL"), (1, "FinR")):
            px, py, pz = sd * W * 0.8, y_of(0.68), -H * 0.45
            f = C.part(nm, "Body", (px, py, pz), "fin", side=sd)
            if ragged:
                fin_ragged(f, (px, py + 0.04 * L, pz), (px, py - 0.06 * L, pz), (px + sd * W * 1.3, py - 0.16 * L, pz - H * 0.55), 4, finmat, (0, 0, 1), 0.02 * W)
            else:
                f.plate([(px, py + 0.04 * L, pz), (px + sd * W * 1.4, py - 0.14 * L, pz - H * 0.5), (px + sd * W * 1.2, py - 0.18 * L, pz - H * 0.5), (px, py - 0.06 * L, pz)], (0, 0, 1), 0.04 * W, finmat)
        # pelvic + anal (static)
        for sd in (-1, 1):
            body.plate([(sd * W * 0.4, y_of(0.4), -H * 0.8), (sd * W * 0.6, y_of(0.32), -H * 1.25), (sd * W * 0.5, y_of(0.3), -H * 1.15), (sd * W * 0.35, y_of(0.34), -H * 0.75)], (0, 0, 1), 0.03 * W, finmat)
    # tail
    t1y, t2y = y_of(0.30), y_of(0.12)
    t1 = C.part("Tail1", "Body", (0, t1y, 0), "tail", i=0)
    t1.tube([(0, t1y + 0.02 * L, 0), (0, y_of(0.2), 0), (0, t2y, 0)], [(W * 0.6, H * 0.6), (W * 0.48, H * 0.5), (W * 0.33, H * 0.36)], mat, sides=10, sq=0.9)
    if ragged:
        fin_ragged(t1, (0, y_of(0.28), H * 0.5), (0, y_of(0.16), H * 0.3), (0, y_of(0.17), H * 0.95), 3, finmat, (1, 0, 0), 0.02 * W)
        fin_ragged(t1, (0, y_of(0.28), -H * 0.5), (0, y_of(0.16), -H * 0.3), (0, y_of(0.17), -H * 0.95), 3, finmat, (1, 0, 0), 0.02 * W)
    t2 = C.part("Tail2", "Tail1", (0, t2y, 0), "tail", i=1)
    t2.tube([(0, t2y + 0.02 * L, 0), (0, y_of(0.03), 0)], [(W * 0.33, H * 0.36), (W * 0.17, H * 0.2)], mat, sides=10, sq=0.9)
    yc = y_of(0.03)
    if caudal == "shark":
        t2.plate([(0, yc + 0.03 * L, H * 0.12), (0, y_of(-0.12), H * 1.35), (0, y_of(-0.08), H * 1.2), (0, yc - 0.01 * L, H * 0.05),
                  (0, y_of(-0.06), -H * 0.95), (0, y_of(-0.03), -H * 0.85), (0, yc + 0.03 * L, -H * 0.1)], (1, 0, 0), 0.04 * W, finmat)
    else:   # forked / ragged fan
        fin_ragged(t2, (0, yc + 0.03 * L, H * 0.15), (0, yc + 0.03 * L, -H * 0.15), (0, y_of(-0.12), 0), 6, finmat, (1, 0, 0), 0.03 * W)
        t2.plate([(0, yc, H * 0.1), (0, y_of(-0.14), H * 1.1), (0, y_of(-0.08), 0), (0, y_of(-0.14), -H * 1.1), (0, yc, -H * 0.1)], (1, 0, 0), 0.025 * W, finmat)
    return info, y_of


# ===================================================================== SHEET 1 (zones 1 and 2)
# 1. Slatefin - small grey plated fish, hunts in groups
C = Creature("Slatefin", 1, 1.3)
info, y_of = fish(C, 1.3, 0.15, 0.17, "M_Mon_Slate", finmat="M_Mon_Slate", jaw=0.14, mouth_z=-0.25, teeth=4, tooth_len=0.03, eye_r=0.022)
b = C.parts["Body"]["b"]
for k in range(4):     # dark stripes on the flank
    for sd in (-1, 1):
        y = y_of(0.48 + k * 0.07)
        b.plate([(sd * 0.152, y, 0.06), (sd * 0.152, y - 0.05, -0.02), (sd * 0.152, y - 0.04, -0.03), (sd * 0.152, y + 0.01, 0.05)], (1, 0, 0), 0.01, "M_Mon_SlateDark")
C.extra = {"mouth": U(info["mouth"])}
C.finish()

# 2. Rustjaw - fanged fish with red spined fins
C = Creature("Rustjaw", 1, 1.6)
info, y_of = fish(C, 1.6, 0.2, 0.24, "M_Mon_SlateDark", finmat="M_Mon_FinRed", jaw=0.2, mouth_z=-0.15, teeth=6, tooth_len=0.05,
                  eye_r=0.022, eye_at=(0.86, 0.45), ragged=True, caudal="fan",
                  prof=[(0.3, 0.5, 0.5, 0.0), (0.45, 0.8, 0.85, 0.0), (0.6, 1.0, 1.0, 0.05), (0.75, 1.05, 1.05, 0.08), (0.88, 0.95, 0.95, 0.06), (0.96, 0.75, 0.7, 0.02), (1.0, 0.45, 0.4, -0.02)])
C.extra = {"mouth": U(info["mouth"])}
C.finish()

# 3. Glow Eel - long lamprey eel with a ring mouth and yellow lights along its side
def serpent(C, L, R, nseg, mat, head, light_mat=None, spikes=None, frill=None, ribs=False):
    """Head at +Y, segments Seg01.. backwards. Returns the head part builder."""
    seg_len = L * 0.82 / nseg
    hy = L * 0.5
    h = C.part("Head", None, (0, hy - L * 0.18, 0), "body")
    head(h, hy, R)
    par = "Head"
    y = hy - L * 0.18
    for i in range(nseg):
        t = i / nseg
        r0 = R * (1.0 - 0.75 * t) if t > 0.15 else R
        r1 = R * (1.0 - 0.75 * (i + 1) / nseg) if (i + 1) / nseg > 0.15 else R
        nm = f"Seg{i + 1:02d}"
        b = C.part(nm, par, (0, y, 0), "seg", i=i)
        b.tube([(0, y + seg_len * 0.1, 0), (0, y - seg_len, 0)], [(r0, r0 * 0.95), (r1 * 1.04, r1)], mat, sides=10)
        if light_mat and i % 1 == 0 and i < nseg - 1:
            for sd in (-1, 1):
                b.sphere((sd * r0 * 0.93, y - seg_len * 0.5, r0 * 0.15), r0 * 0.13, light_mat, u=6, v=4)
        if spikes:
            spikes(b, i, y, seg_len, r0)
        if ribs:
            ribs(b, i, y, seg_len, r0)
        par = nm
        y -= seg_len
    if frill:
        frill(C.parts[par]["b"], y, R)
    return par


def lamprey_head(R, teeth_n=14, mat="M_Mon_Olive", glow="M_Mon_GlowOrange", spikes=False):
    def f(h, hy, R_=R):
        y0 = hy - 0.18 * (hy * 2)
        h.tube([(0, y0 - R * 0.2, 0), (0, y0 + R * 1.2, 0), (0, hy - R * 0.25, 0), (0, hy, 0)], [(R, R * 0.95), (R * 1.05, R), (R * 1.08, R * 1.05), (R * 1.1, R * 1.08)], mat, sides=12)
        h.torus((0, hy, 0), R * 0.95, R * 0.16, mat, axis=(0, 1, 0), seg=16, seg2=6)
        h.tube([(0, hy - R * 0.02, 0), (0, hy - R * 0.9, 0)], [R * 0.82, R * 0.3], "M_Mon_Flesh", sides=12, cap=True)
        h.sphere((0, hy - R * 0.85, 0), R * 0.28, glow, u=8, v=6)            # glowing throat
        for ring, rr, ln in ((0, 0.82, 0.38), (1, 0.6, 0.3)):
            for k in range(teeth_n - ring * 4):
                a = 2 * pi * (k + ring * 0.5) / (teeth_n - ring * 4)
                p = (rr * R * cos(a), hy - R * (0.05 + ring * 0.3), rr * R * sin(a))
                h.cone(p, (-cos(a) * 0.8, -0.35, -sin(a) * 0.8), R * ln, R * 0.08, "M_Mon_Teeth", seg=5)
        for sd in (-1, 1):
            eye(h, (sd * R * 0.98, hy - R * 1.1, R * 0.45), R * 0.12)
        if spikes:
            for k in range(10):
                a = 2 * pi * k / 10
                h.cone((R * 1.05 * cos(a), hy - R * 0.1, R * 1.05 * sin(a)), (cos(a), -0.25, sin(a)), R * 0.7, R * 0.12, "M_Mon_Rust", seg=5)
    return f


C = Creature("GlowEel", 1, 4.5)
def eel_fin(b, i, y, sl, r):
    if 2 <= i <= 9:
        b.plate([(0, y, r * 0.8), (0, y - sl * 0.3, r * 1.6), (0, y - sl * 0.8, r * 1.55), (0, y - sl, r * 0.8)], (1, 0, 0), r * 0.08, "M_Mon_Olive")
last = serpent(C, 4.5, 0.25, 10, "M_Mon_Olive", lamprey_head(0.25), light_mat="M_Mon_GlowYellow", spikes=eel_fin)
C.extra = {"mouth": U((0, 2.25, 0))}
C.light("Head", (0, 2.1, 0), [1.0, 0.6, 0.2], 3.0, 0.6)
C.finish()

# 4. Lantern Jelly - bell with an orange glowing core, trailing tentacles and frilly arms
C = Creature("LanternJelly", 1, 1.6)
bell = C.part("Bell", None, (0, 0, 0), "bell")
bell_pts = [(0, 0, 0.62), (0, 0, 0.58), (0, 0, 0.45), (0, 0, 0.25), (0, 0, 0.05), (0, 0, -0.05)]
bell.tube(bell_pts, [0.0, 0.28, 0.52, 0.66, 0.7, 0.66], "M_Mon_Jelly", sides=16, up=(0, 1, 0))
bell.tube([(0, 0, -0.04), (0, 0, 0.3)], [0.6, 0.0], "M_Mon_Jelly", sides=16, up=(0, 1, 0))
bell.sphere((0, 0, 0.12), 0.32, "M_Mon_GlowOrange", u=10, v=8, scale=(1, 1, 0.8))
for k in range(4):
    a = k * pi / 2 + 0.4
    bell.sphere((0.2 * cos(a), 0.2 * sin(a), -0.05), 0.12, "M_Mon_GlowOrange", u=8, v=6, scale=(1, 1, 1.6))
for k in range(16):      # scalloped rim
    a = 2 * pi * k / 16
    bell.sphere((0.68 * cos(a), 0.68 * sin(a), -0.06), 0.07, "M_Mon_Jelly", u=6, v=4)
for t in range(8):
    a = 2 * pi * t / 8 + 0.2
    r0 = 0.6
    pts = [(r0 * cos(a), r0 * sin(a), -0.05)]
    for s in range(1, 6):
        pts.append(((r0 - s * 0.03) * cos(a), (r0 - s * 0.03) * sin(a), -0.05 - s * 0.3))
    chain_tube(C, f"T{t}_", "Bell", pts, [0.03, 0.026, 0.022, 0.017, 0.012, 0.0], "M_Mon_BoneDark", sides=5, anim="tent", k=t)
for t in range(4):          # frilly oral arms
    a = 2 * pi * t / 4
    pts = [(0.1 * cos(a), 0.1 * sin(a), -0.08)] + [((0.1 + 0.02 * s) * cos(a), (0.1 + 0.02 * s) * sin(a), -0.08 - s * 0.28) for s in range(1, 5)]
    def frills(b, i, a0, a1, r0, r1, a=a):
        for q in range(3):
            p = a0.lerp(a1, (q + 0.5) / 3)
            off = V((cos(a + q), sin(a + q), 0)) * 0.09
            b.plate([p - off + V((0, 0, 0.06)), p + off, p - off - V((0, 0, 0.06))], (sin(a), -cos(a), 0), 0.01, "M_Mon_Bone")
    chain_tube(C, f"A{t}_", "Bell", pts, [0.06, 0.05, 0.04, 0.03, 0.0], "M_Mon_Bone", sides=6, anim="tent", k=8 + t, extra=frills)
C.light("Bell", (0, 0, 0.1), [1.0, 0.6, 0.2], 6.0, 1.6)
C.extra = {"mouth": U((0, 0, -0.3)), "upright": True}
C.finish()

# 5. Lamp Squid - torpedo mantle with cyan light bars, eight arms
C = Creature("LampSquid", 1, 2.8)
m = C.part("Mantle", None, (0, 0, 0), "body")
m.tube([(0, 1.25, 0), (0, 1.1, 0), (0, 0.7, 0), (0, 0.2, 0), (0, -0.15, 0), (0, -0.3, 0)], [0.0, (0.14, 0.12), (0.24, 0.22), (0.27, 0.25), (0.25, 0.23), (0.2, 0.19)], "M_Mon_SlateDark", sides=12)
for y in (0.85, 0.35):
    m.tube([(0, y - 0.02, 0), (0, y + 0.02, 0)], [(0.255, 0.235), (0.25, 0.23)], "M_Mon_Black", sides=12)
for k in range(3):       # glowing bars on top
    m.plate([(-0.05 + k * 0.05, 0.62, 0.245), (-0.06 + k * 0.05, 0.42, 0.265), (-0.045 + k * 0.05, 0.42, 0.265), (-0.035 + k * 0.05, 0.62, 0.245)], (0, 0, 1), 0.012, "M_Mon_GlowCyan")
for sd in (-1, 1):       # fins at the mantle tip
    m.plate([(0, 1.15, 0), (sd * 0.4, 0.95, 0), (sd * 0.35, 0.8, 0), (0, 0.75, 0)], (0, 0, 1), 0.02, "M_Mon_SlateDark")
m.tube([(0, -0.3, 0), (0, -0.4, 0), (0, -0.55, 0)], [(0.2, 0.19), (0.21, 0.2), (0.16, 0.15)], "M_Mon_Slate", sides=12)
for sd in (-1, 1):
    m.torus((sd * 0.2, -0.43, 0.05), 0.075, 0.02, "M_Mon_Black", axis=(1, 0, 0), seg=12, seg2=4)
    m.sphere((sd * 0.2, -0.43, 0.05), 0.06, "M_Mon_GlowCyan", u=8, v=6)
for t in range(8):
    a = 2 * pi * t / 8 + pi / 8
    r0 = 0.11
    pts = [(r0 * cos(a), -0.52, r0 * sin(a))]
    for s in range(1, 6):
        spread = 0.06 * s
        pts.append(((r0 + spread) * cos(a), -0.52 - s * 0.32, (r0 + spread) * sin(a)))
    chain_tube(C, f"T{t}_", "Mantle", pts, [0.05, 0.045, 0.04, 0.032, 0.022, 0.0], "M_Mon_SlateDark", sides=6, anim="tent", k=t)
C.extra = {"mouth": U((0, -0.6, 0)), "backwards": True}
C.light("Mantle", (0, -0.45, 0.1), [0.3, 0.9, 1.0], 4.0, 0.8)
C.finish()

# 6. Lure Angler - round angler with a huge jaw and a glowing lure
C = Creature("LureAngler", 1, 1.5)
info, y_of = fish(C, 1.5, 0.32, 0.34, "M_Mon_Rust", finmat="M_Mon_FinRed", jaw=0.3, mouth_z=-0.05, teeth=6, tooth_len=0.09, eye_r=0.03,
                  eye_at=(0.8, 0.75), ragged=True, caudal="fan", dorsal="fan",
                  prof=[(0.3, 0.35, 0.4, 0.0), (0.45, 0.7, 0.75, 0.05), (0.6, 1.0, 1.0, 0.1), (0.75, 1.1, 1.08, 0.1), (0.87, 1.05, 1.0, 0.05), (0.95, 0.85, 0.85, 0.0), (1.0, 0.6, 0.65, -0.05)])
stalk = [(0, y_of(0.88), 0.34 * 1.12), (0, y_of(0.95), 0.34 * 2.0), (0, y_of(1.12), 0.34 * 2.3), (0, y_of(1.3), 0.34 * 1.7)]
names = chain_tube(C, "Lure", "Body", stalk, [0.025, 0.02, 0.016, 0.012], "M_Mon_Rust", sides=6, anim="lure")
lb = C.parts[names[-1]]["b"]
lb.sphere(stalk[-1], 0.07, "M_Mon_GlowOrange", u=10, v=8)
C.light(names[-1], stalk[-1], [1.0, 0.65, 0.25], 6.0, 2.0)
C.extra = {"mouth": U(info["mouth"])}
C.finish()

# 7. Shellcrab - armoured spider crab with yellow eyes, walks the seabed
C = Creature("Shellcrab", 1, 1.8)
s = C.part("Shell", None, (0, 0, 0), "body")
s.tube([(0, -0.5, 0.25), (0, -0.42, 0.33), (0, -0.1, 0.42), (0, 0.25, 0.4), (0, 0.45, 0.3), (0, 0.52, 0.2)], [0.0, (0.3, 0.16), (0.5, 0.25), (0.5, 0.24), (0.38, 0.18), (0.0, 0.0)], "M_Mon_Shell", sides=12, sq=0.8)
s.tube([(0, -0.45, 0.2), (0, 0.45, 0.18)], [(0.42, 0.14), (0.3, 0.12)], "M_Mon_SlateDark", sides=10)
for y in (-0.2, 0.08):       # plate seams
    s.tube([(0, y - 0.015, 0.4), (0, y + 0.015, 0.4)], [(0.505, 0.25), (0.505, 0.25)], "M_Mon_SlateDark", sides=12, sq=0.8)
for sd in (-1, 1):
    eye(s, (sd * 0.13, 0.47, 0.25), 0.035, glow="M_Mon_GlowYellow")
    s.tube([(sd * 0.06, 0.5, 0.12), (sd * 0.1, 0.62, 0.08), (sd * 0.08, 0.7, 0.02)], [0.03, 0.025, 0.0], "M_Mon_Shell", sides=6)   # mandibles
for k in range(4):
    yk = 0.3 - k * 0.22
    for sd, side in ((-1, "L"), (1, "R")):
        hip = (sd * 0.42, yk, 0.18)
        knee = (sd * (0.85 + 0.05 * (k in (1, 2))), yk + (0.15 if k < 2 else -0.15), 0.55)
        foot = (sd * 1.05, yk + (0.25 if k < 2 else -0.25) * (1.3 if k in (0, 3) else 0.8), -0.3)
        u = C.part(f"Leg{side}{k}a", "Shell", hip, "leg", side=sd, k=k, i=0)
        u.tube([hip, knee], [0.06, 0.05], "M_Mon_Shell", sides=7)
        u.sphere(knee, 0.06, "M_Mon_SlateDark", u=6, v=4)
        l = C.part(f"Leg{side}{k}b", f"Leg{side}{k}a", knee, "leg", side=sd, k=k, i=1)
        mid = V(knee).lerp(V(foot), 0.45) + V((sd * 0.06, 0, 0.05))
        l.tube([knee, mid, foot], [0.05, 0.045, 0.0], "M_Mon_Shell", sides=7)
C.extra = {"mouth": U((0, 0.6, 0.1)), "walker": True, "footY": -0.3}
C.finish()

# 8. Gillshark - big plated shark with glowing gill slits
C = Creature("Gillshark", 1, 4.5)
info, y_of = fish(C, 4.5, 0.5, 0.55, "M_Mon_SlateDark", finmat="M_Mon_SlateDark", jaw=0.16, mouth_z=-0.3, teeth=7, tooth_len=0.03, eye_r=0.012,
                  eye_at=(0.9, 0.3),
                  prof=[(0.3, 0.5, 0.5, 0.0), (0.45, 0.8, 0.85, 0.0), (0.6, 1.0, 1.0, 0.02), (0.72, 1.0, 0.98, 0.04), (0.84, 0.85, 0.8, 0.06), (0.93, 0.6, 0.5, 0.05), (1.0, 0.15, 0.12, 0.0)])
b = C.parts["Body"]["b"]
for k in range(3):
    for sd in (-1, 1):
        y = y_of(0.74 - k * 0.025)
        b.plate([(sd * 0.505, y, 0.22), (sd * 0.505, y - 0.03, -0.18), (sd * 0.505, y - 0.07, -0.18), (sd * 0.505, y - 0.04, 0.22)], (1, 0, 0), 0.02, "M_Mon_GlowCyan")
C.extra = {"mouth": U(info["mouth"])}
C.finish()

# 9. Gulper - huge dark-purple maw fish with red lights and feelers
C = Creature("Gulper", 1, 7.0)
info, y_of = fish(C, 7.0, 1.0, 1.15, "M_Mon_Purple", finmat="M_Mon_Purple", jaw=0.32, mouth_z=0.0, teeth=8, tooth_len=0.045, eye_r=0.0,
                  eye_at=(0.62, 0.1), dorsal="shark", ragged=True, caudal="fan",
                  prof=[(0.3, 0.4, 0.45, 0.0), (0.45, 0.65, 0.7, 0.02), (0.6, 0.9, 0.92, 0.05), (0.72, 1.05, 1.05, 0.05), (0.86, 1.1, 1.08, 0.0), (0.95, 1.0, 1.0, -0.05), (1.0, 0.85, 0.85, -0.05)])
b = C.parts["Body"]["b"]
for k in range(4):
    y = y_of(0.62 - k * 0.06)
    for sd in (-1, 1):
        b.sphere((sd * 0.95 * (1 - k * 0.12), y, 0.1), 0.11 - k * 0.015, "M_Mon_GlowRed", u=8, v=6)
for sd in (-1, 1):     # long feelers from the cheeks
    pts = [(sd * 0.9, y_of(0.84), -0.3), (sd * 1.5, y_of(0.8), -0.9), (sd * 1.9, y_of(0.68), -1.6), (sd * 1.8, y_of(0.5), -2.2)]
    chain_tube(C, f"Feeler{'L' if sd < 0 else 'R'}", "Body", pts, [0.07, 0.055, 0.04, 0.0], "M_Mon_Purple", sides=6, anim="tent", k=sd + 2)
for sd in (-1, 1):     # horn plates over the eyes
    b.cone((sd * 0.7, y_of(0.84), 0.8), (sd * 0.3, -1, 0.4), 1.4, 0.22, "M_Mon_Purple", seg=6)
C.light("Body", (0, y_of(0.55), 0.2), [1.0, 0.15, 0.15], 9.0, 1.2)
C.extra = {"mouth": U(info["mouth"])}
C.finish()


# ===================================================================== SHEET 2 (zone 3, huge)
# 1. Bone Whale - pale skull-plated whale with a curtain of long teeth and cyan veins
C = Creature("BoneWhale", 2, 26.0)
info, y_of = fish(C, 26.0, 3.2, 3.4, "M_Mon_SlateDark", finmat="M_Mon_Ghost", jaw=0.33, mouth_z=-0.05, teeth=9, tooth_len=0.055, eye_r=0.006,
                  eye_at=(0.88, 0.55), ragged=True, caudal="shark",
                  prof=[(0.3, 0.42, 0.42, 0.0), (0.45, 0.7, 0.72, 0.0), (0.6, 0.92, 0.95, 0.05), (0.72, 1.0, 1.0, 0.08), (0.85, 1.0, 0.95, 0.1), (0.95, 0.9, 0.8, 0.08), (1.0, 0.7, 0.55, 0.05)])
b = C.parts["Body"]["b"]
# skull plate over the head
b.tube([(0, y_of(0.66), 3.4 * 0.95), (0, y_of(0.8), 3.4 * 1.06), (0, y_of(0.95), 3.4 * 0.86), (0, y_of(1.02), 3.4 * 0.45)],
       [(3.2 * 0.9, 0.6), (3.2 * 1.0, 0.7), (3.2 * 0.92, 0.6), (3.2 * 0.6, 0.3)], "M_Mon_Bone", sides=12)
# cyan veins along the flank
for sd in (-1, 1):
    for k in range(9):
        y = y_of(0.68 - k * 0.045)
        b.sphere((sd * 3.2 * (0.97 - k * 0.04), y, -0.4 + 0.15 * sin(k)), 0.18, "M_Mon_GlowCyan", u=6, v=4)
# long hanging teeth curtain from the upper jaw
for k in range(7):
    s = 0.7 + k * 0.045
    for sd in (-1, 1):
        b.cone((sd * 3.2 * 0.72, y_of(s), -0.2), (0, 0.15, -1), 3.4 * (1.0 if k % 2 else 0.7), 0.35, "M_Mon_Bone", seg=5)
C.light("Body", (0, y_of(0.6), -1.5), [0.3, 0.9, 1.0], 22.0, 1.5)
C.extra = {"mouth": U(info["mouth"])}
C.finish()

# 2. Hollow Warden - floating wraith with a white skull mask, a cloak of tendrils and a glowing halo
C = Creature("HollowWarden", 2, 9.0)
body = C.part("Torso", None, (0, 0, 0), "body")
body.tube([(0, 0, 3.0), (0, 0, 2.6), (0, 0, 1.6), (0, 0, 0.2), (0, 0, -1.6)], [0.0, (0.75, 0.6), (1.0, 0.75), (0.85, 0.65), (0.55, 0.45)], "M_Mon_Ghost", sides=10, up=(0, 1, 0))
for sd in (-1, 1):   # shoulders / cloak flaps
    body.plate([(sd * 0.8, 0.0, 2.4), (sd * 2.2, -0.3, 1.2), (sd * 2.0, -0.4, -0.5), (sd * 1.2, -0.2, -1.8), (sd * 0.7, 0.0, 0.5)], (0, 1, 0), 0.12, "M_Mon_Ghost")
head = C.part("Head", "Torso", (0, 0, 2.9), "lure")
head.tube([(0, -0.25, 3.0), (0, -0.25, 3.9), (0, -0.4, 4.6)], [(0.75, 0.7), (0.85, 0.75), 0.0], "M_Mon_Ghost", sides=10, up=(0, 1, 0))   # hood
head.tube([(0, 0.15, 2.7), (0, 0.32, 3.4), (0, 0.3, 4.05), (0, 0.15, 4.3)], [(0.38, 0.3), (0.55, 0.38), (0.5, 0.34), (0.2, 0.1)], "M_Mon_Bone", sides=10, up=(0, 1, 0))   # mask
for sd in (-1, 1):
    head.sphere((sd * 0.22, 0.6, 3.6), 0.14, "M_Mon_Black", u=8, v=6, scale=(1, 0.6, 1.3))
    head.sphere((sd * 0.22, 0.63, 3.6), 0.06, "M_Mon_GlowCyan", u=6, v=4)
head.cone((0, 0.62, 3.1), (0, 0.4, -1), 0.6, 0.12, "M_Mon_Black", seg=5)            # gaping mouth slit
halo = C.part("Halo", "Head", (0, -0.6, 3.6), "halo")
for k in range(4):     # broken ring with four gaps
    a0 = k * pi / 2 + 0.18
    pts = [(2.0 * cos(a0 + q * (pi / 2 - 0.36) / 6), -0.6, 3.6 + 2.0 * sin(a0 + q * (pi / 2 - 0.36) / 6)) for q in range(7)]
    halo.tube(pts, [0.07] * 7, "M_Mon_GlowCyan", sides=6, up=(0, 1, 0))
for t in range(7):     # tendrils hanging from the cloak
    a = -0.9 + t * 0.3
    x0 = 0.8 * sin(a) * 1.3
    pts = [(x0, -0.1 + 0.2 * cos(a), -1.4)] + [(x0 * (1 + 0.1 * s), -0.1 - 0.15 * s, -1.4 - s * 1.2) for s in range(1, 6)]
    def blade(b, i, a0, a1, r0, r1):
        b.plate([a0 + V((-r0 * 2.2, 0, 0)), a0 + V((r0 * 2.2, 0, 0)), a1 + V((r1 * 1.4, 0, 0)), a1 + V((-r1 * 1.4, 0, -0.2))], (0, 1, 0), 0.05, "M_Mon_Ghost")
    chain_tube(C, f"T{t}_", "Torso", pts, [0.16, 0.14, 0.11, 0.08, 0.05, 0.0], "M_Mon_SlateDark", sides=6, anim="tent", k=t, extra=blade)
C.light("Halo", (0, -0.6, 3.6), [0.3, 0.9, 1.0], 14.0, 2.0)
C.extra = {"mouth": U((0, 0.6, 3.2)), "upright": True}
C.finish()

# 3. Abyss Isopod - armoured, spiked, with glowing cracks; crawls the trench floor
C = Creature("AbyssIsopod", 2, 10.0)
s = C.part("Shell", None, (0, 0, 0), "body")
for k in range(7):          # overlapping plates
    y0 = 4.2 - k * 1.25
    w = 2.6 - abs(k - 2.5) * 0.25
    s.tube([(0, y0 + 0.3, 1.2), (0, y0 - 0.2, 1.35), (0, y0 - 1.25, 1.2)], [(w * 0.9, 1.6), (w, 1.75), (w * 0.95, 1.6)], "M_Mon_Iso", sides=12, sq=0.8)
    s.tube([(0, y0 - 1.0, 1.0), (0, y0 - 1.15, 1.0)], [(w * 1.02, 1.7), (w * 1.0, 1.65)], "M_Mon_GlowOrange", sides=12, sq=0.8)
    for q in range(5):          # spikes along the top
        a = pi * (0.15 + q * 0.175)
        s.cone((w * 0.95 * cos(a), y0 - 0.5, 1.2 + 1.65 * sin(a)), (cos(a), -0.4, sin(a) + 0.2), 1.1 + 0.4 * (q == 2), 0.22, "M_Mon_Iso", seg=5)
s.tube([(0, -4.6, 0.5), (0, 4.6, 0.5)], [(2.2, 0.8), (1.9, 0.7)], "M_Mon_SlateDark", sides=10)
s.tube([(0, 4.3, 0.9), (0, 5.2, 0.8), (0, 5.6, 0.6)], [(1.7, 1.1), (1.4, 0.9), (0.6, 0.4)], "M_Mon_Iso", sides=12)     # head
for sd in (-1, 1):
    eye(s, (sd * 0.9, 5.35, 1.0), 0.22, glow="M_Mon_GlowOrange")
    s.tube([(sd * 0.4, 5.5, 0.3), (sd * 1.2, 6.8, 0.2), (sd * 1.8, 8.0, 0.6)], [0.12, 0.08, 0.0], "M_Mon_Iso", sides=6)   # antennae
for k in range(6):
    yk = 3.4 - k * 1.3
    for sd, side in ((-1, "L"), (1, "R")):
        hip = (sd * 2.0, yk, 0.4)
        knee = (sd * 3.0, yk + 0.3, 0.9)
        foot = (sd * 3.3, yk + 0.7, -1.2)
        u = C.part(f"Leg{side}{k}a", "Shell", hip, "leg", side=sd, k=k, i=0)
        u.tube([hip, knee], [0.28, 0.22], "M_Mon_Iso", sides=7)
        l = C.part(f"Leg{side}{k}b", f"Leg{side}{k}a", knee, "leg", side=sd, k=k, i=1)
        l.tube([knee, (sd * 3.35, yk + 0.6, -0.2), foot], [0.22, 0.17, 0.0], "M_Mon_Iso", sides=7)
C.light("Shell", (0, 5.5, 1.0), [1.0, 0.55, 0.2], 14.0, 1.5)
C.extra = {"mouth": U((0, 5.6, 0.4)), "walker": True, "footY": -1.2}
C.finish()

# 4. Thorn Lamprey - giant spiked worm with a ring of teeth and yellow lights
C = Creature("ThornLamprey", 2, 30.0)
def thorns(b, i, y, sl, r):
    for q in range(3):
        a = pi / 2 + (q - 1) * 0.7
        b.cone((r * 0.95 * cos(a), y - sl * 0.4, r * 0.95 * sin(a)), (cos(a) * 0.7, -0.7, sin(a)), r * 0.9, r * 0.15, "M_Mon_Rust", seg=5)
def tail_frill(b, y, R):
    b.plate([(0, y + 1.0, 0), (0, y - 3.0, R * 2.2), (0, y - 2.0, 0), (0, y - 3.0, -R * 2.2)], (1, 0, 0), 0.15, "M_Mon_Rust")
serpent(C, 30.0, 1.6, 14, "M_Mon_Olive", lamprey_head(1.6, teeth_n=18, spikes=True), light_mat="M_Mon_GlowYellow", spikes=thorns, frill=tail_frill)
C.light("Head", (0, 14.0, 0), [1.0, 0.6, 0.2], 14.0, 1.6)
C.extra = {"mouth": U((0, 15.0, 0))}
C.finish()

# 5. Deep Kraken - octopus with rows of glowing eyes and eight arms with glowing suckers
C = Creature("DeepKraken", 2, 18.0)
m = C.part("Mantle", None, (0, 0, 0), "body")
m.tube([(0, -1.0, 6.5), (0, -0.6, 5.5), (0, -0.2, 3.5), (0, 0.2, 1.5), (0, 0.3, 0.2), (0, 0.2, -0.8)], [0.0, (1.4, 1.2), (2.4, 2.1), (2.6, 2.4), (2.2, 2.0), (1.6, 1.5)], "M_Mon_Kraken", sides=14, up=(0, 1, 0))
for sd in (-1, 1):
    m.plate([(sd * 1.6, -0.4, 5.0), (sd * 2.8, -0.8, 6.0), (sd * 2.4, -0.6, 4.2), (sd * 2.0, -0.3, 3.2)], (1, 0, 0), 0.12, "M_Mon_Kraken")
for row, (z, n) in enumerate(((0.9, 4), (1.6, 2))):
    for k in range(n):
        x = (k - (n - 1) / 2) * 0.75
        m.sphere((x, 2.0 - abs(x) * 0.25, z), 0.32, "M_Mon_Black", u=8, v=6)
        m.sphere((x, 2.18 - abs(x) * 0.25, z), 0.2, "M_Mon_GlowRed", u=8, v=6)
for t in range(8):
    a = 2 * pi * t / 8 + pi / 8
    pts = [(1.2 * cos(a), 1.2 * sin(a), -0.6)]
    for q in range(1, 7):
        r = 1.2 + q * 1.1
        pts.append((r * cos(a + 0.12 * q), r * sin(a + 0.12 * q), -0.6 - q * 1.0 + 0.25 * q * q * 0.1))
    rads = [0.6, 0.52, 0.44, 0.36, 0.27, 0.17, 0.0]
    def suckers(b, i, a0, a1, r0, r1):
        for q in range(2):
            p = a0.lerp(a1, (q + 0.5) / 2)
            rr = r0 + (r1 - r0) * (q + 0.5) / 2
            b.sphere(p + V((0, 0, -rr * 0.9)), rr * 0.3, "M_Mon_GlowRed", u=6, v=4)
    chain_tube(C, f"T{t}_", "Mantle", pts, rads, "M_Mon_Kraken", sides=8, anim="tent", k=t, extra=suckers)
C.light("Mantle", (0, 2.4, 1.2), [1.0, 0.2, 0.15], 16.0, 1.5)
C.extra = {"mouth": U((0, 0.3, -1.0)), "upright": True}
C.finish()

# 6. Grave Angler - giant skeletal angler with tattered fins and a lure
C = Creature("GraveAngler", 2, 12.0)
info, y_of = fish(C, 12.0, 2.4, 2.6, "M_Mon_SlateDark", finmat="M_Mon_FinRed", jaw=0.3, mouth_z=-0.05, teeth=7, tooth_len=0.09, eye_r=0.012,
                  eye_at=(0.86, 0.55), ragged=True, caudal="fan",
                  prof=[(0.3, 0.32, 0.36, 0.0), (0.45, 0.62, 0.68, 0.05), (0.6, 0.95, 0.98, 0.1), (0.75, 1.1, 1.08, 0.1), (0.87, 1.05, 1.0, 0.05), (0.95, 0.85, 0.85, 0.0), (1.0, 0.6, 0.65, -0.05)])
b = C.parts["Body"]["b"]
for k in range(6):        # exposed rib bones on the flank
    y = y_of(0.66 - k * 0.05)
    for sd in (-1, 1):
        b.tube([(sd * 2.4 * 0.95, y, 1.6), (sd * 2.4 * 1.08, y - 0.3, 0.2), (sd * 2.4 * 0.9, y - 0.5, -1.4)], [0.16, 0.18, 0.1], "M_Mon_Bone", sides=6)
stalk = [(0, y_of(0.86), 2.6 * 1.1), (0, y_of(0.95), 2.6 * 2.0), (0, y_of(1.12), 2.6 * 2.25), (0, y_of(1.3), 2.6 * 1.6)]
names = chain_tube(C, "Lure", "Body", stalk, [0.2, 0.16, 0.12, 0.09], "M_Mon_SlateDark", sides=6, anim="lure")
C.parts[names[-1]]["b"].sphere(stalk[-1], 0.5, "M_Mon_GlowYellow", u=10, v=8)
C.light(names[-1], stalk[-1], [1.0, 0.8, 0.35], 20.0, 3.0)
C.extra = {"mouth": U(info["mouth"])}
C.finish()

# 7. Rib Serpent - skull-headed serpent with purple glowing ribs
C = Creature("RibSerpent", 2, 28.0)
def skull_head(h, hy, R):
    y0 = hy - 28.0 * 0.18
    h.tube([(0, y0 - R * 0.2, 0), (0, y0 + R * 1.5, R * 0.1), (0, hy - R * 1.2, R * 0.25), (0, hy, -R * 0.05)], [(R, R * 0.9), (R * 1.2, R * 1.0), (R * 1.0, R * 0.7), (R * 0.4, R * 0.25)], "M_Mon_Bone", sides=12)
    for sd in (-1, 1):
        h.sphere((sd * R * 0.62, hy - R * 1.6, R * 0.55), R * 0.36, "M_Mon_Black", u=8, v=6)
        h.sphere((sd * R * 0.66, hy - R * 1.55, R * 0.55), R * 0.1, "M_Mon_GlowPurple", u=6, v=4)
        for q in range(3):        # back-swept horns
            h.cone((sd * R * 0.5, hy - R * (2.2 + q * 0.8), R * 0.8), (sd * 0.3, -1, 0.5), R * (2.2 - q * 0.4), R * 0.2, "M_Mon_BoneDark", seg=5)
    for k in range(7):
        t = (k + 0.5) / 7
        y = hy - R * 0.3 - t * R * 2.6
        for sd in (-1, 1):
            h.cone((sd * R * (0.45 + 0.45 * t), y, -R * 0.35), (0, 0.2, -1), R * 0.55, R * 0.1, "M_Mon_Teeth", seg=5)
def rib(b, i, y, sl, r):
    for q in range(2):
        yy = y - sl * (0.25 + q * 0.5)
        for sd in (-1, 1):
            b.tube([(0, yy, r * 0.9), (sd * r * 1.25, yy - sl * 0.1, r * 0.2), (sd * r * 1.05, yy - sl * 0.2, -r * 0.9), (sd * r * 0.3, yy - sl * 0.25, -r * 1.3)], [r * 0.12, r * 0.13, r * 0.1, 0.0], "M_Mon_Bone", sides=6)
    b.sphere((0, y - sl * 0.5, -r * 0.1), r * 0.6, "M_Mon_GlowPurple", u=8, v=6, scale=(1, 1.4, 0.9))
    b.plate([(0, y, r * 0.8), (0, y - sl * 0.3, r * 1.9), (0, y - sl * 0.7, r * 1.7), (0, y - sl, r * 0.8)], (1, 0, 0), r * 0.1, "M_Mon_Purple")
serpent(C, 28.0, 1.7, 14, "M_Mon_Purple", skull_head, ribs=rib)
RS = 1.7
jawp = (0, 14.0 - RS * 2.6, -RS * 0.35)
j = C.part("Jaw", "Head", jawp, "jaw")
j.tube([(0, 14.0 - RS * 2.8, -RS * 0.5), (0, 14.0 - RS * 0.5, -RS * 0.6)], [(RS * 0.85, RS * 0.35), (RS * 0.3, RS * 0.15)], "M_Mon_Bone", sides=10)
for k in range(6):
    t = (k + 0.5) / 6
    y = 14.0 - RS * 0.6 - t * RS * 2.0
    for sd in (-1, 1):
        j.cone((sd * RS * (0.25 + 0.45 * t), y, -RS * 0.35), (0, 0.15, 1), RS * 0.5, RS * 0.09, "M_Mon_Teeth", seg=5)
C.light("Head", (0, 9.0, 0), [0.7, 0.3, 1.0], 16.0, 1.5)
C.extra = {"mouth": U((0, 14.0, -0.5))}
C.finish()

# 8. Abyss Maw - a giant worm mouth that waits in the trench floor
C = Creature("AbyssMaw", 2, 14.0)
base = C.part("Base", None, (0, 0, 0), "body")
for k in range(26):       # rock crust and crystals around the opening
    a = 2 * pi * k / 26
    r = 7.2 + random.random() * 1.6
    base.cone((r * cos(a), r * sin(a), -0.5), (cos(a) * 0.3, sin(a) * 0.3, 1), 1.5 + random.random() * 2.2, 0.9 + random.random() * 0.6, "M_Mon_SlateDark", seg=5)
    if k % 3 == 0:
        base.cone((r * 0.9 * cos(a), r * 0.9 * sin(a), 0.0), (cos(a) * 0.5, sin(a) * 0.5, 1), 1.4, 0.35, "M_Mon_GlowCyan", seg=5)
base.tube([(0, 0, -3.0), (0, 0, -0.2)], [9.0, 8.5], "M_Mon_SlateDark", sides=14, up=(0, 1, 0), cap=True)
body = C.part("Ring", "Base", (0, 0, 0), "bell")
body.tube([(0, 0, -0.5), (0, 0, 2.0), (0, 0, 3.2)], [6.0, 6.4, 6.1], "M_Mon_SlateDark", sides=18, up=(0, 1, 0), cap=False)
body.torus((0, 0, 3.2), 5.9, 0.45, "M_Mon_SlateDark", axis=(0, 0, 1), seg=24, seg2=6)
body.tube([(0, 0, 3.0), (0, 0, -1.5)], [5.6, 2.5], "M_Mon_Flesh", sides=18, up=(0, 1, 0), cap=True)
body.sphere((0, 0, -1.2), 2.2, "M_Mon_Black", u=12, v=8)
for k in range(8):        # plates with glowing crystals
    a = 2 * pi * k / 8 + 0.2
    body.plate([(6.45 * cos(a - 0.2), 6.45 * sin(a - 0.2), 0.3), (6.45 * cos(a + 0.2), 6.45 * sin(a + 0.2), 0.3),
                (6.5 * cos(a + 0.15), 6.5 * sin(a + 0.15), 2.6), (6.5 * cos(a - 0.15), 6.5 * sin(a - 0.15), 2.6)], (cos(a), sin(a), 0), 0.15, "M_Mon_SlateDark")
    body.sphere((6.6 * cos(a), 6.6 * sin(a), 1.5), 0.35, "M_Mon_GlowCyan", u=6, v=4)
for ring, (R, z, ln, n) in enumerate(((5.6, 3.0, 2.2, 20), (4.3, 1.2, 1.8, 16), (3.0, -0.4, 1.3, 12))):
    for k in range(n):
        a = 2 * pi * (k + ring * 0.5) / n
        body.cone((R * cos(a), R * sin(a), z), (-cos(a), -sin(a), -0.35), ln, ln * 0.22, "M_Mon_Teeth", seg=5)
C.light("Ring", (0, 0, 2.0), [0.3, 0.9, 1.0], 18.0, 1.4)
C.extra = {"mouth": U((0, 0, 2.0)), "lurker": True, "upright": True}
C.finish()

# ===================================================================== export
bpy.ops.export_scene.fbx(filepath=FBX, use_selection=False, object_types={"MESH"}, apply_unit_scale=True,
                         apply_scale_options="FBX_SCALE_ALL", axis_forward="-Z", axis_up="Y", mesh_smooth_type="FACE",
                         use_tspace=True, add_leaf_bones=False, path_mode="AUTO", embed_textures=False)
with open(os.path.join(OUT, "Monsters.json"), "w") as f:
    json.dump({"creatures": CREATURES}, f, indent=1)
tris = sum(sum(len(p.vertices) - 2 for p in o.data.polygons) for o in scene.objects if o.type == "MESH")
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(HERE, "Monsters.blend"))
print("MONSTERS", len(CREATURES), "PARTS", len(scene.objects), "TRIS", tris, "EXPORTED", FBX)
