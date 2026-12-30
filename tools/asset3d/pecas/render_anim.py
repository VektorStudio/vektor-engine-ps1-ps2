# blender -b <arquivo.blend> --python tools/render_anim.py -- <acao> <saida_prefixo> <angulo> q1 q2 ...
import bpy, sys, math
a = sys.argv[sys.argv.index("--")+1:]
acao, out, ang = a[0], a[1], float(a[2]); quadros = [int(x) for x in a[3:]]
sc = bpy.context.scene
arm = [o for o in sc.objects if o.type == "ARMATURE"][0]
for tr in arm.animation_data.nla_tracks: tr.mute = True
arm.animation_data.action = bpy.data.actions[acao]
import os as _os
if _os.environ.get("REPOUSO") == "1": arm.data.pose_position = "REST"
import os
LUZ = os.environ.get("LUZ") == "1"
if LUZ:
    sol = bpy.data.objects.new("sol", bpy.data.lights.new("sol", "SUN")); sc.collection.objects.link(sol)
    sol.data.energy = 2.2; sol.rotation_euler = (math.radians(50), math.radians(10), math.radians(-35))
for o in sc.objects:
    if o.type != "MESH" or LUZ: continue
    for m in o.data.materials:
        nt = m.node_tree; outn = [n for n in nt.nodes if n.type == "OUTPUT_MATERIAL"][0]
        tx = [n for n in nt.nodes if n.type == "TEX_IMAGE"]; bs = [n for n in nt.nodes if n.type == "BSDF_PRINCIPLED"]
        em = nt.nodes.new("ShaderNodeEmission")
        if tx: nt.links.new(tx[0].outputs[0], em.inputs[0])
        else: em.inputs[0].default_value = bs[0].inputs["Base Color"].default_value
        nt.links.new(em.outputs[0], outn.inputs[0])
sc.render.engine = "BLENDER_EEVEE"
sc.world = bpy.data.worlds.new("w"); sc.world.use_nodes = True
nt = sc.world.node_tree; bg = [n for n in nt.nodes if n.type == "BACKGROUND"]
if not bg:
    bg = [nt.nodes.new("ShaderNodeBackground")]; outw = [n for n in nt.nodes if n.type == "OUTPUT_WORLD"] or [nt.nodes.new("ShaderNodeOutputWorld")]
    nt.links.new(bg[0].outputs[0], outw[0].inputs[0])
bg = bg[0]; bg.inputs[0].default_value = (0.20, 0.21, 0.23, 1); bg.inputs[1].default_value = 1.6 if LUZ else 1.0
sc.view_settings.view_transform = "Standard"
sc.render.resolution_x = 400; sc.render.resolution_y = 560
cam = bpy.data.objects.new("c", bpy.data.cameras.new("c")); sc.collection.objects.link(cam); sc.camera = cam
cam.data.type = "ORTHO"; cam.data.ortho_scale = float(os.environ.get("ZOOM", "2.0"))
r = math.radians(ang); cam.location = (5*math.sin(r), -5*math.cos(r), float(os.environ.get("CAMZ", "0.9"))); cam.rotation_euler = (math.pi/2, 0, r)
ALVO = os.environ.get("ALVO")
for q in quadros:
    sc.frame_set(q)
    if ALVO:
        pb = arm.pose.bones[ALVO]; c = arm.matrix_world @ ((pb.head + pb.tail) / 2)
        cam.location = (c.x + 5*math.sin(r), c.y - 5*math.cos(r), c.z)
    sc.render.filepath = f"{out}_{q:03d}.png"; bpy.ops.render.render(write_still=True)
print("ANIM OK")
