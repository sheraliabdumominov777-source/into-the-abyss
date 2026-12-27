# Renders preview images of Diver.blend.
# blender --background Diver.blend --python render_preview.py -- <out_dir> [mode]
import bpy, sys, os, math
from mathutils import Vector

argv = sys.argv[sys.argv.index("--") + 1:]
OUT = argv[0]
MODE = argv[1] if len(argv) > 1 else "all"
os.makedirs(OUT, exist_ok=True)
sc = bpy.context.scene
for eng in ("BLENDER_EEVEE", "BLENDER_EEVEE_NEXT", "BLENDER_WORKBENCH"):
    try:
        sc.render.engine = eng; break
    except Exception:
        pass
print("ENGINE", sc.render.engine)
sc.render.resolution_x, sc.render.resolution_y = 640, 800
sc.render.film_transparent = False
w = bpy.data.worlds.new("W"); sc.world = w
w.use_nodes = True
w.node_tree.nodes["Background"].inputs[0].default_value = (0.03, 0.05, 0.1, 1)
w.node_tree.nodes["Background"].inputs[1].default_value = 1.0
sc.view_settings.view_transform = "Standard"

def light(name, loc, energy, typ="AREA", size=2):
    ld = bpy.data.lights.new(name, typ); ld.energy = energy
    if typ == "AREA": ld.size = size
    o = bpy.data.objects.new(name, ld); sc.collection.objects.link(o)
    o.location = loc
    d = Vector((0, 0, 0.75)) - Vector(loc)
    o.rotation_euler = d.to_track_quat('-Z', 'Y').to_euler()
light("Key", (-2, -3, 3), 500)
light("Fill", (3, -2, 1.5), 180)
light("Rim", (0, 3, 2.5), 350)

cam_d = bpy.data.cameras.new("Cam"); cam_d.lens = 50
cam = bpy.data.objects.new("Cam", cam_d); sc.collection.objects.link(cam); sc.camera = cam

def shoot(fname, yaw_deg, dist=4.2, h=0.85, target=0.72):
    a = math.radians(yaw_deg)
    cam.location = (math.sin(a) * dist, -math.cos(a) * dist, h)
    d = Vector((0, 0, target)) - cam.location
    cam.rotation_euler = d.to_track_quat('-Z', 'Y').to_euler()
    sc.render.filepath = os.path.join(OUT, fname)
    bpy.ops.render.render(write_still=True)

arm = bpy.data.objects["Diver"]
if MODE in ("all", "turn"):
    arm.animation_data.action = bpy.data.actions["Idle"]; sc.frame_set(0)
    for yaw, nm in ((0, "front"), (35, "threequarter"), (90, "side"), (180, "back")):
        shoot(f"turn_{nm}.png", yaw)
if MODE in ("all", "anim"):
    for an, frames in (("Walk", (0, 8, 16, 24)), ("Run", (0, 5, 10, 15)), ("SwimIdle", (0, 15, 30, 45)),
                       ("Swim", (0, 8, 15, 23)), ("Wave", (0, 8, 16, 24)), ("Idle", (0, 15, 30, 45))):
        arm.animation_data.action = bpy.data.actions[an]
        for f in frames:
            sc.frame_set(f)
            yaw = 60 if an in ("Swim",) else 30
            shoot(f"anim_{an}_{f:02d}.png", yaw, dist=4.6, h=1.0, target=0.7)
