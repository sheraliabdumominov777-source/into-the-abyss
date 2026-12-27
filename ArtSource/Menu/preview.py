import bpy, math
from mathutils import Vector
scene=bpy.context.scene
maw=bpy.data.objects["MenuMaw"]; maw.location=(2,34,2)
cam=bpy.data.cameras.new("C"); co=bpy.data.objects.new("C",cam); scene.collection.objects.link(co)
import os
co.location=eval(os.environ.get("CAMP","(-2,-9,2.2)")); d=Vector(eval(os.environ.get("CAMT","(1.5,30,7)")))-co.location; co.rotation_euler=d.to_track_quat('-Z','Y').to_euler()
cam.lens=24
scene.camera=co
scene.render.engine='BLENDER_WORKBENCH'
scene.display.shading.light='STUDIO'; scene.display.shading.color_type='MATERIAL'
scene.render.resolution_x=960; scene.render.resolution_y=540
scene.render.filepath=r"C:/Users/User/AppData/Local/Temp/claude/s/761376013097/scratchpad/"+os.environ.get("OUTN","menu_bd")+".png"
bpy.ops.render.render(write_still=True)
