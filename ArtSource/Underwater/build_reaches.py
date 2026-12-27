"""Build additive coast and reef tiles. Keep the launch pool and original floor unchanged."""
from pathlib import Path
src = Path(__file__).with_name('build_underwater.py')
helpers, mark, _ = src.read_text(encoding='utf-8-sig').partition('tiles_x, tiles_y =')
if not mark: raise ValueError("Missing floor helpers")
exec(compile(helpers, str(src), 'exec'))
random.seed(918)
uniform=random.uniform
choose=random.choice
for name,h in {'Pine':'135C51','PineLight':'3A8961','Basalt':'32475B','Lichen':'608465',
               'Snow':'D3E8E8','Paint':'DF4944','Amber':'FFD277','Iron':'182A3B','Gold':'F39636',
               'Rose':'FA537B','Lilac':'9B7CE8','Mint':'33F8E9','Frond':'1DA088','Azure':'488CFF'}.items():
    m=bpy.data.materials.new(name)
    m.diffuse_color=lin(h)
    MATS[name]=m

# 2.0 x 2.2 km shelf. Preserve the original 5 m sample spacing along every seam.
for i in range(-2,8):
    for j in range(-2,9):
        if 0<=i<6 and 0<=j<9: continue
        grid_tile(i,j).name=f"OuterShelf_{i+2}_{j+2}"

def pine(b,x,y,z,h):
    b.cyl((x,y,z+h*.23),h*.037,h*.62,"Iron",seg=6)
    for j in range(4):
        b.cyl((x,y,z+h*(.43+.14*j)),h*(.24-.041*j),h*.43,
              'PineLight' if j==3 else 'Pine',seg=8,r2=0)

def beacon(b,x,y,z,h):
    for i in range(5):
        b.cyl((x,y,z+h*(i+.5)/5),h*(.163-.012*i),h*.2,"Paint" if i%2 else "Snow",seg=24,r2=h*(.151-.012*i))
    r=h*.157
    b.cyl((x,y,z+h),r,.7,"Iron",seg=24)
    b.cyl((x,y,z+h+1.8),r*.6,3,'Amber',seg=16)
    b.cyl((x,y,z+h+4),r*.8,1.7,"Paint",seg=16,r2=.19)
    b.seg((x,y,z+h+4),(x,y,z+h+7),.09,'Iron')
    for i in range(16):
        a=pi*i/8
        def p(a,f,d): return (x+cos(a)*r*f,y+sin(a)*r*f,z+h+d)
        b.seg(p(a,.96,.3),p(a,.96,1.42),.052,'Iron',6)
        b.seg(p(a,.96,1.42),p(a+pi/8,.96,1.42),.06,'Iron',6)
        if i%2==0:b.seg(p(a,.64,.3),p(a,.64,3.6),.11,'Iron',6)

for idx,(x,y,R,top) in enumerate([(-102,145,39,14),(157,98,52,24),(-208,-75,53,27),
        (88,-229,38,12),(-417,352,73,33),(410,496,58,24),(-743,126,89,46),
        (752,-393,106,54),(538,-683,64,32),(-495,-617,76,39),(-736,949,86,26),(711,884,80,36)]):
    b=B(); trees=B()
    base=H(x,y)-60
    # Rough sea stacks built from a continuous set of irregular contour rings.
    rings=[]
    N=36
    for k,(z,r) in enumerate([(base,1.46),(-14,1.14),(3,1),(7,.91),(top*.6+4,.77),(top,.52),(top+.4,.18)]):
        row=[]
        for i in range(N):
            a=i*2*pi/N
            rr=r*R*(1+.098*cos(3*a+idx)+.066*sin(7*a))
            row.append(b.bm.verts.new((x+cos(a)*rr,y+sin(a)*rr*.82,z+uniform(-1,1)*(.1 if k>=5 else 1))))
        if rings:
            for i in range(N):
                j=(i+1)%N
                f=b.bm.faces.new([rings[-1][i],rings[-1][j],row[j],row[i]])
                f.material_index=b.mi('Lichen' if k>=5 else 'Basalt' if k<=2 or i%3 else 'M_Uw_Rock')
        rings.append(row)
    b.bm.faces.new(rings[-1]).material_index=b.mi('Lichen')
    for i in range(47):
        a=uniform(0,2*pi);r=R*uniform(.78,1.18)
        boulder_mesh(b,(x+r*cos(a),y+r*.82*sin(a),uniform(2,7)),uniform(.05,.2)*R,i,'Basalt',.85,2)
    for i in range(int(R*1.65)):
        a=uniform(0,2*pi);r=R*uniform(.14,.49)
        if i%6==0 or (a>4 and idx%3==0):continue
        pine(trees,x+r*cos(a),y+r*.82*sin(a),top-1.8,uniform(5,16))
    if idx%3==0:beacon(b,x,y,top,22 if idx==0 else 30)
    else:
        for k in range(6):
            h=R*uniform(.19,.56)
            b.cyl((x+uniform(-.2,.2)*R,y+uniform(-.19,.19)*R,top+h*.33),R*.19,h,'Basalt',seg=7,r2=R*.08)
    b.finish(f'Cape_{idx}',flat=True)
    trees.finish(f'NC_Pines_{idx}',flat=True)

# Navigation beacons either side of the launch corridor.
for s in (-1,1):
    b=B()
    for k in range(4):
        x=s*(24+k*4);y=56+51*k
        b.cyl((x,y,5.27),1.42,1.46,"Paint" if s<0 else "Frond",seg=14,r2=.97)
        b.cyl((x,y,6.14),.95,.32,'Snow',seg=14)
        b.cyl((x,y,7.3),.145,2,'Iron',seg=8)
        b.sphere((x,y,8.43),.37,'Mint' if s>0 else 'Amber')
    b.finish('Buoys'+str(s))

def fan(b,p,a,h,mat,n):
    v=Vector((sin(a)*h,.15*h*cos(a*2),cos(a)*h))
    q=p+v
    b.seg(p,q,h*.115,mat,5,r2=h*.073)
    if n:
        for sign in (-1,1):
            fan(b,q,.71*a+sign*uniform(.35,.88),h*uniform(.58,.83),mat,n-1)
    else:b.sphere(q,h*.17,'Mint' if mat=='Azure' else 'Amber',5,3)

def patch(i,x,y,deep):
    b=B(); rock=B()
    for j in range(13):
        a=uniform(0,2*pi);r=uniform(0,18)
        xx=x+r*cos(a);yy=y+r*sin(a);z=H(xx,yy)-.65
        sz=uniform(1.6,4.1)
        boulder_mesh(rock,(xx,yy,z),sz,j,'M_Uw_RockDeep' if deep else 'M_Uw_RockMoss',.8,2)
        fan(b,Vector((xx,yy,z+sz*.58)),uniform(-.45,.45),uniform(1.22,2.7),
            choose(['Azure','Lilac']) if deep else choose(['Gold','Rose','Lilac']),3)
        for k in range(5):
            h=uniform(1.25,3.7)
            p=Vector((xx+uniform(-1,1)*sz,yy+uniform(-1,1)*sz,z))
            q=p+Vector((uniform(-.5,.5),uniform(-.5,.5),h))
            b.seg(p,q,.18,'Frond' if not deep else 'Azure',7,r2=.28)
            b.cyl(q,.295,.13,'Mint' if deep else 'Gold',seg=7)
            b.cyl(q+Vector((0,0,.069)),.192,.025,'Iron',seg=7)
        for k in range(4):
            p=Vector((xx+uniform(-1,1)*sz,yy+uniform(-1,1)*sz,z))
            h=uniform(3,8)
            for l in range(6):
                a=l*pi/3
                d=Vector((cos(a),sin(a),0));v=Vector((-sin(a),cos(a),0))*.19
                q=p+d*.68+Vector((0,0,h*.64))
                tip=p+d*1.63+Vector((1,0,h*uniform(.65,1.1)))
                b.quad(p-v*.4,p+v*.4,q+v,q-v,'Frond')
                b.quad(q-v,q+v,tip+v*.04,tip-v*.04,'Frond')
    rock.finish(f'Reef_{i}',flat=True)
    b.finish(f'NC_Garden_{i}',smooth_angle=49)

sites=[(-31,63),(32,73),(43,131),(73,177),(39,195),(-45,181),(105,38),(-123,25),(17,-190),(-131,-194),
       (-88,232),(141,211),(277,98),(-210,141),(197,355),(-133,422)]
sites += [(trench_centre(y)+13*(-1)**i,y) for i,y in enumerate((450,510,594,674,745,820,974,1180))]
for i,(x,y) in enumerate(sites):patch(i,x,y,H(x,y)<-125)

# Large basalt arches, dotted with luminous mineral seams.
for i,(x,y) in enumerate([(62,201),(-41,224),(265,310),(-320,485),(-735,-332),(740,242),
                          (-589,-692),(368,-725),(-788,690),(775,755),(trench_centre(825),825),(trench_centre(1120),1120)]):
    b=B();z=H(x,y);r=23 if i<2 else 37
    for j in range(21):
        a=j*pi/20
        p=(x+r*cos(a),y+2*cos(3*a),z+r*1.26*sin(a))
        boulder_mesh(b,p,uniform(.17,.28)*r,i*23+j,'Basalt',1,2)
        if j%2==0:
            b.sphere((p[0],p[1]-r*.175,p[2]),r*.028,'Mint',7,5)
    for s in (-1,1):
        b.cyl((x+s*r,y,z-13),r*.33,28,'Basalt',seg=8,r2=r*.21)
    b.finish(f'Gateway_{i}',flat=True)

for i in range(85):
    x=uniform(-940,940);y=uniform(-860,1230)
    if abs(x)<590 and y>-490:continue
    b=B()
    for j in range(26):
        a=uniform(0,2*pi);r=uniform(2,63)
        xx=x+r*cos(a);yy=y+r*sin(a);z=H(xx,yy)
        h=uniform(6,49)*(1-r/86);w=uniform(2,6)
        b.cyl((xx,yy,z+h*.4),w,h,'Basalt',seg=6,r2=w*.61)
        b.cyl((xx,yy,z+h*.9),w*.61,.38,'Mint' if j%4==0 else 'Azure',seg=6)
        b.cyl((xx,yy,z+h*.93),w*.61,h*.06,'Iron',seg=6,r2=w*.5)
    b.finish(f'Spires_{i}',flat=True)

# A reusable fish mesh oriented along the same axis as the launch channel.
b=B()
b.sphere((0,0,0),1,'Azure',12,7,(.115,.51,.21))
b.sphere((0,.05,-.063),1,'Snow',12,7,(.121,.39,.127))
for s in (-1,1):
    b.sphere((.088*s,.288,.035),.034,'Iron',8,5)
    b.seg((s*.111,-.19,0),(s*.09,.27,.028),.018,'Mint',6)
    b.seg((0,-.38,0),(0,-.7,s*.21),.084,'Gold',6,r2=0)
b.finish('NC_ShoalFish')
print("REEF",len(scene.objects),"objects",sum(len(p.vertices)-2 for o in scene.objects for p in o.data.polygons),"triangles")
bpy.ops.export_scene.fbx(filepath=os.path.join(OUT,"OuterReaches.fbx"),object_types={"MESH"},apply_unit_scale=True,
    apply_scale_options="FBX_SCALE_ALL",axis_forward="-Z",axis_up="Y",mesh_smooth_type="OFF",use_tspace=True,add_leaf_bones=False)
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(HERE,"OuterReaches.blend"))

