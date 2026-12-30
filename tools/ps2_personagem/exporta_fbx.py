"""O personagem de teste em FBX binário, gravado pelo Blender (DT-118), para conferir o leitor próprio (Ps2Fbx).

Uso (sem janela):
  blender --background --factory-startup --python tools/ps2_personagem/exporta_fbx.py -- <entrada.glb> <saida.fbx>

O glTF entra pelo importador do Blender e sai pelo exportador FBX dele, com uma AnimationStack por ação ("parado",
"andar", "pular"), a textura dentro do arquivo e sem os ossos de ponta (add_leaf_bones). A esfera que o importador
cria para desenhar os ossos (sem pai) sai antes: ela não é do personagem.
"""
import sys

import bpy

args = sys.argv[sys.argv.index("--") + 1:]
entrada, saida = args[0], args[1]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=entrada)
for o in [o for o in bpy.data.objects if o.type == "MESH" and o.parent is None]:
    bpy.data.objects.remove(o)
bpy.ops.export_scene.fbx(filepath=saida, add_leaf_bones=False, bake_anim=True, bake_anim_use_all_actions=True,
                         bake_anim_use_nla_strips=False, path_mode="COPY", embed_textures=True)
