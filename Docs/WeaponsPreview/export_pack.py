import bpy, bmesh
from mathutils import Vector
OUT='/home/claude/wexport/'
TEX='/home/claude/wpack/textures/'
CFG={
 'AK47':dict(obj='ThirdPersonAK47',tex='Ak47.png',mag=[7],bolt=[23],
   sockets={'Grip_R':(22,-7,0.17),'Grip_L':(-11,-2.6,0.17),'Muzzle':(-39.4,0.7,0.17),'Sight':(-2,8.2,0.17),'MagWell':(3,-1.4,0.17)}),
 'M9':dict(obj='ThirdPersonM9',tex='M9.png',mag=[4],bolt=[],extra_mag=True,
   sockets={'Grip_R':(4.2,-3.6,0.0),'Muzzle':(-14.1,2.4,0.1),'Sight':(3.5,4.35,0.1),'MagWell':(2.5,-1,0.0)}),
 'M24':dict(obj='ThirdPersonM24',tex='M24.png',mag=[],bolt=[25,26,27],
   sockets={'Grip_R':(12,-6,0.19),'Grip_L':(-24,-4.5,0.19),'Muzzle':(-70.4,0.76,0.19),'Sight':(9,7.7,0.19),'MagWell':(4.4,-0.5,-1.2)}),
}
def loose_parts(o):
    bm=bmesh.new(); bm.from_mesh(o.data); bm.verts.ensure_lookup_table()
    seen=set(); comps=[]
    for v in bm.verts:
        if v.index in seen: continue
        st=[v]; c=[]
        while st:
            x=st.pop()
            if x.index in seen: continue
            seen.add(x.index); c.append(x.index)
            for e in x.link_edges: st.append(e.other_vert(x))
        comps.append(set(c))
    return comps
def sub_mesh(o, vidx, name):
    bm=bmesh.new(); bm.from_mesh(o.data)
    kill=[v for v in bm.verts if v.index not in vidx]
    bmesh.ops.delete(bm,geom=kill,context='VERTS')
    me=bpy.data.meshes.new(name); bm.to_mesh(me)
    for m in o.data.materials: me.materials.append(m)
    ob=bpy.data.objects.new(name,me); bpy.context.scene.collection.objects.link(ob)
    ob.matrix_world=o.matrix_world.copy(); return ob
for name,c in CFG.items():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath='/home/claude/wpack/source/Weapons Pack.fbx')
    src=bpy.data.objects[c['obj']]
    for o in list(bpy.data.objects):
        if o is not src: bpy.data.objects.remove(o)
    # material with texture
    mat=bpy.data.materials.new('Pack_'+name); mat.use_nodes=True
    t=mat.node_tree.nodes.new('ShaderNodeTexImage'); t.image=bpy.data.images.load(TEX+c['tex'])
    mat.node_tree.links.new(t.outputs['Color'],mat.node_tree.nodes['Principled BSDF'].inputs['Base Color'])
    src.data.materials.clear(); src.data.materials.append(mat)
    comps=loose_parts(src)
    magv=set().union(*[comps[i] for i in c['mag']]) if c['mag'] else set()
    boltv=set().union(*[comps[i] for i in c['bolt']]) if c['bolt'] else set()
    allv=set(range(len(src.data.vertices)))
    parts={'Body':allv-magv-boltv}
    if magv: parts['Mag']=magv
    if boltv: parts['Bolt']=boltv
    objs={k:sub_mesh(src,v,k) for k,v in parts.items()}
    M=src.matrix_world.copy()
    if c.get('extra_mag'):
        # inner magazine body hidden inside the grip, slanted like the grip
        bm=bmesh.new()
        pts=[(1.2,-1.0),(4.0,-1.0),(6.6,-9.0),(3.6,-9.0)]
        vs=[]
        for z in (-0.75,0.75):
            for x,y in pts: vs.append(bm.verts.new((x,y,z)))
        f=[(0,1,2,3),(7,6,5,4),(0,4,5,1),(1,5,6,2),(2,6,7,3),(3,7,4,0)]
        for q in f: bm.faces.new([vs[i] for i in q])
        me=objs['Mag'].data
        bm2=bmesh.new(); bm2.from_mesh(me); 
        for v in bm.verts: pass
        bm.to_mesh(bpy.data.meshes.new('tmp'))
        # merge into Mag mesh
        tmpme=bpy.data.meshes.new('inner'); bm.to_mesh(tmpme)
        inner=bpy.data.objects.new('inner',tmpme); bpy.context.scene.collection.objects.link(inner); inner.matrix_world=M
        inner.data.materials.append(mat)
        for x in bpy.context.selected_objects: x.select_set(False)
        objs['Mag'].select_set(True); inner.select_set(True); bpy.context.view_layer.objects.active=objs['Mag']; bpy.ops.object.join()
    bpy.data.objects.remove(src)
    root=bpy.data.objects.new(name,None); bpy.context.scene.collection.objects.link(root)
    for k,o in objs.items():
        # apply transform into mesh, then set origin to bbox center (so Mag/Bolt pivot is local)
        o.data.transform(o.matrix_world); o.matrix_world.identity()
        cs=[v.co for v in o.data.vertices]; ctr=sum(cs,Vector())/len(cs)
        o.data.transform(__import__('mathutils').Matrix.Translation(-ctr)); o.location=ctr
        o.parent=root
    for s,p in c['sockets'].items():
        e=bpy.data.objects.new('Socket_'+s,None); bpy.context.scene.collection.objects.link(e)
        e.location=M@Vector(p); e.parent=root
    bpy.ops.export_scene.fbx(filepath=OUT+name+'_Pack.fbx',use_selection=False,object_types={'MESH','EMPTY'},apply_scale_options='FBX_SCALE_UNITS',
        path_mode='STRIP',bake_space_transform=False,add_leaf_bones=False,mesh_smooth_type='FACE')
    print('exported',name,{k:len(o.data.vertices) for k,o in objs.items()})
