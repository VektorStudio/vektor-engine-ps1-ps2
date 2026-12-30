# Gera um esqueleto animado no Blender (nomes do Blender, Z para cima, a frente em -Y, 24 qps) e exporta .bvh, .fbx e .glb.
# Os quadros vão de 0 a 24: o glTF do Blender põe o quadro N no tempo N/24 s (começando no 1, o .glb sairia 1/24 s atrasado).
# Rodar: blender -b --factory-startup --python gera_retarget_blender.py -- <pasta de saída>
import bpy, sys, math
from mathutils import Vector
saida = sys.argv[sys.argv.index('--') + 1]
bpy.ops.wm.read_factory_settings(use_empty=True)
sc = bpy.context.scene
sc.render.fps = 24
sc.frame_start, sc.frame_end = 0, 24
arm = bpy.data.armatures.new('Armature')
ob = bpy.data.objects.new('Armature', arm)
sc.collection.objects.link(ob)
bpy.context.view_layer.objects.active = ob
bpy.ops.object.mode_set(mode='EDIT')
ossos = {}
def osso(nome, cab, cauda, pai=None):
    b = arm.edit_bones.new(nome); b.head = Vector(cab); b.tail = Vector(cauda)
    if pai: b.parent = ossos[pai]; b.use_connect = False
    ossos[nome] = b
osso('hips', (0, 0, 0.95), (0, 0, 1.05))
osso('spine', (0, 0, 1.05), (0, 0, 1.25), 'hips')
osso('spine.001', (0, 0, 1.25), (0, 0, 1.45), 'spine')
osso('neck', (0, 0, 1.45), (0, 0, 1.55), 'spine.001')
osso('head', (0, 0, 1.55), (0, 0, 1.75), 'neck')
for lado, s in (('L', 1), ('R', -1)):
    osso('shoulder.' + lado, (0.05 * s, 0, 1.42), (0.17 * s, 0, 1.42), 'spine.001')
    osso('upper_arm.' + lado, (0.17 * s, 0, 1.42), (0.45 * s, 0, 1.42), 'shoulder.' + lado)
    osso('forearm.' + lado, (0.45 * s, 0, 1.42), (0.70 * s, 0, 1.42), 'upper_arm.' + lado)
    osso('hand.' + lado, (0.70 * s, 0, 1.42), (0.80 * s, 0, 1.42), 'forearm.' + lado)
    osso('thigh.' + lado, (0.10 * s, 0, 0.95), (0.10 * s, 0, 0.52), 'hips')
    osso('shin.' + lado, (0.10 * s, 0, 0.52), (0.10 * s, 0, 0.09), 'thigh.' + lado)
    osso('foot.' + lado, (0.10 * s, 0, 0.09), (0.10 * s, -0.15, 0.02), 'shin.' + lado)
bpy.ops.object.mode_set(mode='OBJECT')
# uma malha de caixas, uma por osso, com peso 1 nele (o .fbx e o .glb levam o skin)
import bmesh
me = bpy.data.meshes.new('Corpo'); mo = bpy.data.objects.new('Corpo', me); sc.collection.objects.link(mo)
bm = bmesh.new(); grupos = []
for b in arm.bones:
    c = (b.head_local + b.tail_local) / 2; d = (b.tail_local - b.head_local)
    r = bmesh.ops.create_cube(bm, size=1.0)
    for v in r['verts']:
        v.co = Vector((v.co.x * max(abs(d.x), 0.06), v.co.y * max(abs(d.y), 0.06), v.co.z * max(abs(d.z), 0.06))) + c
    grupos.append((b.name, [v.index for v in r['verts']]))
    bm.verts.index_update()
bm.to_mesh(me); bm.free()
idx = 0
for nome, _ in grupos:
    vg = mo.vertex_groups.new(name=nome); vg.add(list(range(idx, idx + 8)), 1.0, 'REPLACE'); idx += 8
mo.parent = ob; md = mo.modifiers.new('Armature', 'ARMATURE'); md.object = ob
# a animação: o quadril anda para a frente (-Y) e desce, os braços descem e balançam, as pernas e o antebraço dobram
ob.animation_data_create(); act = bpy.data.actions.new('andar_blender'); ob.animation_data.action = act
pb = ob.pose.bones
for p in pb: p.rotation_mode = 'XYZ'
for f in range(0, 25):
    t = f / 24.0; fase = 2 * math.pi * t
    pb['hips'].location = (0, 0.02 * math.sin(2 * fase), 0.4 * t)  # local do osso: Y é o comprimento (para cima), Z é a frente (-Y do mundo)
    pb['hips'].rotation_euler = (0, 0.15 * math.sin(fase), 0)
    pb['spine.001'].rotation_euler = (0.1 * math.sin(fase), 0, 0)
    for lado, s in (('L', 1), ('R', -1)):
        pb['upper_arm.' + lado].rotation_euler = (0.4 * math.sin(fase) * s, 0, -1.2 * s)
        pb['forearm.' + lado].rotation_euler = (0, 0, -0.5 * s * (1 + math.sin(fase)) / 2)
        pb['thigh.' + lado].rotation_euler = (0.5 * math.sin(fase) * s, 0, 0)
        pb['shin.' + lado].rotation_euler = (0.6 * max(0, math.sin(fase + 1) * s), 0, 0)
    for p in pb:
        p.keyframe_insert('rotation_euler', frame=f)
        p.keyframe_insert('location', frame=f)
sc.frame_set(0)
bpy.ops.object.select_all(action='DESELECT')
ob.select_set(True)
bpy.context.view_layer.objects.active = ob
bpy.ops.export_anim.bvh(filepath=saida + '/andar_blender.bvh', frame_start=0, frame_end=24, rotate_mode='ZXY', root_transform_only=False)
mo.select_set(True)
bpy.ops.export_scene.fbx(filepath=saida + '/andar_blender.fbx', use_selection=True, object_types={'ARMATURE', 'MESH'}, add_leaf_bones=False, bake_anim=True, bake_anim_use_all_actions=False, bake_anim_use_nla_strips=False)
bpy.ops.export_scene.gltf(filepath=saida + '/andar_blender.glb', export_format='GLB', use_selection=True, export_animations=True)
print('RETARGET_BLENDER_OK')
