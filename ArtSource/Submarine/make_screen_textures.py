# Renders the control-room monitor textures (depth, oxygen, sonar, nav, engine, ballast) with Workbench.
# Run: blender --background --factory-startup --python make_screen_textures.py -- <texture_out_dir>
import bpy, bmesh, sys, os, math, random

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
OUT = argv[0] if argv else os.path.join(os.path.dirname(os.path.abspath(__file__)), "Textures")
os.makedirs(OUT, exist_ok=True)
FONT_PATH = os.path.join(os.path.dirname(bpy.app.binary_path), "5.2", "datafiles", "fonts", "DejaVuSansMono.woff2")

W, H = 1.6, 1.0  # world units of one screen (16:10)
GREEN = (0.25, 1.0, 0.55, 1); DIM = (0.08, 0.35, 0.18, 1); AMBER = (1.0, 0.62, 0.12, 1)
RED = (1.0, 0.18, 0.12, 1); CYAN = (0.3, 0.85, 1.0, 1); WHITE = (0.85, 0.95, 0.9, 1)


def reset():
    global _font
    _font = None
    bpy.ops.wm.read_factory_settings(use_empty=True)
    sc = bpy.context.scene
    sc.render.engine = "BLENDER_WORKBENCH"
    sc.display.shading.light = "FLAT"
    sc.display.shading.color_type = "OBJECT"
    sc.display.shading.show_object_outline = False
    sc.view_settings.view_transform = "Standard"
    sc.render.resolution_x, sc.render.resolution_y = 1024, 640
    sc.render.film_transparent = False
    sc.display.shading.background_type = "VIEWPORT"
    w = bpy.data.worlds.new("W"); sc.world = w; w.color = (0.004, 0.02, 0.012)
    sc.render.image_settings.file_format = "PNG"
    cam_d = bpy.data.cameras.new("Cam"); cam_d.type = "ORTHO"; cam_d.ortho_scale = W
    cam = bpy.data.objects.new("Cam", cam_d); sc.collection.objects.link(cam); sc.camera = cam
    cam.location = (0, 0, 10)
    return sc


def obj_from_bm(bm, color, z=0.0):
    me = bpy.data.meshes.new("m"); bm.to_mesh(me); bm.free()
    o = bpy.data.objects.new("o", me); bpy.context.scene.collection.objects.link(o)
    o.color = color; o.location.z = z
    return o


def rect(x0, y0, x1, y1, color, z=0.01):
    bm = bmesh.new()
    vs = [bm.verts.new((x, y, 0)) for x, y in ((x0, y0), (x1, y0), (x1, y1), (x0, y1))]
    bm.faces.new(vs)
    return obj_from_bm(bm, color, z)


def ring(cx, cy, r, w, color, z=0.02, seg=96, a0=0.0, a1=math.tau):
    bm = bmesh.new(); outer = []; inner = []
    for i in range(seg + 1):
        a = a0 + (a1 - a0) * i / seg
        outer.append(bm.verts.new((cx + math.cos(a) * r, cy + math.sin(a) * r, 0)))
        inner.append(bm.verts.new((cx + math.cos(a) * (r - w), cy + math.sin(a) * (r - w), 0)))
    for i in range(seg):
        bm.faces.new((outer[i], outer[i + 1], inner[i + 1], inner[i]))
    return obj_from_bm(bm, color, z)


def disc(cx, cy, r, color, z=0.02, seg=48):
    bm = bmesh.new()
    c = bm.verts.new((cx, cy, 0))
    vs = [bm.verts.new((cx + math.cos(i / seg * math.tau) * r, cy + math.sin(i / seg * math.tau) * r, 0)) for i in range(seg)]
    for i in range(seg):
        bm.faces.new((c, vs[i], vs[(i + 1) % seg]))
    return obj_from_bm(bm, color, z)


def line(x0, y0, x1, y1, w, color, z=0.02):
    dx, dy = x1 - x0, y1 - y0; l = math.hypot(dx, dy) or 1
    nx, ny = -dy / l * w / 2, dx / l * w / 2
    bm = bmesh.new()
    vs = [bm.verts.new((x0 + nx, y0 + ny, 0)), bm.verts.new((x1 + nx, y1 + ny, 0)),
          bm.verts.new((x1 - nx, y1 - ny, 0)), bm.verts.new((x0 - nx, y0 - ny, 0))]
    bm.faces.new(vs)
    return obj_from_bm(bm, color, z)


def poly(points, w, color, closed=False):
    for i in range(len(points) - (0 if closed else 1)):
        a = points[i]; b = points[(i + 1) % len(points)]
        line(a[0], a[1], b[0], b[1], w, color)


_font = None  # reloaded after every reset
def text(s, x, y, size, color, align="LEFT", z=0.03):
    global _font
    if _font is None:
        try:
            _font = bpy.data.fonts.load(FONT_PATH)
        except Exception:
            _font = False
    cu = bpy.data.curves.new("t", "FONT"); cu.body = s; cu.size = size
    cu.align_x = align; cu.align_y = "CENTER"
    if _font:
        cu.font = _font
    o = bpy.data.objects.new("t", cu); bpy.context.scene.collection.objects.link(o)
    o.location = (x, y, z); o.color = color
    return o


def frame_common(title, color=GREEN):
    rect(-W / 2, -H / 2, W / 2, H / 2, (0.006, 0.03, 0.018, 1), z=0)
    # scanline grid
    for i in range(41):
        y = -H / 2 + i * H / 40
        rect(-W / 2, y, W / 2, y + 0.002, (0.02, 0.07, 0.04, 1), z=0.005)
    rect(-W / 2 + 0.02, H / 2 - 0.13, W / 2 - 0.02, H / 2 - 0.125, DIM)
    text(title, -W / 2 + 0.05, H / 2 - 0.07, 0.075, color)
    text("ITA-07", W / 2 - 0.05, H / 2 - 0.07, 0.055, DIM, "RIGHT")
    poly([(-W / 2 + 0.01, -H / 2 + 0.01), (W / 2 - 0.01, -H / 2 + 0.01), (W / 2 - 0.01, H / 2 - 0.01), (-W / 2 + 0.01, H / 2 - 0.01)], 0.006, DIM, True)


def render(name):
    sc = bpy.context.scene
    sc.render.filepath = os.path.join(OUT, name + ".png")
    bpy.ops.render.render(write_still=True)
    print("rendered", name)


# ------------------------------------------------------------------ DEPTH
reset(); frame_common("DEPTH / PRESSURE")
text("0347", -0.25, 0.12, 0.34, GREEN, "CENTER")
text("METRES", -0.25, -0.12, 0.07, DIM, "CENTER")
text("PRESSURE  35.7 ATM", -0.25, -0.26, 0.06, GREEN, "CENTER")
text("ASCENT RATE  -0.0 m/s", -0.25, -0.36, 0.05, DIM, "CENTER")
x0 = 0.42; rect(x0, -0.42, x0 + 0.08, 0.3, (0.02, 0.1, 0.05, 1))
rect(x0, -0.42, x0 + 0.08, -0.05, AMBER)
for i in range(15):
    y = -0.42 + i * 0.72 / 14
    line(x0 + 0.09, y, x0 + (0.16 if i % 2 == 0 else 0.12), y, 0.005, GREEN)
    if i % 2 == 0:
        text(str(i * 50), x0 + 0.33, y, 0.04, DIM, "RIGHT")
text("CRUSH DEPTH 650m", 0.55, 0.36, 0.04, RED, "CENTER")
render("T_Sub_Screen_Depth")

# ------------------------------------------------------------------ OXYGEN
reset(); frame_common("LIFE SUPPORT", CYAN)
for i, (lab, val, col) in enumerate((("O2 SUPPLY", 0.86, CYAN), ("CO2 SCRUB", 0.64, GREEN), ("CABIN PRESS", 0.95, GREEN), ("POWER", 0.41, AMBER))):
    y = 0.22 - i * 0.18
    text(lab, -0.72, y, 0.055, WHITE)
    rect(-0.2, y - 0.04, 0.5, y + 0.04, (0.02, 0.08, 0.06, 1))
    rect(-0.2, y - 0.04, -0.2 + 0.7 * val, y + 0.04, col)
    text(f"{int(val * 100)}%", 0.72, y, 0.06, col, "RIGHT")
text("CREW 4/4   AIR OK", 0.0, -0.42, 0.05, DIM, "CENTER")
render("T_Sub_Screen_Oxygen")

# ------------------------------------------------------------------ SONAR
reset(); frame_common("SONAR  ACTIVE")
cx, cy = -0.2, -0.06
for r in (0.12, 0.24, 0.36):
    ring(cx, cy, r, 0.006, DIM)
line(cx - 0.4, cy, cx + 0.4, cy, 0.004, DIM); line(cx, cy - 0.4, cx, cy + 0.4, 0.004, DIM)
for k in range(30):  # sweep wedge fading
    a = math.radians(40 + k * 1.6)
    line(cx, cy, cx + math.cos(a) * 0.38, cy + math.sin(a) * 0.38, 0.012, (0.01 + 0.003 * k, 0.04 + 0.012 * k, 0.02 + 0.006 * k, 1))
random.seed(3)
for _ in range(9):
    a = random.random() * math.tau; r = random.uniform(0.05, 0.35)
    disc(cx + math.cos(a) * r, cy + math.sin(a) * r, 0.008, GREEN, z=0.04)
disc(cx + 0.21, cy + 0.19, 0.022, RED, z=0.04)
text("CONTACT", 0.32, 0.24, 0.055, RED)
text("BRG 042", 0.32, 0.12, 0.05, GREEN)
text("RNG 280m", 0.32, 0.02, 0.05, GREEN)
text("SIZE ???", 0.32, -0.08, 0.05, AMBER)
text("UNKNOWN", 0.32, -0.2, 0.05, RED)
render("T_Sub_Screen_Sonar")

# ------------------------------------------------------------------ NAV
reset(); frame_common("NAVIGATION", CYAN)
for i in range(9):
    x = -0.7 + i * 0.12; line(x, -0.42, x, 0.3, 0.003, DIM)
for i in range(7):
    y = -0.42 + i * 0.12; line(-0.7, y, 0.26, y, 0.003, DIM)
random.seed(5)
pts = [(-0.65, -0.35)]
for i in range(9):
    pts.append((pts[-1][0] + 0.1, pts[-1][1] + random.uniform(-0.03, 0.12)))
poly(pts, 0.01, CYAN)
disc(pts[-1][0], pts[-1][1], 0.02, AMBER, z=0.04)
# terrain contour lines
for k in range(3):
    p = [(-0.7 + i * 0.06, -0.1 + k * 0.12 + 0.05 * math.sin(i * 0.7 + k)) for i in range(17)]
    poly(p, 0.004, (0.1, 0.3, 0.35, 1))
text("HDG 274", 0.36, 0.22, 0.06, CYAN)
text("SPD 3.8 kn", 0.36, 0.1, 0.06, CYAN)
text("TRIM -2.0", 0.36, -0.02, 0.06, GREEN)
text("WPT 03", 0.36, -0.14, 0.06, AMBER)
text("ETA 00:41", 0.36, -0.26, 0.06, GREEN)
render("T_Sub_Screen_Nav")

# ------------------------------------------------------------------ ENGINE
reset(); frame_common("PROPULSION", AMBER)
for side, x, ang in (("ENGINE L", -0.38, 62), ("ENGINE R", 0.38, 78)):
    ring(x, 0.02, 0.24, 0.018, DIM, a0=math.radians(-20), a1=math.radians(200))
    ring(x, 0.02, 0.24, 0.018, AMBER, z=0.03, a0=math.radians(ang), a1=math.radians(200))
    line(x, 0.02, x + math.cos(math.radians(ang)) * 0.2, 0.02 + math.sin(math.radians(ang)) * 0.2, 0.012, WHITE)
    disc(x, 0.02, 0.025, WHITE, z=0.04)
    text(side, x, -0.2, 0.055, WHITE, "CENTER")
    text("1240 RPM" if side.endswith("L") else "1185 RPM", x, -0.3, 0.05, AMBER, "CENTER")
text("TEMP 71C   COOLANT OK", 0.0, -0.42, 0.05, GREEN, "CENTER")
render("T_Sub_Screen_Engine")

# ------------------------------------------------------------------ BALLAST / HULL STATUS
reset(); frame_common("HULL / BALLAST")
# hull silhouette
outline = [(-0.6, 0.0), (-0.52, 0.09), (0.35, 0.09), (0.55, 0.05), (0.62, 0.0), (0.55, -0.06), (-0.52, -0.08)]
poly(outline, 0.008, GREEN, True)
for i, c in enumerate((GREEN, GREEN, AMBER, GREEN, RED)):
    rect(-0.45 + i * 0.19, -0.05, -0.3 + i * 0.19, 0.05, c)
text("COMPARTMENT 5  LEAK?", 0.0, -0.22, 0.055, RED, "CENTER")
text("BALLAST  FWD 62%   AFT 58%", 0.0, 0.28, 0.05, GREEN, "CENTER")
text("HULL INTEGRITY 91%", 0.0, -0.36, 0.05, AMBER, "CENTER")
render("T_Sub_Screen_Status")
print("SCREENS DONE")
