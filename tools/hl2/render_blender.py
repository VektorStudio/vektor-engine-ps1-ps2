"""Render de conferência da área exportada pelo tools/hl2/mapa.py (Blender em segundo plano, Workbench com textura e
recorte das faces de costas ligado: uma face com a ordem errada some)."""
import math
import sys

import bpy

argv = sys.argv[sys.argv.index("--") + 1:]
obj_path, saida = argv[0], argv[1]
cx, cy, cz, yaw = (float(v) for v in argv[2:6])

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.wm.obj_import(filepath=obj_path, forward_axis="NEGATIVE_Z", up_axis="Y")
cena = bpy.context.scene
cena.render.engine = "BLENDER_WORKBENCH"
cena.display.shading.light = "FLAT"
cena.display.shading.color_type = "TEXTURE"
cena.display.shading.show_backface_culling = len(argv) < 7
cena.render.resolution_x, cena.render.resolution_y = 960, 540
cena.world = bpy.data.worlds.new("w")
for img in bpy.data.images:
    img.alpha_mode = "NONE"
for mat in bpy.data.materials:
    for no in mat.node_tree.nodes if mat.use_nodes else []:
        if no.type == "TEX_IMAGE":
            no.interpolation = "Closest"

cam_data = bpy.data.cameras.new("cam")
cam_data.lens = 18
cam_data.clip_start, cam_data.clip_end = 0.05, 500
cam = bpy.data.objects.new("cam", cam_data)
cena.collection.objects.link(cam)
cena.camera = cam


def foto(nome, local, rot):
    cam.location = local
    cam.rotation_euler = rot
    cena.render.filepath = saida + nome
    bpy.ops.render.render(write_still=True)


# do olho do jogador (64 polegadas acima da origem do info_player_start), na direção do ângulo do mapa e no oposto
s = 0.0254
olho = (cx * s, cy * s, (cz + 64) * s)
for k, giro in enumerate((0, 180)):
    a = math.radians(yaw + giro)
    foto(f"_jogador{k}.png", olho, (math.radians(90), 0, a - math.radians(90)))

# de cima, a área inteira
mundo = [o.matrix_world @ v.co for o in bpy.data.objects if o.type == "MESH" for v in o.data.vertices]
xs = [p.x for p in mundo]
ys = [p.y for p in mundo]
zs = [p.z for p in mundo]
cam_data.type = "ORTHO"
cam_data.ortho_scale = max(max(xs) - min(xs), max(ys) - min(ys)) * 1.05
cena.display.shading.show_backface_culling = False
foto("_cima.png", ((max(xs) + min(xs)) / 2, (max(ys) + min(ys)) / 2, max(zs) + 50), (0, 0, 0))
print("faixa", min(xs), max(xs), min(ys), max(ys), min(zs), max(zs))
