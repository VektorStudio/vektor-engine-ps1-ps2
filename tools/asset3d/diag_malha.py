import bpy, bmesh, sys
a = sys.argv[sys.argv.index("--") + 1:]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=a[0])
o = [x for x in bpy.context.scene.objects if x.type == "MESH"][0]
bm = bmesh.new(); bm.from_mesh(o.data)
print("DIAG verts", len(bm.verts), "faces", len(bm.faces),
      "bordas_abertas", sum(1 for e in bm.edges if e.is_boundary),
      "nao_manifold", sum(1 for e in bm.edges if not e.is_manifold),
      "faces_area0", sum(1 for f in bm.faces if f.calc_area() < 1e-10))
