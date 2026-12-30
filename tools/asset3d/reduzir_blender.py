# blender -b --python reduzir_blender.py -- <crua.glb> <saida.glb> <triangulos>
# Limpa a malha crua do Hunyuan3D (fiapos soltos, vértices repetidos) e reduz no Blender
# (Decimate Collapse com simetria esquerda/direita), no lugar do DecimateMesh do ComfyUI,
# cujo modo bom (qem) quebra no ROCm.
import bpy, bmesh, sys

a = sys.argv[sys.argv.index("--") + 1:]
src, dst, alvo = a[0], a[1], int(a[2])
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=src)
obj = [o for o in bpy.context.scene.objects if o.type == "MESH"][0]
bpy.context.view_layer.objects.active = obj
obj.select_set(True)
for o in bpy.context.scene.objects:
    if o.type == "MESH" and o is not obj:
        o.select_set(True)
bpy.ops.object.join()


def tris(o):
    o.data.calc_loop_triangles()
    return len(o.data.loop_triangles)


print("CRUA", tris(obj))
bm = bmesh.new(); bm.from_mesh(obj.data)
bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
# ilhas soltas: fica só o que tiver pelo menos 2% das faces da maior (tira os fiapos de ruído)
bm.faces.ensure_lookup_table()
visto, ilhas = set(), []
for f in bm.faces:
    if f.index in visto:
        continue
    pilha, ilha = [f], []
    visto.add(f.index)
    while pilha:
        g = pilha.pop(); ilha.append(g)
        for e in g.edges:
            for h in e.link_faces:
                if h.index not in visto:
                    visto.add(h.index); pilha.append(h)
    ilhas.append(ilha)
maior = max(len(i) for i in ilhas)
lixo = [f for i in ilhas if len(i) < 0.02 * maior for f in i]
print("ILHAS", len(ilhas), "REMOVIDAS", sum(1 for i in ilhas if len(i) < 0.02 * maior))
bmesh.ops.delete(bm, geom=lixo, context="FACES")
bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context="VERTS")
bm.to_mesh(obj.data); bm.free()

# a malha do VoxelToMesh vem com milhares de arestas não-manifold (o Decimate não colapsa
# nelas e trava): refaz a superfície por voxels, fechada e manifold, antes de reduzir
r = obj.modifiers.new("refazer", "REMESH")
r.mode = "VOXEL"; r.voxel_size = 0.006; r.adaptivity = 0.0; r.use_smooth_shade = False
bpy.ops.object.modifier_apply(modifier=r.name)
print("REMESH", tris(obj))

# o Collapse com simetria para antes do alvo: repete os passes; se travar, sem simetria
for passo in range(12):
    t = tris(obj)
    if t <= alvo * 1.05:
        break
    m = obj.modifiers.new("reduzir", "DECIMATE"); m.decimate_type = "COLLAPSE"
    m.use_collapse_triangulate = True
    m.use_symmetry = passo < 8
    m.symmetry_axis = "X"
    m.ratio = max(alvo / t, 0.25)
    bpy.ops.object.modifier_apply(modifier=m.name)
    print("PASSO", passo, "simetria" if passo < 8 else "livre", t, "->", tris(obj))
bpy.ops.object.shade_flat()
print("REDUZIDA", tris(obj))
bpy.ops.export_scene.gltf(filepath=dst, export_format="GLB", use_selection=True,
                          export_texcoords=False, export_normals=False, export_materials="NONE")
