"""Blender background generator for the two deep-sea titans. Units are metres."""
from pathlib import Path
source = Path(__file__).with_name("build_monsters.py")
# Load the project's mesh helpers without running its original roster export.
library, marker, _ = source.read_text(encoding="utf-8-sig").partition('C = Creature("Slatefin"')
if not marker: raise RuntimeError("Missing creature library boundary")
exec(compile(library, str(source), "exec"))
out = Path(OUT) / "Titans"
out.mkdir(exist_ok=True)
ink, shell, steel, edge, ivory, black, light, glow = ("M_Mon_"+s for s in
    ("SlateDark","Slate","Ghost","Jelly","Teeth","Black","GlowCyan","GlowEye"))
for key,h in zip((ink,shell,steel,edge,ivory,black),("16273C","304B67","567697","84B9D4","D6EAF3","060C19")):
    MATS[key].node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = tuple((int(h[i:i+2],16)/255)**2.2 for i in (0,2,4))+(1,)

def blade(b,pts,w,mat,up=(0,1,0),depth=.23):
    b.tube(pts,[(r,r*depth) for r in w],mat,10,up=up,sq=.78)
def fang(b,p,L,r,s):
    x,y,z=p
    b.tube([(x-s*.09,y-.12,z+.15),p,(x+s*.08,y+.12,z-L*.28),
            (x-s*.09,y+.08,z-L*.69),(x-s*.31,y-.23,z-L)],
           [r*.85,r,r*.69,r*.3,0],ivory,10,up=(0,1,0))
def finish(c,offset):
    c.finish()
    for o in scene.objects:
        if o.get("creature")==c.name: o.location.x+=offset

# Rimejaw. Raised rostrum, overlapping scutes and a separate mandible.
c=Creature("Rimejaw",2,45)
b=c.part("Carapace",anim="body")
b.tube([(0,-6,0),(0,-3,0),(0,1,0),(0,5,.1),(0,8,.32),(0,10,.9),
        (0,12,1.64),(0,15,2.05),(0,17,2.23),(0,18,2.25)],
       [(2.45,2.7),(3.15,3.5),(4,4.18),(4.7,4.55),(4.85,4.38),(4.8,3.68),(4.66,2.83),(4.3,2.12),(3.6,1.45),(2.67,.71)],ink,32,sq=.84)
jaw=c.part("Mandible","Carapace",(0,8,-1.8),"jaw")
jaw.tube([(0,7,-2.2),(0,10,-2.86),(0,13,-2.9),(0,15,-2.48),(0,16.6,-1.95)],
         [(3.7,1.56),(4.38,1.57),(4.02,1.16),(3.3,.92),(2.2,.51)],shell,24)
jaw.tube([(0,9,-1.52),(0,12,-1.95),(0,15,-1.81),(0,16.44,-1.55)],
         [(3.76,.37),(3.72,.45),(2.86,.44),(2,.1)],black,20)
for s in (-1,1):
    for i in range(14):
        y=10+i*.549
        x=s*(4.36-.039*(y-11)**2)
        fang(b,(x,y,-1.66+.41*(y-10)),(.9+random.random()*.36)*(2.7 if i%3 else 4.26),.31,s)
        jaw.cone((x*.83,y-.5,-2.16),(s*.08,-.25,1),.8+.6*random.random(),.19,ivory,9)
    for i in range(7):
        x=s*(i+.5)*.395
        fang(b,(x,17.84-.035*x*x,1.88-.038*x*x),3.6+1.84*sin(i*1.32)**2,.245,s)
    b.sphere((s*4.51,13,2.05),1,black,24,14,(.42,1.15,.5))
    b.sphere((s*4.87,13.35,2.02),.234,glow,18,12,(.68,1.4,.82))
    blade(b,[(s*3.3,16.8,2.7),(s*4.57,14.1,2.5),(s*4.91,12.8,2.57),(s*5.08,10,3.34)],
          [.43,.64,.55,0],steel,(1,0,0),.6)
    for k in range(5):
        y=9.8-k*.71
        blade(b,[(s*4.2,y,2.73),(s*4.89,y-.2,.87),(s*4.79,y-.1,-.83),(s*4.1,y+.71,-2.4)],
              [.08,.36,.24,0],shell,(1,0,0),.69)
    for row in range(5):
        for i in range(11):
            y=10.5-1.46*i-.66*(row%2)
            a=.13+row*.294
            R=4.86-max(0,6-y)*.185
            x=s*R*cos(a)
            z=R*sin(a)
            blade(b,[(x*.91,y+.93,z*.92),(x,y,z),(x*.99,y-.94,z*.99),(x*1.03,y-2.36,z*1.01)],
                  [.38,.96,.81,0],(shell,steel,shell)[(i+row)%3],(s*cos(a),0,sin(a)),.28)
    for row in (0,1):
        for i in range(12):
            y=6-i*.97
            def seam(y,z):
                # Evaluate the hull cross section under the photophores.
                profile=[(-6,2.45,2.7),(-3,3.15,3.5),(1,4,4.18),(5,4.7,4.55),(8,4.85,4.38)]
                for (a,w,h),(d,w1,h1) in zip(profile,profile[1:]):
                    if a<=y<=d:
                        t=(y-a)/(d-a)
                        x=(w+t*(w1-w))*(1-abs((z-.1)/(h+t*(h1-h)))**2.38)**.42
                        return (s*(x+.026),y,z)
            z=-.41-row*1.22+.085*sin(i*1.8)
            b.tube([seam(y,z),seam(y-.3,z+.07),seam(y-.66,z-.025),seam(y-.97,z-.04)],
                   [.03,.091,.045,.015],light,7)
            if i%2:
                b.tube([seam(y-.3,z),seam(y-.48,z+.35),seam(y-.69,z+.64)],[.09,.054,0],light,6)
            for j in range(3):
                yy=y-.28*j
                zz=z-.45-.05*j
                b.sphere(seam(yy,zz),.075-j*.016,edge,8,5)
    for k in range(7):
        y=10.4-k*.75
        blade(b,[(s*4.34,y,-1.25),(s*4.4,y-.55,-2.03),(s*3.65,y-1.36,-3.26),(s*1.21,y-2.8,-4.24)],
              [.25,.46,.49,0],shell,(s,0,-1),.43)
    f=c.part("Wing"+str(s),"Carapace",(s*3.3,7,-1.84),"fin",side=s)
    for i in range(4):
        blade(f,[(s*3.2,8-i*.9,-1.5),(s*6.3,5.1-i*.99,-2.8),(s*(9.5-i*.72),1-i,-4.1),
                 (s*(12.2-i*1.55),-5.6-i*.41,-5.3),(s*(13.8-i*2.2),-11+i*.6,-5.55)],
              [1.54,1.69,1.25,.81,0],(edge,steel,shell,ink)[i],(0,0,1))
for i in range(5):
    y=18.34-i*1.96
    z=2.32+min(i,3)*.65
    blade(b,[(0,y,z),(0,y-.94,z+.44),(0,y-2.15,z+.64),(0,y-3.76,z+.89)],
          [2.1,3.7,3.16,0],steel if i%2==0 else shell,(0,0,1),.19)
for i in range(2):
    y=5-5*i
    blade(b,[(0,y,3.32),(0,y-1,5),(0,y-3.4,6.42),(0,y-7,7.51-i*.97)],
          [3.5,2.46,1.29,0],steel,(1,0,0),.29)
tail=chain_tube(c,"Spine","Carapace",[(0,-5-i*2.1,0) for i in range(8)],
                [2.83,2.42,1.97,1.58,1.23,1,.83,.81],ink,18,anim="seg")
for i,name in enumerate(tail):
    t=c.parts[name]["b"]
    r=[2.83,2.42,1.97,1.58,1.23,1,.83][i]
    for s in (-1,1):
        y=-5-i*2.1
        t.tube([(s*r,y,0),(s*r*.965,y-1,.1),(s*r*.8,y-2,0)],[.03,.1,.03],light,8)
        blade(t,[(s*r*.6,y,r*.43),(s*r*.81,y-1,r*.6),(s*r*.87,y-3,r*.87)],[.5,.67,0],shell,(s,0,1))
for s in (-1,1):
    for i in range(3):
        blade(t,[(0,-19,0),(0,-20-i*.7,s*2),(0,-21.5-i*.9,s*4),(0,-24-i*.5,s*5.71),(0,-27,s*6.72)],
              [1.5,1.22,1,.55,0],(edge,steel,shell)[i],(1,0,0))
c.light("Carapace",(0,18,-.8),[.14,.78,1],12,1.1)
c.extra={"mouth":U((0,17,-1))}
finish(c,-23)

# Veilreaper. Mask, layered mantle and ten articulated streamers.
c=Creature("Veilreaper",2,35)
b=c.part("Mantle",anim="body")
b.tube([(0,0,-6),(0,0,-3),(0,0,1),(0,0,4),(0,0,6),(0,0,8)],
       [.72,(2,1.56),(2.7,2.22),(3.1,2.35),(2.48,2.02),1.1],ink,24,up=(0,1,0))
h=c.part("Mask","Mantle",(0,0,5),"lure")
h.tube([(0,0,4.1),(0,0,6),(0,0,8),(0,-.42,9.8),(0,-.76,10.62)],
       [1.44,(2.4,2.15),(2.71,2.12),1.34,0],shell,20,up=(0,1,0))
h.tube([(0,2,4.5),(0,2.03,6),(0,1.82,7.9),(0,1,9.24),(0,.42,9.82)],
       [.28,(1.31,.83),(1.94,1.14),(1.45,.87),0],ivory,18,up=(0,1,0))
for s in (-1,1):
    for i in range(5):
        x=s*(.23+i*.33)
        fang(h,(x,2.77-.18*i,6.42),2.32-.23*i+.51*(i%2),.23,s)
    blade(h,[(s*.29,2.94,6.77),(s*.67,2.94,7.11),(s*1.26,2.77,7.54),(s*1.75,2.48,8.01)],
          [0,.41,.44,0],black,depth=.63)
    h.sphere((s*.91,3.15,7.26),.15,glow,16,10,(1.1,.7,.75))
    blade(h,[(s*1.64,1.04,7),(s*3.5,.28,6.36),(s*5.73,-.23,6.7),(s*8.22,-.92,6.44)],
          [1,.66,.37,0],steel,(0,1,0),.53)
    for i in range(6):
        z=7.2-i*1.55
        for q in range(3):
            x=1.02*q+.17*sin(3*i+q)
            blade(b,[(s*(.36+x*.55),2.1-q*.48,z),(s*(1.22+x),2.31-q*.61,z-1.1),
                     (s*(1.68+x*1.39),1.88-q*.64,z-2.3),(s*(2.17+x*1.61),.88-q*.37,z-4.4)],
                  [.5,1.02,.71,0],(shell,steel,shell)[q],depth=.39)
            blade(b,[(s*(.16+x*.55),2.3-q*.48,z),(s*(.62+x),2.61-q*.61,z-1.22),
                     (s*(1.25+x*1.36),2.22-q*.64,z-2.15),(s*(2.17+x*1.61),.88-q*.37,z-4.4)],
                  [.08,.32,.18,0],steel if q!=1 else edge,depth=.5)
    for k in range(5):
        outer=k==4
        pts=[]
        for j in range(9):
            u=j/8
            x=(.31+k*.78)+(9.1*sin(u*1.9) if outer else u*(k*1.29)+3.5*sin(6.1*u+k+s*.66)*u)
            z=(3 if outer else -3)-u*(13 if outer else 18-k*1.6)
            pts.append((s*x,(k%2)*2-1+1.26*sin(5*u+k)-u*2,z))
        def ridge(part,i,a,d,r,v):
            crest=V((s*.45*r,.72*r,0))
            part.tube([a+crest*.5,(a+d)*.5+crest,d+crest,d+(d-a)*.62+crest*1.46],
                      [(r*.89,r*.58),(r*1.44,r*.48),(v*1.16+.03,v*.44),0],
                      steel if outer else shell,9,up=(0,1,0))
            if v>.08:
                part.tube([a+crest,(a+d)*.5+crest*1.48,d+crest,d+(d-a)*.46+crest*1.2],
                          [r*.14,r*.22,v*.11,0],edge if outer else steel,7,up=(0,1,0))
            if i<7:
                part.tube([a+V((0,r,0)),d+V((0,v,0))],[r*.048,v*.036],edge,6)
        chain_tube(c,"Veil"+str(s)+"_"+str(k)+"_","Mantle",pts,
                   [(1.16 if outer else .72)*(1-j/8)**.75 for j in range(9)],ink,12,
                   k=k+(5 if s<0 else 0),extra=ridge,up=(0,1,0))
halo=c.part("Corona","Mask",(0,-2.56,7),"halo")
for i in range(8):
    arc=[pi*(i/4+.023+.204*j/16) for j in range(17)]
    halo.tube([(5.72*cos(a),-2.56,7+5.72*sin(a)) for a in arc],[.107]*17,light,10,up=(0,1,0))
for i in range(4):
    a=i*pi/2
    halo.tube([(r*cos(a),-2.56,7+r*sin(a)) for r in (5,5.72,6.8)],[0,.29,0],edge,6,up=(0,1,0))
c.light("Mask",(0,4,7),[.26,.72,1],14,1.64)
c.extra={"mouth":U((0,2.7,5.42)),"upright":True}
finish(c,23)
bpy.ops.export_scene.fbx(filepath=str(out/"Titans.fbx"),object_types={"MESH"},apply_unit_scale=True,
    apply_scale_options="FBX_SCALE_ALL",axis_forward="-Z",axis_up="Y",mesh_smooth_type="FACE",
    use_tspace=True,add_leaf_bones=False,bake_anim=False)
(out/"Titans.json").write_text(json.dumps({"creatures":CREATURES},indent=1))
bpy.ops.wm.save_as_mainfile(filepath=str(Path(HERE)/"Titans.blend"))
for d in CREATURES: print(d["name"],d["size"],len(d["parts"]))

