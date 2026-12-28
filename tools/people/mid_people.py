"""Middle-detail copies of the two residents (about 2100 triangles) with bone weights and region colours, for villagers near the camera.
blender --background --python mid_people.py -- <src dir> <triangles>"""
import bpy, sys, os
src, tris = sys.argv[sys.argv.index("--")+1], float(sys.argv[sys.argv.index("--")+2])
for sex in ("man","woman"):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=os.path.join(src, sex+".glb"))
    ob=[o for o in bpy.data.objects if o.type=="MESH" and len(o.data.polygons)>1000][0]
    for o in bpy.data.objects:
        if o.animation_data: o.animation_data_clear()
    for a in list(bpy.data.actions): bpy.data.actions.remove(a)
    bpy.context.view_layer.objects.active=ob; ob.select_set(True)
    bpy.ops.object.mode_set(mode="EDIT"); bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.mesh.remove_doubles(threshold=0.0002, use_sharp_edge_from_normals=False)
    bpy.ops.object.mode_set(mode="OBJECT")
    n=sum(len(p.vertices)-2 for p in ob.data.polygons)
    m=ob.modifiers.new("less","DECIMATE"); m.ratio=tris/n; m.use_collapse_triangulate=True
    while ob.modifiers[0]!=m: bpy.ops.object.modifier_move_up(modifier=m.name)
    bpy.ops.object.modifier_apply(modifier=m.name)
    print("MID",sex,n,"->",len(ob.data.polygons))
    bpy.ops.export_scene.gltf(filepath=os.path.join(src,sex+"_mid.glb"),export_format="GLB",export_animations=False,export_skins=True,export_vertex_color="ACTIVE",export_all_vertex_colors=True,export_yup=True)
