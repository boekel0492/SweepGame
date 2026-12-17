import bpy, bmesh, math, os, sys
from mathutils import Vector, Matrix, Euler
OUT='/home/claude/wprev'
JOBS=sys.argv[sys.argv.index('--')+1].split(',')
TEX='/home/claude/wpack/textures/'

def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath='/home/claude/wpack/source/Weapons Pack.fbx')
    for o in list(bpy.data.objects):
        if o.name!='ThirdPersonAK47': bpy.data.objects.remove(o)
    ak=bpy.data.objects['ThirdPersonAK47']
    return ak

def mat(name,col,rough=0.5,metal=0.0,emit=None,alpha=1.0):
    m=bpy.data.materials.new(name); m.use_nodes=True; b=m.node_tree.nodes['Principled BSDF']
    b.inputs['Base Color'].default_value=(*col,1); b.inputs['Roughness'].default_value=rough; b.inputs['Metallic'].default_value=metal
    if emit: b.inputs['Emission Color'].default_value=(*emit,1); b.inputs['Emission Strength'].default_value=2.2
    if alpha<1: b.inputs['Alpha'].default_value=alpha
    return m

def setup_tex(camo=None):
    for m in bpy.data.materials:
        if not m.use_nodes or m.name not in ('AK47','Ak47'): continue
        nt=m.node_tree; b=nt.nodes['Principled BSDF']
        t=nt.nodes.new('ShaderNodeTexImage'); t.image=bpy.data.images.load(TEX+'Ak47.png'); t.interpolation='Closest'
        b.inputs['Roughness'].default_value=0.55
        if 'Specular IOR Level' in b.inputs: b.inputs['Specular IOR Level'].default_value=0.4
        if not camo:
            nt.links.new(t.outputs['Color'], b.inputs['Base Color']); continue
        tc=nt.nodes.new('ShaderNodeTexCoord')
        mp=nt.nodes.new('ShaderNodeMapping'); mp.inputs['Scale'].default_value=(camo['scale'],)*3
        nt.links.new(tc.outputs['Object'], mp.inputs['Vector'])
        if camo['kind']=='digital':
            snap=nt.nodes.new('ShaderNodeVectorMath'); snap.operation='SNAP'; snap.inputs[1].default_value=(0.09,0.09,0.09)
            nt.links.new(mp.outputs['Vector'], snap.inputs[0]); src=snap.outputs['Vector']
        else: src=mp.outputs['Vector']
        nz=nt.nodes.new('ShaderNodeTexNoise'); nz.inputs['Scale'].default_value=camo['noise']; nz.inputs['Detail'].default_value=camo.get('detail',2)
        nz.inputs['Roughness'].default_value=0.55
        nt.links.new(src, nz.inputs['Vector'])
        cr=nt.nodes.new('ShaderNodeValToRGB'); r=cr.color_ramp; r.interpolation='CONSTANT'
        stops=camo['stops']
        stops=[(p_,tuple(c*0.5 for c in col)) for p_,col in stops] if camo['kind']!='blob' or camo.get('dark',True) else stops
        r.elements[0].position=0; r.elements[0].color=(*stops[0][1],1)
        r.elements[1].position=stops[1][0]; r.elements[1].color=(*stops[1][1],1)
        for p,c in stops[2:]:
            e=r.elements.new(p); e.color=(*c,1)
        nt.links.new(nz.outputs['Fac'], cr.inputs['Fac'])
        # keep painted shading: camo * (0.55 + lum*3)
        bw=nt.nodes.new('ShaderNodeRGBToBW'); nt.links.new(t.outputs['Color'], bw.inputs[0])
        mth=nt.nodes.new('ShaderNodeMath'); mth.operation='MULTIPLY_ADD'; mth.inputs[1].default_value=1.5; mth.inputs[2].default_value=0.3
        nt.links.new(bw.outputs[0], mth.inputs[0])
        mul=nt.nodes.new('ShaderNodeMix'); mul.data_type='RGBA'; mul.blend_type='MULTIPLY'; mul.inputs['Factor'].default_value=1
        nt.links.new(cr.outputs['Color'], mul.inputs['A']); nt.links.new(mth.outputs[0], mul.inputs['B'])
        nt.links.new(mul.outputs['Result'], b.inputs['Base Color'])

def split(ak):
    bpy.context.view_layer.objects.active=ak; ak.select_set(True)
    bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.mesh.separate(type='LOOSE'); bpy.ops.object.mode_set(mode='OBJECT')
    parts=[o for o in bpy.data.objects if o.type=='MESH']
    def bb(o):
        xs=[v[0] for v in o.bound_box]; ys=[v[1] for v in o.bound_box]; zs=[v[2] for v in o.bound_box]
        return min(xs),max(xs),min(ys),max(ys),min(zs),max(zs)
    mag=[o for o in parts if bb(o)[2]<-20 and bb(o)[3]<0][0]
    handle=[o for o in parts if bb(o)[4]<-4][0]
    return parts, mag, handle

ROOT=None
def child(o):
    o.parent=ROOT; return o
ADDED=[]
def link(me,name,m):
    o=bpy.data.objects.new(name,me); bpy.context.scene.collection.objects.link(o); o.data.materials.append(m); ADDED.append(o); return child(o)
def finish():
    for o in ADDED:
        if o.name.startswith(('las_beam','hR','hL')): continue
        md=o.modifiers.new('bev','BEVEL'); md.width=0.18; md.segments=2; md.limit_method='ANGLE'; md.harden_normals=False
        for pl in o.data.polygons: pl.use_smooth=True
        sm=o.modifiers.new('sm','SMOOTH_BY_ANGLE') if hasattr(bpy.types,'NodesModifier') and False else None
    for o in ADDED:
        if o.name.startswith(('las_beam','hR','hL')): continue
        bpy.context.view_layer.objects.active=o
        for x in bpy.context.selected_objects: x.select_set(False)
        o.select_set(True)
        try: bpy.ops.object.shade_smooth_by_angle(angle=math.radians(35))
        except Exception as e: print('ssba',e)
def box(name,m,x0,x1,y0,y1,z0,z1):
    bm=bmesh.new(); bmesh.ops.create_cube(bm,size=1)
    for v in bm.verts: v.co=Vector(((x0+x1)/2+v.co.x*(x1-x0),(y0+y1)/2+v.co.y*(y1-y0),(z0+z1)/2+v.co.z*(z1-z0)))
    me=bpy.data.meshes.new(name); bm.to_mesh(me); return link(me,name,m)
def cyl(name,m,x0,x1,y,z,r,seg=16,r2=None):
    bm=bmesh.new(); bmesh.ops.create_cone(bm,cap_ends=True,segments=seg,radius1=r,radius2=r2 or r,depth=abs(x1-x0))
    bmesh.ops.rotate(bm,verts=bm.verts,cent=(0,0,0),matrix=Matrix.Rotation(math.radians(90),3,'Y'))
    bmesh.ops.translate(bm,verts=bm.verts,vec=Vector(((x0+x1)/2,y,z)))
    me=bpy.data.meshes.new(name); bm.to_mesh(me); return link(me,name,m)
def vcyl(name,m,x,y0,y1,z,r,seg=12):
    bm=bmesh.new(); bmesh.ops.create_cone(bm,cap_ends=True,segments=seg,radius1=r,radius2=r,depth=abs(y1-y0))
    bmesh.ops.rotate(bm,verts=bm.verts,cent=(0,0,0),matrix=Matrix.Rotation(math.radians(90),3,'X'))
    bmesh.ops.translate(bm,verts=bm.verts,vec=Vector((x,(y0+y1)/2,z)))
    me=bpy.data.meshes.new(name); bm.to_mesh(me); return link(me,name,m)
def sphere(name,m,c,r):
    bm=bmesh.new(); bmesh.ops.create_uvsphere(bm,u_segments=16,v_segments=10,radius=r)
    bmesh.ops.translate(bm,verts=bm.verts,vec=Vector(c))
    me=bpy.data.meshes.new(name); bm.to_mesh(me); return link(me,name,m)

M={}
def mats():
    M['poly']=mat('poly',(0.018,0.019,0.021),0.5,0.25)
    M['metal']=mat('metal',(0.06,0.062,0.065),0.35,0.8)
    M['tan']=mat('tan',(0.32,0.24,0.14),0.65)
    M['lensR']=mat('lensR',(0.02,0.04,0.06),0.05,0,emit=(1,0.1,0.05))
    M['lens']=mat('lens',(0.05,0.12,0.2),0.05,0.3)
    M['laser']=mat('laser',(0.3,0,0),0.3,0,emit=(1,0,0))
    M['beam']=mat('beam',(1,0,0),0.3,0,emit=(1,0.05,0.02))
    M['light']=mat('light',(0.9,0.9,0.8),0.2,0,emit=(1,0.95,0.8))
    M['tape']=mat('tape',(0.08,0.08,0.075),0.9)
    M['hR']=mat('hR',(1,0.42,0),0.4,0,emit=(1,0.42,0)); M['hL']=mat('hL',(0.1,0.6,1),0.4,0,emit=(0.1,0.6,1))

# ---------- attachments (AK local units, cm; muzzle -x, stock +x, up +y) ----------
MZ=(-39.38,0.7,0.17)
def rail_top(): return box('rail',M['metal'],0,13,6.2,7.3,-1.1,1.4)
def red_dot():
    rail_top(); box('rd_base',M['poly'],2.5,9,7.3,8.4,-1.3,1.6); box('rd_neck',M['poly'],4,7.5,8.4,9.2,-0.8,1.1)
    cyl('rd_tube',M['poly'],3,8.5,10.6,0.15,2.0,24); cyl('rd_hood',M['poly'],2.2,3.4,10.6,0.15,2.2,24,r2=2.0); cyl('rd_lens',M['lensR'],2.1,2.4,10.6,0.15,1.75,24)
    cyl('rd_knob',M['metal'],5,6.5,10.6,2.3,0.7,12); vcyl('rd_knob2',M['metal'],5.75,12.4,13.2,0.15,0.7)
def holo():
    rail_top(); box('h_base',M['poly'],2,10,7.3,8.6,-1.6,1.9)
    box('h_hood',M['poly'],2,10,8.6,12.6,-1.6,-1.1); box('h_hood2',M['poly'],2,10,8.6,12.6,1.4,1.9); box('h_top',M['poly'],2,10,12.1,12.6,-1.6,1.9)
    box('h_glass',M['lensR'],3,3.3,8.6,12.1,-1.1,1.4)
def scope(mag):
    rail_top(); L=24 if mag==4 else 32; R=1.7 if mag==4 else 1.9
    x0=-6 if mag==4 else -12
    box('s_ring1',M['metal'],1,2.5,7.3,10.5,-1.3,1.6); box('s_ring2',M['metal'],9,10.5,7.3,10.5,-1.3,1.6)
    cyl('s_tube',M['poly'],x0+5,x0+L-5,11.2,0.15,R)
    cyl('s_obj',M['poly'],x0,x0+6,11.2,0.15,R*1.6 if mag==8 else R*1.35,r2=R)
    cyl('s_eye',M['poly'],x0+L-6,x0+L,11.2,0.15,R,r2=R*1.3)
    cyl('s_lens',M['lens'],x0-0.2,x0+0.1,11.2,0.15,(R*1.6 if mag==8 else R*1.35)*0.85)
    box('s_turret',M['poly'],x0+L/2-1.5,x0+L/2+1.5,11.2,14.2,-0.9,1.2)
def suppressor():
    cyl('sup',M['poly'],MZ[0]-17,MZ[0]+0.2,MZ[1],MZ[2],2.0,24); cyl('sup_cap',M['metal'],MZ[0]-17.4,MZ[0]-16.6,MZ[1],MZ[2],1.75,24)
    cyl('sup_mount',M['metal'],MZ[0]-0.8,MZ[0]+2.2,MZ[1],MZ[2],2.1,24,r2=1.4)
    for i in range(4): cyl(f'sup_ring{i}',M['metal'],MZ[0]-14+i*3.2,MZ[0]-13.4+i*3.2,MZ[1],MZ[2],2.08,24)
def brake():
    cyl('brk',M['metal'],MZ[0]-5.5,MZ[0]+0.2,MZ[1],MZ[2],1.45,12)
    for i in range(3): box(f'port{i}',M['poly'],MZ[0]-4.6+i*1.5,MZ[0]-3.9+i*1.5,MZ[1]+0.6,MZ[1]+1.55,-1.6,1.9)
def rail_bottom(): return box('rail_b',M['metal'],-17,-6,-4.4,-3.3,-1.0,1.3)
def vgrip(): rail_bottom(); vcyl('vg',M['poly'],-13.5,-13,-4.4,0.17,1.6)
def agrip():
    rail_bottom(); o=box('ag',M['poly'],-16,-8,-6.6,-4.4,-1.0,1.3)
def laser():
    box('las',M['poly'],-16,-10,-2.8,-0.2,1.9,4.3); cyl('las_dot',M['laser'],-16.2,-15.9,-1.5,3.1,0.6)
    cyl('las_beam',M['beam'],-160,-16.2,-1.5,3.1,0.08,6)
def flashlight():
    cyl('fl',M['poly'],-15,-7,-1.5,3.4,1.2); cyl('fl_head',M['poly'],-17.4,-15,-1.5,3.4,1.6,16,r2=1.2); cyl('fl_lens',M['light'],-17.6,-17.3,-1.5,3.4,1.4)
    box('fl_mount',M['metal'],-12,-9,-2.5,-0.5,1.2,2.4)

def big_mag(mag):
    mag.scale=(1,1,1)
    # stretch downward: scale y around top (y=-1.4)
    me=mag.data
    for v in me.vertices:
        if v.co.y<-1.4: v.co.y=-1.4+(v.co.y+1.4)*1.38
def dual_mag(mag):
    bm=bmesh.new(); bm.from_mesh(mag.data)
    g=bmesh.ops.duplicate(bm,geom=bm.verts[:]+bm.edges[:]+bm.faces[:])
    for v in [x for x in g['geom'] if isinstance(x,bmesh.types.BMVert)]: v.co.z+=3.3; v.co.y-=1.6
    bm.to_mesh(mag.data); mag.data.update(); print('dualmag verts',len(mag.data.vertices),mag.name)
    box('tape1',M['tape'],-1.5,5,-12.5,-10,-1.6,4.9); box('tape2',M['tape'],1,7.5,-20.5,-18,-1.6,4.9)

# ---------- render ----------
def render(name, view='side', res=(1100,520), extra=None):
    finish(); ADDED.clear()
    sc=bpy.context.scene
    sc.render.engine='CYCLES'; sc.cycles.samples=28; sc.cycles.use_denoising=True
    sc.render.resolution_x,sc.render.resolution_y=res; sc.render.film_transparent=True
    sc.view_settings.view_transform='AgX'; sc.view_settings.look='AgX - Medium High Contrast'
    if not sc.world:
        w=bpy.data.worlds.new('W'); sc.world=w; w.use_nodes=True
        w.node_tree.nodes['Background'].inputs[0].default_value=(0.5,0.5,0.52,1); w.node_tree.nodes['Background'].inputs[1].default_value=0.55
    bpy.context.view_layer.update()
    objs=[o for o in sc.objects if o.type=='MESH' and not o.hide_render and not o.name.startswith('las_beam')]
    pts=[o.matrix_world@Vector(c) for o in objs for c in o.bound_box]
    ctr=Vector([(max(p[i] for p in pts)+min(p[i] for p in pts))/2 for i in range(3)]); size=max(max(p[i] for p in pts)-min(p[i] for p in pts) for i in range(3))
    up=Vector((0,0,1))
    side=ROOT.matrix_world.to_3x3()@Vector((0,0,1)); side.z=0; side.normalize()  # gun local +z -> world
    if view=='side': d=(side*1.0+up*0.12).normalized()
    else: d=(side*0.85+up*0.35+side.cross(up)*0.45).normalized()
    cd=bpy.data.cameras.get('c') or bpy.data.cameras.new('c'); cd.type='ORTHO'
    cam=bpy.data.objects.get('c') or bpy.data.objects.new('c',cd)
    if cam.name not in sc.collection.objects: sc.collection.objects.link(cam)
    sc.camera=cam; cam.location=ctr+d*size*4
    fwd=(ctr-cam.location).normalized(); right=fwd.cross(up).normalized(); upv=right.cross(fwd)
    cam.rotation_euler=Matrix((right,upv,-fwd)).transposed().to_euler(); bpy.context.view_layer.update()
    inv=cam.matrix_world.inverted(); cp=[inv@p for p in pts]
    wv=max(p.x for p in cp)-min(p.x for p in cp); hv=max(p.y for p in cp)-min(p.y for p in cp)
    cd.ortho_scale=max(wv*1.06, hv*1.06*res[0]/res[1])
    for o in [o for o in sc.objects if o.type=='LIGHT']: bpy.data.objects.remove(o)
    def L(n,loc,e,s,c=(1,1,1)):
        ld=bpy.data.lights.new(n,'AREA'); ld.energy=e*size*size; ld.size=s*size; ld.color=c
        o=bpy.data.objects.new(n,ld); sc.collection.objects.link(o); o.location=ctr+loc*size*3
        o.rotation_euler=(ctr-o.location).to_track_quat('-Z','Y').to_euler()
    L('key',right*-0.6+upv*1.2+(-fwd)*1.0,600,2.5,(1,.96,.9)); L('fill',right*1.2+(-fwd)*0.8,180,3,(.85,.9,1)); L('rim',-right*0.3+upv*0.8+fwd*1.4,500,2,(1,.85,.7))
    sc.render.filepath=f'{OUT}/{name}.png'; bpy.ops.render.render(write_still=True); print('rendered',name,flush=True)

CAMOS={
 'woodland':dict(kind='blob',scale=0.06,noise=3.2,stops=[(0,(0.06,0.07,0.04)),(0.42,(0.17,0.2,0.08)),(0.55,(0.28,0.22,0.12)),(0.66,(0.1,0.13,0.06))]),
 'desert':dict(kind='blob',scale=0.06,noise=2.6,stops=[(0,(0.42,0.33,0.2)),(0.45,(0.55,0.45,0.3)),(0.6,(0.3,0.22,0.13))]),
 'urban':dict(kind='digital',scale=0.05,noise=2.8,detail=3,stops=[(0,(0.08,0.08,0.09)),(0.45,(0.22,0.23,0.25)),(0.58,(0.45,0.46,0.48))]),
 'sweep':dict(dark=False,kind='blob',scale=0.05,noise=3.6,detail=1,stops=[(0,(0.03,0.03,0.03)),(0.5,(1.0,0.2,0.0)),(0.6,(0.03,0.03,0.03))]),
}

for job in JOBS:
    camo=CAMOS.get(job.split(':')[1]) if job.startswith('camo:') else None
    ak=reset(); setup_tex(camo); mats()
    ROOT=ak; parts,mag,handle=split(ak)
    for p in parts:
        if p is not ak: p.parent=None  # separated parts share transform already
    # re-parent everything under an empty at ak transform for child() usage
    emp=bpy.data.objects.new('gun',None); bpy.context.scene.collection.objects.link(emp); emp.matrix_world=ak.matrix_world.copy()
    for p in parts: mw=p.matrix_world.copy(); p.parent=emp; p.matrix_world=mw
    ROOT=emp
    if job=='base': render('ak_base')
    elif job=='hands':
        sphere('hR',M['hR'],(22.5,-9,0.17),2.2); sphere('hL',M['hL'],(-11,-3.2,0.17),2.2); render('ak_hands')
    elif job.startswith('reload'):
        f=int(job[-1])
        if f==1:  # mag uit
            mag.matrix_world=emp.matrix_world@Matrix.Translation((4,-12,1))@Matrix.Rotation(math.radians(-18),4,'Z')@(emp.matrix_world.inverted()@mag.matrix_world)
            sphere('hL',M['hL'],(5,-30,0.17),2.2); sphere('hR',M['hR'],(22.5,-9,0.17),2.2)
        elif f==2:  # nieuw mag erin
            mag.matrix_world=emp.matrix_world@Matrix.Translation((1.5,-4,0))@Matrix.Rotation(math.radians(-8),4,'Z')@(emp.matrix_world.inverted()@mag.matrix_world)
            sphere('hL',M['hL'],(4,-27,0.17),2.2); sphere('hR',M['hR'],(22.5,-9,0.17),2.2)
        else:  # grendel
            handle.matrix_world=emp.matrix_world@Matrix.Translation((9,0,0))@(emp.matrix_world.inverted()@handle.matrix_world)
            sphere('hL',M['hL'],(9.5,2.6,-4.6),2.2); sphere('hR',M['hR'],(22.5,-9,0.17),2.2)
        render(f'ak_reload{f}')
    elif job=='kit1': red_dot(); suppressor(); vgrip(); big_mag(mag); render('ak_kit1')
    elif job=='kit2': scope(4); brake(); laser(); dual_mag(mag); render('ak_kit2',view='q')
    elif job=='kit3': holo(); flashlight(); agrip(); render('ak_kit3')
    elif job=='kit4': scope(8); suppressor(); vgrip(); render('ak_kit4')
    elif camo: render('ak_camo_'+job.split(':')[1], res=(700,340))
    elif job.startswith('icon_'):
        what=job[5:]
        keep=set()
        if what=='extmag': big_mag(mag); keep={mag}
        elif what=='dualmag': dual_mag(mag); keep={mag}
        else:
            {'reddot':red_dot,'holo':holo,'scope4':lambda:scope(4),'scope8':lambda:scope(8),'suppressor':suppressor,'brake':brake,
             'vgrip':vgrip,'agrip':agrip,'laser':laser,'flashlight':flashlight}[what]()
        if keep:
            for p in parts:
                xs=[v[0] for v in p.bound_box]; ys=[v[1] for v in p.bound_box]
                if max(ys)<0.5 and min(xs)>-6 and max(xs)<12 and min(ys)<-3: keep.add(p)
            print('keep',[ (p.name,len(p.data.vertices)) for p in keep])
        for p in parts:
            if p not in keep: p.hide_render=True
        for o in bpy.data.objects:
            if o.name.startswith('rail') and not o.name.startswith('rail_b') and what not in ('reddot','holo','scope4','scope8'): o.hide_render=True
            if o.name.startswith('las_beam'): o.hide_render=True
        render('icon_'+what, view='side' if what in ('extmag','dualmag') else 'q', res=(384,384))

# ---- icon jobs (appended) ----
