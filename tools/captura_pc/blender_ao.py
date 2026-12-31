"""Roda DENTRO do Blender, sem janela (item 36e): assa a oclusão de ambiente da malha no UV dela.

Uso: blender -b --factory-startup -P blender_ao.py -- malha.obj saida.png lado

O Blender (GPL) é usado como programa de fora, sem copiar código: este script só chama a API dele (bpy).
"""
import sys

import bpy


def main():
    args = sys.argv[sys.argv.index("--") + 1:]
    obj_path, saida, lado = args[0], args[1], int(args[2])
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.wm.obj_import(filepath=obj_path, forward_axis="NEGATIVE_Z", up_axis="Y")
    ob = bpy.context.selected_objects[0]
    bpy.context.view_layer.objects.active = ob
    cena = bpy.context.scene
    cena.render.engine = "CYCLES"
    cena.cycles.device = "CPU"
    cena.cycles.samples = 64
    cena.render.bake.margin = 4
    img = bpy.data.images.new("ao", lado, lado)
    mat = bpy.data.materials.new("ao")
    mat.use_nodes = True
    no = mat.node_tree.nodes.new("ShaderNodeTexImage")
    no.image = img
    mat.node_tree.nodes.active = no
    ob.data.materials.clear()
    ob.data.materials.append(mat)
    bpy.ops.object.bake(type="AO")
    img.filepath_raw = saida
    img.file_format = "PNG"
    img.save()
    print("BLENDER_AO OK", saida)


main()
