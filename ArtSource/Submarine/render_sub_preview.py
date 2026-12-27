# Quick EEVEE preview renders of Submarine.blend (exterior + each interior room).
# blender --background Submarine.blend --python render_sub_preview.py -- <out_dir> [names...]
import bpy, sys, os, math
from mathutils import Vector

argv = sys.argv[sys.argv.index("--") + 1:]
OUT = argv[0]
ONLY = set(argv[1:])
os.makedirs(OUT, exist_ok=True)
sc = bpy.context.scene
for eng in ("BLENDER_EEVEE", "BLENDER_EEVEE_NEXT"):
    try:
        sc.render.engine = eng; break
    except Exception:
        pass
sc.render.resolution_x, sc.render.resolution_y = 1280, 720
sc.view_settings.view_transform = "AgX"
w = bpy.data.worlds.new("W"); sc.world = w
w.use_nodes = True
w.node_tree.nodes["Background"].inputs[0].default_value = (0.02, 0.035, 0.05, 1)
w.node_tree.nodes["Background"].inputs[1].default_value = 1.0

COLORS = {"Warm": ((1, 0.8, 0.55), 60), "Dim": ((1, 0.75, 0.5), 25), "Cool": ((0.8, 0.9, 1), 60), "Red": ((1, 0.15, 0.1), 50),
          "Flicker": ((1, 0.85, 0.6), 40), "Bunk": ((1, 0.75, 0.45), 8), "Console": ((0.4, 1, 0.7), 15)}
for o in list(sc.objects):
    if o.name.startswith("LP_"):
        kind = o.name.split("_")[1]
        if kind in COLORS:
            ld = bpy.data.lights.new(o.name + "_L", "POINT"); ld.color, ld.energy = COLORS[kind]; ld.shadow_soft_size = 0.1
            lo = bpy.data.objects.new(o.name + "_L", ld); sc.collection.objects.link(lo); lo.location = o.matrix_world.translation
    if o.name.startswith("Trigger_"):
        o.hide_render = True

sun_d = bpy.data.lights.new("Sun", "SUN"); sun_d.energy = 2.5
sun = bpy.data.objects.new("Sun", sun_d); sc.collection.objects.link(sun); sun.rotation_euler = (math.radians(50), 0, math.radians(30))
cam_d = bpy.data.cameras.new("Cam"); cam = bpy.data.objects.new("Cam", cam_d); sc.collection.objects.link(cam); sc.camera = cam

SHOTS = {
    "ext_front34": ((9, 21, 5.5), (0, 4, 2.0), 35, True),
    "ext_side": ((26, -1, 3.5), (0, -1, 2.2), 35, True),
    "ext_rear34": ((-9, -21, 3.5), (0, -8, 1.6), 35, True),
    "ext_front": ((0, 22, 2.6), (0, 0, 2.6), 40, True),
    "ext_top": ((6, 2, 11), (0, 4, 4.5), 30, True),
    "int_control": ((0, 4.4, 1.75), (0, 11, 1.6), 16, False),
    "int_control_back": ((0.4, 10.4, 1.9), (0, 4.0, 1.4), 16, False),
    "int_corridor": ((0, 6.3, 1.7), (0, -3, 1.4), 20, False),
    "int_kitchen": ((-0.3, 0.3, 1.9), (-1.8, 3.0, 1.3), 16, False),
    "int_sleeping": ((0.7, 0.3, 1.8), (1.8, 3.2, 1.3), 16, False),
    "int_storage": ((0, -0.5, 1.8), (0, -4.6, 1.2), 18, False),
    "int_storage_stbd": ((-0.4, -1.2, 1.7), (1.8, -3.6, 1.3), 18, False),
    "int_engine": ((0, -4.9, 1.9), (0, -9.4, 1.2), 18, False),
    "int_shaft": ((0, 6.0, 1.0), (0, 6.0, 5.3), 16, False),
}
for name, (loc, tgt, lens, sunon) in SHOTS.items():
    if ONLY and name not in ONLY:
        continue
    cam.location = loc
    cam.rotation_euler = (Vector(tgt) - Vector(loc)).to_track_quat("-Z", "Y").to_euler()
    cam_d.lens = lens
    cam_d.clip_start = 0.05
    sun.hide_render = not sunon
    w.node_tree.nodes["Background"].inputs[1].default_value = 1.0 if sunon else 0.2
    sc.render.filepath = os.path.join(OUT, name + ".png")
    bpy.ops.render.render(write_still=True)
    print("SHOT", name)
