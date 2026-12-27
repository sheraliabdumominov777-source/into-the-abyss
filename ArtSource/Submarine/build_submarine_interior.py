# Interior of the Into The Abyss submarine. Executed from build_submarine.py (shares its helpers).
# Layout (bow = +Y):  Control room 4.0..12.0 (bow extended by DB) | corridor 0..4 with Kitchen (port) + Sleeping (starboard)
#                     | Equipment & Storage -4.6..0 | Engine room -9.45..-4.6
# Floor z = 0.6, ceilings z = 2.9 (3.4 in the control room). Shaft + ladder up to the top hatch at y = 6.0.

IS = "Interior_Structure"


def lamp(b, pos, kind, idx, group="Lights", cage=True, mat="M_Sub_LightWarm"):
    x, y, z = pos
    ys = y + Y_SHIFT       # the merged fixture mesh is finished later without the shift
    b.box((x, ys, z - 0.02), (0.26, 0.26, 0.04), "M_Sub_HullDark")
    b.box((x, ys, z - 0.07), (0.18, 0.18, 0.06), mat)
    if cage:
        for d in (-0.1, 0.1):
            b.box((x + d, ys, z - 0.08), (0.015, 0.22, 0.015), "M_Sub_HullDark")
            b.box((x, ys + d, z - 0.08), (0.22, 0.015, 0.015), "M_Sub_HullDark")
    empty(f"LP_{kind}_{idx}", group, (x, y, z - 0.18))


def screen(name, center, R, w, h, mat, group):
    """Monitor face: a quad with 0..1 UVs, facing R @ (0,-1,0)."""
    c = Vector(center)
    right = R @ Vector((1, 0, 0)); up = R @ Vector((0, 0, 1))
    pts = [c - right * w / 2 - up * h / 2, c + right * w / 2 - up * h / 2, c + right * w / 2 + up * h / 2, c - right * w / 2 + up * h / 2]
    b = B()
    b.quad(pts, mat, uvs=[(0, 0), (1, 0), (1, 1), (0, 1)])
    return b.finish(name, group, uv="keep", sharp=80)


def rot_x(a):
    return Matrix.Rotation(rad(a), 4, "X")


def rot_z(a):
    return Matrix.Rotation(rad(a), 4, "Z")


def rot_y(a):
    return Matrix.Rotation(rad(a), 4, "Y")


# =================================================================== structure: floor, ceilings, bulkheads, walls
b = B(); b.boxr(-3, 3, -9.45, 10.7 + DB, 0.45, FLOOR_Z, "M_Sub_Floor")
floor = clip(b.finish("Floor", IS))

b = B(); b.boxr(-3, 3, -9.45, 3.94, CEIL_Z, CEIL_Z + 0.05, "M_Sub_Interior")
ceil_main = clip(b.finish("Ceiling_Main", IS))
b = B(); b.boxr(-3, 3, 4.06, 8.9 + DB, CTRL_CEIL_Z, CTRL_CEIL_Z + 0.05, "M_Sub_Interior")
ceil_ctrl = clip(b.finish("Ceiling_Control", IS))
bc = B(); bc.cyl((SHAFT.x, SHAFT.y, CTRL_CEIL_Z), 0.5, 0.4, "M_Sub_Interior", seg=32)
boolean(ceil_ctrl, cutter_obj(bc, "Cut_CeilShaft")); post(ceil_ctrl)

DOOR_HW, DOOR_ZC, DOOR_HH, DOOR_R = 0.43, 1.675, 0.925, 0.28


def bulkhead(name, y, door_hinge_x=None, door_side=1):
    b = B(); b.boxr(-3, 3, y - 0.06, y + 0.06, 0.0, 4.6, "M_Sub_Interior")
    o = clip(b.finish(name, IS))
    if door_hinge_x is None:
        return o
    bc = B(); bc.prism(rrect(0, DOOR_ZC, DOOR_HW, DOOR_HH, DOOR_R), "XZ", y - 0.5, y + 0.5, "M_Sub_Interior")
    boolean(o, cutter_obj(bc, "Cut_" + name)); post(o)
    # coaming (raised oval frame)
    cm = B()
    cm.ring_prism(rrect(0, DOOR_ZC, DOOR_HW + 0.11, DOOR_HH + 0.11, DOOR_R + 0.11), rrect(0, DOOR_ZC, DOOR_HW, DOOR_HH, DOOR_R),
                  "XZ", y - 0.11, y + 0.11, "M_Sub_HullDark")
    for k, (px, pz) in enumerate(rrect(0, DOOR_ZC, DOOR_HW + 0.06, DOOR_HH + 0.06, DOOR_R + 0.06)):
        if k % 3 == 0:
            for s in (-1, 1):
                cm.cyl((px, y + s * 0.115, pz), 0.012, 0.02, "M_Sub_Steel", dir=(0, 1, 0), seg=6)
    cm.boxr(-0.5, 0.5, y - 0.4, y - 0.11, FLOOR_Z, FLOOR_Z + 0.005, "M_Sub_Hazard")
    cm.boxr(-0.5, 0.5, y + 0.11, y + 0.4, FLOOR_Z, FLOOR_Z + 0.005, "M_Sub_Hazard")
    cm.finish(name + "_Coaming", IS)
    # watertight door leaf (separate, pivot on the hinge)
    yl0 = y + door_side * 0.115; yl1 = y + door_side * 0.175
    dl = B()
    dl.prism(rrect(0, DOOR_ZC, DOOR_HW + 0.07, DOOR_HH + 0.07, DOOR_R + 0.07), "XZ", min(yl0, yl1), max(yl0, yl1), "M_Sub_Hull")
    yf = max(yl0, yl1) if door_side > 0 else min(yl0, yl1)
    for s in (-1, 1):
        yy = (yf + door_side * 0.06) if s > 0 else (y - door_side * 0.2)
    dl.torus((0, yf + door_side * 0.07, DOOR_ZC), 0.16, 0.018, "M_Sub_PaintRed", dir=(0, 1, 0), seg=20, seg2=6)
    dl.cyl((0, yf + door_side * 0.035, DOOR_ZC), 0.04, 0.07, "M_Sub_Steel", dir=(0, 1, 0), seg=10)
    for a in range(3):
        ang = a * math.tau / 3
        dl.seg((0, yf + door_side * 0.07, DOOR_ZC), (cos(ang) * 0.16, yf + door_side * 0.07, DOOR_ZC + sin(ang) * 0.16), 0.01, "M_Sub_PaintRed", seg=6)
    for (px, pz) in ((0, DOOR_ZC + 0.8), (0, DOOR_ZC - 0.8), (-door_hinge_x * 0.9, DOOR_ZC)):
        dl.box((px, yf + door_side * 0.02, pz), (0.12 if px == 0 else 0.04, 0.04, 0.04 if px == 0 else 0.12), "M_Sub_Steel")
    hx = door_hinge_x
    for pz in (DOOR_ZC + 0.6, DOOR_ZC - 0.6):
        dl.cyl((hx, (yl0 + yl1) / 2, pz), 0.04, 0.18, "M_Sub_HullDark", seg=10)
    dl.finish("Door_" + name, IS, pivot=(hx, (yl0 + yl1) / 2, DOOR_ZC))
    return o


bulkhead("Bulkhead_Fwd", 4.0, door_hinge_x=-0.5, door_side=1)        # control room <-> corridor
bulkhead("Bulkhead_Aft", -4.6, door_hinge_x=0.5, door_side=1)        # storage <-> engine room
bulkhead("Bulkhead_Stern", -9.45)

# side-room partitions (follow the hull) and corridor walls
b = B()
for sx in (-1, 1):
    b.boxr(sx * 0.55, sx * 3.0, -0.06, 0.06, FLOOR_Z, CEIL_Z, "M_Sub_Interior")
part = clip(b.finish("Walls_Partition", IS))

b = B()
WX = 0.58
# kitchen side (port): open galley with a wide opening
b.boxr(-WX - 0.03, -WX + 0.03, 0.06, 0.5, FLOOR_Z, CEIL_Z, "M_Sub_Interior")
b.boxr(-WX - 0.03, -WX + 0.03, 2.7, 3.94, FLOOR_Z, CEIL_Z, "M_Sub_Interior")
b.boxr(-WX - 0.03, -WX + 0.03, 0.5, 2.7, 2.4, CEIL_Z, "M_Sub_Interior")
# sleeping side (starboard): door opening 1.6..2.4
b.boxr(WX - 0.03, WX + 0.03, 0.06, 1.6, FLOOR_Z, CEIL_Z, "M_Sub_Interior")
b.boxr(WX - 0.03, WX + 0.03, 2.4, 3.94, FLOOR_Z, CEIL_Z, "M_Sub_Interior")
b.boxr(WX - 0.03, WX + 0.03, 1.6, 2.4, 2.5, CEIL_Z, "M_Sub_Interior")
# door / opening trims
for (sx, y0, y1, ztop) in ((-1, 0.5, 2.7, 2.4), (1, 1.6, 2.4, 2.5)):
    for yy in (y0, y1):
        b.boxr(sx * WX - 0.05, sx * WX + 0.05, yy - 0.04, yy + 0.04, FLOOR_Z, ztop, "M_Sub_HullDark")
    b.boxr(sx * WX - 0.05, sx * WX + 0.05, y0 - 0.04, y1 + 0.04, ztop - 0.04, ztop + 0.04, "M_Sub_HullDark")
# skirting + handrails along the corridor
for sx in (-1, 1):
    for (y0, y1) in (((0.06, 0.5), (2.7, 3.94)) if sx < 0 else ((0.06, 1.6), (2.4, 3.94))):
        b.boxr(sx * (WX - 0.035), sx * (WX - 0.05), y0, y1, FLOOR_Z, FLOOR_Z + 0.12, "M_Sub_HullDark")
        b.seg((sx * (WX - 0.08), y0 + 0.08, 1.55), (sx * (WX - 0.08), y1 - 0.08, 1.55), 0.02, "M_Sub_Steel", seg=8)
        for yy in (y0 + 0.12, y1 - 0.12):
            b.seg((sx * (WX - 0.03), yy, 1.55), (sx * (WX - 0.08), yy, 1.55), 0.012, "M_Sub_Steel", seg=6)
b.finish("Walls_Corridor", IS)

# hatch shaft tube + ladder
sh = B()
circ = lambda r, n=32: [(SHAFT.x + cos(k / n * math.tau) * r, SHAFT.y + sin(k / n * math.tau) * r) for k in range(n)]
sh.ring_prism(circ(0.58), circ(SHAFT_R), "XY", CTRL_CEIL_Z - 0.02, TOWER_TOP - 0.01, "M_Sub_Interior")
sh.ring_prism(circ(0.72), circ(SHAFT_R), "XY", CTRL_CEIL_Z - 0.08, CTRL_CEIL_Z - 0.01, "M_Sub_HullDark")
for zr in (3.9, 4.5, 5.05):
    sh.ring_prism(circ(SHAFT_R + 0.001), circ(SHAFT_R - 0.03), "XY", zr, zr + 0.05, "M_Sub_HullDark")
sh.finish("Shaft_Tube", IS)
lad = B()
LY = SHAFT.y - 0.42
for sx in (-0.2, 0.2):
    lad.boxr(sx - 0.02, sx + 0.02, LY - 0.02, LY + 0.02, FLOOR_Z, TOWER_TOP + 0.12, "M_Sub_Steel")
    for zb in (1.0, 2.2, 3.6, 4.6):
        lad.boxr(sx - 0.015, sx + 0.015, SHAFT.y - SHAFT_R + 0.005, LY, zb, zb + 0.04, "M_Sub_HullDark")
z = FLOOR_Z + 0.3
while z < TOWER_TOP:
    lad.seg((-0.2, LY + 0.01, z), (0.2, LY + 0.01, z), 0.016, "M_Sub_Steel", seg=8)
    z += 0.28
lad.finish("Ladder_Shaft", IS)
tr = B(); tr.boxr(-0.36, 0.36, LY + 0.04, SHAFT.y + 0.42, FLOOR_Z + 0.02, TOWER_TOP + 0.75, "M_Sub_Trigger")
tr.finish("Trigger_Ladder_Shaft", "Gameplay")
empty("SP_LadderExit_Top", "Gameplay", (0, 4.95, TOWER_TOP + 0.05), rot=(0, 0, 180))
empty("SP_LadderExit_Bottom", "Gameplay", (0, SHAFT.y + 0.9, FLOOR_Z + 0.02))
empty("SP_Spawn_Interior", "Gameplay", (0, 7.2, FLOOR_Z + 0.02))
empty("SP_Hatch_Interact", "Gameplay", (0, SHAFT.y, TOWER_TOP))

# overhead pipes along the hull, all compartments
pp = B()
for sx in (-1, 1):
    for (zz, r, mat, off) in ((2.72, 0.05, "M_Sub_HullDark", 0.12), (2.6, 0.03, "M_Sub_Copper", 0.1), (2.82, 0.035, "M_Sub_PaintRed", 0.22)):
        pts = []
        y = -9.3
        while y <= 3.9:
            pts.append((sx * (hull_x(y, zz, True) - off), y, zz)); y += 0.5
        pp.pipe(pts, r, mat, seg=8, joints=False)
        for yb in range(-9, 4, 2):
            xh = hull_x(yb, zz, True)
            pp.boxr(sx * (xh - off - 0.03), sx * (xh + 0.05), yb - 0.03, yb + 0.03, zz - 0.02, zz + 0.02, "M_Sub_HullDark")
    for (zz, r, mat, off) in ((3.15, 0.05, "M_Sub_HullDark", 0.12), (3.0, 0.03, "M_Sub_Copper", 0.1)):
        pts = []
        y = 4.15
        while y <= 8.6 + DB:
            pts.append((sx * (hull_x(y, zz, True) - off), y, zz)); y += 0.4
        pp.pipe(pts, r, mat, seg=8, joints=False)
# cable tray down the corridor ceiling
pp.boxr(-0.22, 0.22, -9.3, 3.9, CEIL_Z - 0.06, CEIL_Z - 0.05, "M_Sub_HullDark")
for k in range(5):
    pp.seg((-0.18 + k * 0.09, -9.3, CEIL_Z - 0.035), (-0.18 + k * 0.09, 3.9, CEIL_Z - 0.035), 0.015, "M_Sub_Rubber", seg=6)
for y in range(-9, 4):
    pp.boxr(-0.24, 0.24, y - 0.015, y + 0.015, CEIL_Z - 0.07, CEIL_Z, "M_Sub_HullDark")
# valves on the red line
for (sx, y) in ((-1, -7.5), (1, -6.0), (-1, -2.0), (1, 3.0), (-1, 3.5)):
    xh = hull_x(y, 2.82, True) - 0.22
    pp.torus((sx * xh, y, 2.66), 0.09, 0.012, "M_Sub_PaintRed", dir=(0, 0, 1), seg=16, seg2=6)
    pp.seg((sx * xh, y, 2.66), (sx * xh, y, 2.82), 0.015, "M_Sub_Steel", seg=6)
pp.finish("Pipes_Overhead", IS)

LI = B()   # merged light fixtures
ln = [0]


def L(pos, kind, mat="M_Sub_LightWarm", cage=True):
    ln[0] += 1
    lamp(LI, pos, kind, ln[0], cage=cage, mat=mat)


# =================================================================== A. CONTROL ROOM (front)
# Everything at the bow end (console, helm, chairs, side stations) is authored at the original positions and
# moved forward by DB with Y_SHIFT; the lockers by the bulkhead stay where they are.
Y_SHIFT = DB
cr = B()
# main console under the windows
cr.boxr(-1.6, 1.6, 9.55, 10.7, FLOOR_Z, 1.42, "M_Sub_HullDark")
R_top = rot_x(18)
cr.box((0, 9.78, 1.47), (2.6, 0.62, 0.08), "M_Sub_Metal", rot=R_top)
R_dash = rot_x(-28)
DASH_C = Vector((0, 10.12, 1.78))
cr.box(DASH_C, (2.3, 0.12, 0.5), "M_Sub_HullDark", rot=R_dash)
console_main = clip(cr.finish("Console_Main", "ControlRoom"))

cd = B()   # small console details (switches, LEDs, gauges)
n_top = R_top @ Vector((0, 0, 1))
for row in range(3):
    for col in range(14):
        x = -1.15 + col * 0.17
        if abs(x) < 0.25:
            continue
        p = Vector((x, 9.62 + row * 0.13, 0)) ; p.z = 1.47 + (p.y - 9.78) * math.tan(rad(18)) + 0.045
        if (row + col) % 3 == 0:
            cd.box(p, (0.05, 0.05, 0.03), "M_Sub_LightGreen" if col % 2 else "M_Sub_LightAmber", rot=R_top)
        else:
            cd.box(p, (0.04, 0.06, 0.035), "M_Sub_Steel", rot=R_top)
            cd.box(p + n_top * 0.03, (0.015, 0.015, 0.04), "M_Sub_Rubber", rot=R_top)
for k, x in enumerate((-0.95, -0.65, 0.65, 0.95)):
    p = Vector((x, 9.92, 0)); p.z = 1.47 + (9.92 - 9.78) * math.tan(rad(18)) + 0.045
    cd.cyl(p, 0.06, 0.02, "M_Sub_Gauge", dir=n_top, seg=16)
    cd.torus(p + n_top * 0.01, 0.065, 0.01, "M_Sub_Steel", dir=n_top, seg=16, seg2=4)
cd.finish("Console_Main_Details", "ControlRoom")
# dash screens: depth (left), navigation (centre), life support (right)
n_dash = R_dash @ Vector((0, -1, 0))
for name, dx, mat in (("Screen_Depth", -0.72, "M_Sub_Screen_Depth"), ("Screen_Nav", 0.0, "M_Sub_Screen_Nav"), ("Screen_Oxygen", 0.72, "M_Sub_Screen_Oxygen")):
    c = DASH_C + Vector((dx, 0, 0)) + n_dash * 0.065
    screen(name, c, R_dash, 0.6, 0.375, mat, "ControlRoom")
bz = B()
for dx in (-0.72, 0.0, 0.72):
    bz.box(DASH_C + Vector((dx, 0, 0)) + n_dash * 0.06, (0.66, 0.02, 0.43), "M_Sub_Rubber", rot=R_dash)
bz.finish("Screen_Bezels_Main", "ControlRoom")

# steering column + wheel
col = B()
col.seg((0, 9.4, FLOOR_Z), (0, 9.2, 1.22), 0.07, "M_Sub_HullDark", seg=12)
col.cyl((0, 9.4, FLOOR_Z + 0.03), 0.22, 0.06, "M_Sub_HullDark", seg=16)
col.box((0, 9.15, 1.28), (0.22, 0.26, 0.18), "M_Sub_HullDark")
col.seg((0, 9.1, 1.32), (0, 8.98, 1.32), 0.035, "M_Sub_Steel", seg=10)
# depth-control lever housing
col.boxr(0.48, 0.86, 8.95, 9.35, FLOOR_Z, 1.12, "M_Sub_HullDark")
col.box((0.67, 9.15, 1.15), (0.3, 0.36, 0.06), "M_Sub_Metal")
col.boxr(0.6, 0.74, 8.98, 9.32, 1.18, 1.2, "M_Sub_Hazard")
for k in range(5):
    col.box((0.81, 9.0 + k * 0.08, 1.185), (0.04, 0.01, 0.01), "M_Sub_LightGreen" if k < 3 else "M_Sub_LightRed")
col.finish("Helm_Pedestal", "ControlRoom")
wh = B()
WC = Vector((0, 8.95, 1.32))
wh.torus(WC, 0.24, 0.024, "M_Sub_Rubber", dir=(0, 1, 0), seg=32, seg2=8)
wh.cyl(WC, 0.055, 0.08, "M_Sub_Steel", dir=(0, 1, 0), seg=14)
for a in range(3):
    ang = rad(90 + a * 120)
    wh.seg(WC, WC + Vector((cos(ang) * 0.23, 0, sin(ang) * 0.23)), 0.014, "M_Sub_Steel", seg=6)
for a in range(6):
    ang = rad(a * 60)
    wh.seg(WC + Vector((cos(ang) * 0.24, 0, sin(ang) * 0.24)), WC + Vector((cos(ang) * 0.33, 0, sin(ang) * 0.33)), 0.016, "M_Sub_Steel", seg=6)
    wh.sphere(WC + Vector((cos(ang) * 0.34, 0, sin(ang) * 0.34)), 0.022, "M_Sub_PaintRed", 8, 6)
wh.finish("Steering_Wheel", "ControlRoom", pivot=WC)
lv = B()
LP = Vector((0.67, 9.15, 1.2))
lv.cyl(LP, 0.045, 0.1, "M_Sub_Steel", dir=(1, 0, 0), seg=12)
lv.seg(LP, LP + Vector((0, 0.06, 0.38)), 0.018, "M_Sub_Steel", seg=8)
lv.cyl(LP + Vector((0, 0.065, 0.42)), 0.035, 0.1, "M_Sub_PaintYellow", dir=(0, 0.15, 1), seg=12)
lv.sphere(LP + Vector((0, 0.07, 0.47)), 0.036, "M_Sub_PaintYellow", 10, 6)
lv.finish("Depth_Lever", "ControlRoom", pivot=LP)

# chairs
def chair(name, pos, yaw, group):
    c = B()
    x, y = pos
    R = rot_z(yaw)
    def P(dx, dy, dz):
        return Vector((x, y, 0)) + R @ Vector((dx, dy, dz))
    c.cyl(P(0, 0, FLOOR_Z + 0.02), 0.28, 0.04, "M_Sub_HullDark", seg=16)
    c.cyl(P(0, 0, FLOOR_Z + 0.25), 0.05, 0.45, "M_Sub_Steel", seg=12)
    c.box(P(0, 0, 1.06), (0.52, 0.5, 0.1), "M_Sub_Fabric", rot=R)
    c.box(P(0, 0, 1.0), (0.48, 0.46, 0.04), "M_Sub_HullDark", rot=R)
    c.box(P(0, -0.26, 1.42), (0.48, 0.09, 0.62), "M_Sub_Fabric", rot=R @ rot_x(-8))
    c.box(P(0, -0.3, 1.42), (0.44, 0.04, 0.58), "M_Sub_HullDark", rot=R @ rot_x(-8))
    c.box(P(0, -0.3, 1.82), (0.3, 0.08, 0.16), "M_Sub_Fabric", rot=R)
    for s in (-1, 1):
        c.box(P(s * 0.28, -0.02, 1.25), (0.06, 0.38, 0.05), "M_Sub_Rubber", rot=R)
        c.box(P(s * 0.28, -0.2, 1.15), (0.04, 0.04, 0.2), "M_Sub_Steel", rot=R)
    return c.finish(name, group)


chair("Chair_Pilot", (0, 8.25), 0, "ControlRoom")
chair("Chair_Sonar", (-1.3, 7.75), 90, "ControlRoom")
chair("Chair_Engineer", (1.3, 7.75), -90, "ControlRoom")

# side stations
for sx, nm, scrs in ((-1, "Station_Sonar", (("Screen_Sonar", "M_Sub_Screen_Sonar"), ("Screen_Status", "M_Sub_Screen_Status"))),
                     (1, "Station_Engineering", (("Screen_Engine", "M_Sub_Screen_Engine"), ("Screen_Comms", "M_Sub_Screen_Status")))):
    st = B()
    st.boxr(sx * 1.75, sx * 3.0, 6.8, 8.75, FLOOR_Z, 1.38, "M_Sub_HullDark")
    st.boxr(sx * 1.7, sx * 3.0, 6.78, 8.77, 1.38, 1.43, "M_Sub_Metal")
    R = rot_y(sx * 22) @ rot_z(-sx * 90)
    C = Vector((sx * 2.2, 7.77, 1.98))
    st.box(C, (1.85, 0.12, 0.62), "M_Sub_HullDark", rot=R)
    st.boxr(sx * 2.0, sx * 3.0, 6.8, 8.75, 2.32, 2.4, "M_Sub_HullDark")
    stn = clip(st.finish(nm, "ControlRoom"))
    nrm = R @ Vector((0, -1, 0))
    bz = B()
    for k, (sn, sm) in enumerate(scrs):
        c = C + Vector((0, (-0.45 if k == 0 else 0.45) * -sx, 0)) + nrm * 0.065
        screen(sn, c, R, 0.62, 0.39, sm, "ControlRoom")
        bz.box(c - nrm * 0.005, (0.68, 0.02, 0.45), "M_Sub_Rubber", rot=R)
    # switch rows on the desk
    for k in range(10):
        y = 6.95 + k * 0.18
        bz.box((sx * 1.93, y, 1.45), (0.05, 0.05, 0.03), "M_Sub_LightRed" if k % 4 == 0 else "M_Sub_Steel")
        bz.box((sx * 2.1, y, 1.45), (0.08, 0.04, 0.02), "M_Sub_Rubber")
    bz.cyl((sx * 2.0, 8.55, 1.5), 0.05, 0.12, "M_Sub_HullDark", seg=10)          # handset
    bz.box((sx * 2.0, 8.55, 1.58), (0.06, 0.2, 0.05), "M_Sub_Rubber")
    bz.finish(nm + "_Details", "ControlRoom")

# seat anchors (where a seated diver's hips go, facing the chair's front) + wheel grips
empty("SP_Seat_Pilot", "Gameplay", (0, 8.22, 1.12))
empty("SP_Seat_Sonar", "Gameplay", (-1.27, 7.75, 1.12), rot=(0, 0, 90))
empty("SP_Seat_Engineer", "Gameplay", (1.27, 7.75, 1.12), rot=(0, 0, -90))
empty("SP_Wheel_Grip_L", "Gameplay", (-0.28, 8.93, 1.34))
empty("SP_Wheel_Grip_R", "Gameplay", (0.28, 8.93, 1.34))
empty("SP_Cockpit_View", "Gameplay", (0, 8.6, 2.38))
L((0, 7.4, CTRL_CEIL_Z), "Warm")
L((0, 8.75, CTRL_CEIL_Z), "Red", mat="M_Sub_LightRed")
empty("LP_Console_1", "Lights", (0, 9.6, 1.9))
Y_SHIFT = 0.0

# lockers + extinguisher near the forward bulkhead
lk = B()
for sx in (-1, 1):
    lk.boxr(sx * 1.35, sx * 3.0, 4.07, 4.6, FLOOR_Z, 2.6, "M_Sub_HullDark")
    for k in range(2):
        y0 = 4.08
        lk.boxr(sx * 1.34, sx * 1.36, 4.1, 4.58, FLOOR_Z + 0.05 + k * 1.0, FLOOR_Z + 0.95 + k * 1.0, "M_Sub_Metal")
        lk.box((sx * 1.33, 4.5, FLOOR_Z + 0.55 + k * 1.0), (0.02, 0.02, 0.15), "M_Sub_Steel")
lockers = clip(lk.finish("Lockers_Control", "ControlRoom"))
ex = B()
ex.cyl((0.8, 4.18, 1.0), 0.08, 0.5, "M_Sub_PaintRed", seg=14)
ex.sphere((0.8, 4.18, 1.25), 0.08, "M_Sub_PaintRed", 12, 6)
ex.cyl((0.8, 4.18, 1.36), 0.025, 0.12, "M_Sub_Rubber", seg=8)
ex.boxr(0.7, 0.9, 4.06, 4.1, 0.85, 1.25, "M_Sub_HullDark")
ex.finish("Extinguisher_Control", "ControlRoom")

L((-1.1, 5.2, CTRL_CEIL_Z), "Warm")
L((1.1, 5.2, CTRL_CEIL_Z), "Dim")
L((-1.2, 7.4, CTRL_CEIL_Z), "Dim")
L((1.2, 7.4, CTRL_CEIL_Z), "Cool", mat="M_Sub_LightCool")

# =================================================================== B. KITCHEN (port, forward of the storage room)
kt = B()
kt.boxr(-3.0, -1.45, 1.2, 3.0, FLOOR_Z, 1.48, "M_Sub_HullDark")          # base cabinets
kt.boxr(-3.0, -1.4, 1.18, 3.02, 1.48, 1.53, "M_Sub_Steel")                # worktop
kt.boxr(-3.0, -2.05, 1.4, 3.0, 2.05, 2.65, "M_Sub_HullDark")             # upper cabinets
kt.boxr(-3.0, -1.95, 1.4, 3.0, 2.0, 2.05, "M_Sub_Metal")
kitchen = clip(kt.finish("Kitchen_Counter", "Kitchen"))
kd = B()
for k in range(4):                                                          # cabinet doors + handles
    y0 = 1.25 + k * 0.44
    kd.boxr(-1.46, -1.44, y0, y0 + 0.4, FLOOR_Z + 0.08, 1.4, "M_Sub_Metal")
    kd.box((-1.43, y0 + 0.35, 1.25), (0.02, 0.03, 0.14), "M_Sub_Steel")
    if k < 3:
        y0 = 1.45 + k * 0.5
        kd.boxr(-2.07, -2.05, y0, y0 + 0.46, 2.08, 2.62, "M_Sub_Metal")
        kd.box((-2.04, y0 + 0.4, 2.2), (0.02, 0.03, 0.12), "M_Sub_Steel")
# sink
kd.boxr(-2.05, -1.55, 2.3, 2.8, 1.53, 1.535, "M_Sub_Steel")
kd.boxr(-2.0, -1.6, 2.35, 2.75, 1.535, 1.54, "M_Sub_Rubber")
kd.pipe([(-2.1, 2.55, 1.53), (-2.1, 2.55, 1.78), (-1.85, 2.55, 1.78), (-1.85, 2.55, 1.7)], 0.015, "M_Sub_Steel", seg=8)
# stove + pots
kd.boxr(-2.05, -1.5, 1.3, 2.1, 1.53, 1.55, "M_Sub_Rubber")
for (y, r) in ((1.5, 0.1), (1.9, 0.12)):
    kd.torus((-1.78, y, 1.555), r, 0.008, "M_Sub_Steel", seg=16, seg2=4)
for k in range(4):
    kd.cyl((-1.39, 1.35 + k * 0.2, 1.4), 0.02, 0.03, "M_Sub_Rubber", dir=(1, 0, 0), seg=8)
kd.cyl((-1.78, 1.9, 1.63), 0.11, 0.15, "M_Sub_Steel", seg=16)
kd.torus((-1.78, 1.9, 1.7), 0.11, 0.008, "M_Sub_Steel", seg=16, seg2=4)
kd.cyl((-1.78, 1.5, 1.58), 0.12, 0.04, "M_Sub_HullDark", seg=16)
kd.seg((-1.78, 1.38, 1.59), (-1.78, 1.12, 1.62), 0.012, "M_Sub_HullDark", seg=6)
kd.cyl((-1.95, 2.95, 1.62), 0.07, 0.16, "M_Sub_Steel", seg=12)            # kettle
kd.sphere((-1.95, 2.95, 1.7), 0.07, "M_Sub_Steel", 12, 6)
kd.box((-1.7, 2.95, 1.545), (0.3, 0.2, 0.02), "M_Sub_Crate")               # cutting board
# microwave on its shelf
kd.boxr(-2.3, -1.9, 2.42, 2.92, 1.53, 1.83, "M_Sub_Appliance")
kd.boxr(-1.9, -1.89, 2.45, 2.78, 1.57, 1.8, "M_Sub_Glass")
kd.boxr(-1.9, -1.88, 2.8, 2.9, 1.57, 1.8, "M_Sub_Rubber")
kd.finish("Kitchen_Details", "Kitchen")
# fridge (door separate)
fr = B()
fr.boxr(-2.6, -1.32, 3.08, 3.9, FLOOR_Z, 2.35, "M_Sub_Appliance")
fridge = clip(fr.finish("Fridge", "Kitchen"))
fd = B()
fd.boxr(-1.32, -1.27, 3.1, 3.88, FLOOR_Z + 0.04, 2.33, "M_Sub_Appliance")
fd.box((-1.24, 3.14, 1.5), (0.03, 0.03, 0.6), "M_Sub_Steel")
fd.boxr(-1.27, -1.265, 3.12, 3.86, 1.85, 1.86, "M_Sub_Rubber")
fd.finish("Fridge_Door", "Kitchen", pivot=(-1.295, 3.88, 1.45))
# eating area
et = B()
et.boxr(-3.0, -1.15, 0.5, 1.05, 1.3, 1.35, "M_Sub_Crate")
et.boxr(-3.0, -1.0, 0.08, 0.45, FLOOR_Z, 0.98, "M_Sub_HullDark")
et.boxr(-3.0, -1.0, 0.1, 0.45, 0.98, 1.06, "M_Sub_Fabric")
et.boxr(-3.0, -1.0, 0.07, 0.16, 1.06, 1.6, "M_Sub_Fabric")
eat = clip(et.finish("Kitchen_Table", "Kitchen"))
ed = B()
ed.seg((-1.5, 0.78, FLOOR_Z), (-1.5, 0.78, 1.3), 0.04, "M_Sub_Steel", seg=10)
ed.cyl((-1.5, 0.78, FLOOR_Z + 0.01), 0.18, 0.02, "M_Sub_Steel", seg=14)
for y in (0.62, 1.0):
    ed.seg((-0.92, y, FLOOR_Z), (-0.92, y, 1.0), 0.03, "M_Sub_Steel", seg=8)
    ed.cyl((-0.92, y, 1.02), 0.16, 0.05, "M_Sub_Fabric", seg=14)
    ed.cyl((-0.92, y, FLOOR_Z + 0.01), 0.15, 0.02, "M_Sub_Steel", seg=14)
for (x, y) in ((-1.6, 0.65), (-1.35, 0.9)):
    ed.cyl((x, y, 1.39), 0.04, 0.08, "M_Sub_Appliance", seg=10)
ed.finish("Kitchen_Stools", "Kitchen")
L((-1.3, 2.3, CEIL_Z), "Warm")
L((-1.4, 0.7, CEIL_Z), "Cool", mat="M_Sub_LightCool")

# =================================================================== D. SLEEPING (starboard)
for si, (y0, y1) in enumerate(((0.12, 2.02), (2.12, 3.9))):
    bk = B()
    for (zp, zm) in ((0.85, 0.9), (1.85, 1.9)):
        bk.boxr(1.45, 3.0, y0, y1, zp, zm, "M_Sub_HullDark")
    bk.boxr(1.45, 3.0, y0, y1, FLOOR_Z, 0.85, "M_Sub_HullDark")             # drawer base
    bk.boxr(1.45, 3.0, y0, y0 + 0.05, 0.85, 2.45, "M_Sub_HullDark")         # end boards
    bk.boxr(1.45, 3.0, y1 - 0.05, y1, 0.85, 2.45, "M_Sub_HullDark")
    frame = clip(bk.finish(f"Bunk_{si + 1}_Frame", "Sleeping"))
    mt = B()
    for (zb, lvl) in ((0.9, "Lower"), (1.9, "Upper")):
        mt.boxr(1.5, 3.0, y0 + 0.06, y1 - 0.06, zb, zb + 0.14, "M_Sub_Fabric")
        mt.boxr(1.48, 3.0, y0 + 0.6, y1 - 0.08, zb + 0.14, zb + 0.18, "M_Sub_Rubber")   # blanket
    mats = clip(mt.finish(f"Bunk_{si + 1}_Mattress", "Sleeping"))
    bd = B()
    for zb in (0.9, 1.9):
        bd.box((1.85, y0 + 0.28, zb + 0.2), (0.45, 0.32, 0.1), "M_Sub_Appliance")  # pillow
    for yy in (y0 + 0.02, y1 - 0.02):
        bd.boxr(1.43, 1.49, yy - 0.025, yy + 0.025, FLOOR_Z, 2.5, "M_Sub_Steel")   # front posts
    bd.seg((1.47, y0 + 0.05, 2.25), (1.47, y1 - 0.05, 2.25), 0.018, "M_Sub_Steel", seg=8)  # upper rail
    for k in range(2):                                                                    # drawers
        yd = y0 + 0.12 + k * (y1 - y0 - 0.2) / 2
        bd.boxr(1.43, 1.46, yd, yd + (y1 - y0 - 0.3) / 2, FLOOR_Z + 0.04, 0.82, "M_Sub_Metal")
        bd.box((1.42, yd + (y1 - y0 - 0.3) / 4, 0.72), (0.02, 0.18, 0.025), "M_Sub_Steel")
    for k in range(3):                                                                    # step rungs
        bd.seg((1.43, y1 - 0.2, 1.15 + k * 0.3), (1.43, y1 - 0.45, 1.15 + k * 0.3), 0.015, "M_Sub_Steel", seg=6)
    bd.finish(f"Bunk_{si + 1}_Details", "Sleeping")
    for zb, lvl in ((0.9, "L"), (1.9, "U")):
        LI.box((hull_x(y0 + 0.4, zb + 0.75, True) - 0.08, y0 + 0.4, zb + 0.75), (0.08, 0.14, 0.08), "M_Sub_LightWarm")
        empty(f"LP_Bunk_{si + 1}{lvl}", "Lights", (hull_x(y0 + 0.4, zb + 0.75, True) - 0.3, y0 + 0.45, zb + 0.6))
# personal lockers (4 small overhead compartments along the corridor wall, clear of head height)
pl = B()
pl.boxr(0.62, 0.98, 0.15, 1.55, 2.22, 2.88, "M_Sub_HullDark")
for k in range(4):
    yy = 0.18 + k * 0.345
    pl.boxr(0.98, 0.995, yy, yy + 0.32, 2.26, 2.84, "M_Sub_Metal")
    pl.box((1.0, yy + 0.27, 2.55), (0.02, 0.03, 0.1), "M_Sub_Steel")
    for v in range(3):
        pl.boxr(0.995, 1.0, yy + 0.06, yy + 0.26, 2.68 + v * 0.045, 2.70 + v * 0.045, "M_Sub_Rubber")
    pl.box((1.0, yy + 0.16, 2.36), (0.01, 0.12, 0.05), "M_Sub_Gauge")      # name plate
pl.finish("Lockers_Personal", "Sleeping")
L((1.0, 2.0, CEIL_Z), "Dim")

# =================================================================== C. EQUIPMENT & STORAGE (full width, -4.6..0)
sv = B()
for (y0, y1) in ((-4.45, -2.75), (-2.6, -0.9)):
    for zz in (0.68, 1.18, 1.68, 2.18):
        sv.boxr(-3.0, -1.4, y0, y1, zz, zz + 0.03, "M_Sub_Metal")
    for yy in (y0, y1):
        sv.boxr(-1.45, -1.4, yy - 0.025, yy + 0.025, FLOOR_Z, 2.6, "M_Sub_HullDark")
shelves = clip(sv.finish("Storage_Shelves", "Storage"))
it = B()
random.seed(9)
for (y0, y1) in ((-4.45, -2.75), (-2.6, -0.9)):
    for zz in (0.68, 1.18, 1.68, 2.18):
        y = y0 + 0.08
        while y < y1 - 0.25:
            wy = random.uniform(0.22, 0.45); wx = random.uniform(0.3, 0.5); hz = random.uniform(0.18, 0.4)
            xin = hull_x(y + wy / 2, zz + hz, True) - 0.05
            x1 = -1.48; x0 = max(-xin, x1 - wx)
            m = random.choice(("M_Sub_Crate", "M_Sub_HullDark", "M_Sub_Crate", "M_Sub_Rubber", "M_Sub_PaintRed"))
            if x0 < x1 - 0.1:
                it.boxr(x0, x1, y, y + wy, zz + 0.03, zz + 0.03 + hz, m)
            y += wy + random.uniform(0.03, 0.1)
# floor crates by the aft bulkhead
for (x0, y0, z0, s) in ((-1.4, -4.45, FLOOR_Z, 0.6), (-1.35, -4.4, FLOOR_Z + 0.6, 0.5), (-1.4, -3.75, FLOOR_Z, 0.5)):
    it.boxr(x0, x0 + s, y0, y0 + s, z0, z0 + s * 0.9, "M_Sub_Crate")
    it.boxr(x0 - 0.01, x0 + s + 0.01, y0 + 0.05, y0 + 0.1, z0, z0 + s * 0.9, "M_Sub_HullDark")
    it.boxr(x0 - 0.01, x0 + s + 0.01, y0 + s - 0.1, y0 + s - 0.05, z0, z0 + s * 0.9, "M_Sub_HullDark")
it.finish("Storage_Containers", "Storage")

# workbench + tool board on the partition (port, forward end)
wb = B()
wb.boxr(-3.0, -0.7, -0.7, -0.06, FLOOR_Z, 1.42, "M_Sub_HullDark")
wb.boxr(-3.0, -0.66, -0.74, -0.06, 1.42, 1.48, "M_Sub_Crate")
workbench = clip(wb.finish("Workbench", "Storage"))
tb = B()
tb.boxr(-1.95, -0.75, -0.11, -0.065, 1.65, 2.55, "M_Sub_Metal")
random.seed(12)
for k in range(9):
    x = -1.85 + k * 0.12
    L_ = random.uniform(0.18, 0.35)
    tb.boxr(x - 0.015, x + 0.015, -0.13, -0.11, 2.3 - L_, 2.3, random.choice(("M_Sub_Steel", "M_Sub_PaintRed", "M_Sub_PaintYellow")))
    tb.box((x, -0.12, 2.32), (0.05, 0.02, 0.05), "M_Sub_Steel")
tb.box((-1.3, -0.45, 1.55), (0.45, 0.3, 0.14), "M_Sub_PaintRed")          # repair kit
tb.box((-0.95, -0.4, 1.54), (0.2, 0.25, 0.12), "M_Sub_HullDark")
tb.cyl((-2.0, -0.35, 1.7), 0.09, 0.45, "M_Sub_Copper", seg=12)          # welding bottle
tb.finish("Tool_Board", "Storage")

# diving equipment rack (starboard, forward end)
dv = B()
dv.boxr(1.3, 3.0, -2.5, -0.95, FLOOR_Z, 0.68, "M_Sub_HullDark")
dv.boxr(1.6, 3.0, -2.5, -0.95, 2.0, 2.04, "M_Sub_Metal")
dvf = clip(dv.finish("Dive_Rack", "Storage"))
dg = B()
for k in range(4):                                                       # air tanks
    y = -2.35 + k * 0.38
    dg.cyl((1.75, y, 1.18), 0.13, 0.95, "M_Sub_PaintYellow", seg=16)
    dg.sphere((1.75, y, 1.66), 0.13, "M_Sub_PaintYellow", 14, 6, scale=(1, 1, 0.6))
    dg.cyl((1.75, y, 1.75), 0.035, 0.1, "M_Sub_Steel", seg=8)
    dg.torus((1.75, y, 1.3), 0.135, 0.015, "M_Sub_Rubber", seg=16, seg2=4)
dg.seg((1.55, -2.5, 1.45), (1.55, -0.95, 1.45), 0.02, "M_Sub_Steel", seg=8)   # retaining bar
for k in range(3):                                                       # helmets on the shelf
    y = -2.25 + k * 0.5
    dg.sphere((2.1, y, 2.2), 0.16, "M_Sub_HullDark", 16, 10)
    dg.cyl((1.97, y, 2.2), 0.09, 0.06, "M_Sub_Glass", dir=(1, 0, 0), seg=14)
for k in range(2):                                                       # fins leaning
    dg.box((1.42, -2.2 + k * 0.4, 0.95), (0.04, 0.22, 0.6), "M_Sub_Rubber", rot=(0, -12, 0))
dg.box((1.75, -0.7, 1.6), (0.12, 0.3, 0.25), "M_Sub_Appliance")         # first aid
dg.box((1.69, -0.7, 1.6), (0.01, 0.08, 0.02), "M_Sub_LightRed")
dg.box((1.69, -0.7, 1.6), (0.01, 0.02, 0.08), "M_Sub_LightRed")
dg.finish("Dive_Equipment", "Storage")
tc = B()                                                                  # red tool chest
tc.boxr(1.0, 1.5, -0.8, -0.12, FLOOR_Z, 1.45, "M_Sub_PaintRed")
for k in range(5):
    tc.boxr(0.985, 1.0, -0.76, -0.16, FLOOR_Z + 0.1 + k * 0.16, FLOOR_Z + 0.24 + k * 0.16, "M_Sub_PaintRed")
    tc.box((0.98, -0.46, FLOOR_Z + 0.2 + k * 0.16), (0.02, 0.3, 0.02), "M_Sub_Steel")
tc.finish("Tool_Chest", "Storage")

# secured weapon storage (starboard, aft end): cage with a hinged door
cg = B()
CX0, CY0, CY1, CZ1 = 1.25, -4.45, -2.65, 2.4
cg.boxr(CX0, 3.0, CY0, CY1, FLOOR_Z, FLOOR_Z + 0.05, "M_Sub_HullDark")
cg.boxr(CX0, 3.0, CY0, CY1, CZ1, CZ1 + 0.05, "M_Sub_HullDark")
cg.boxr(CX0, 3.0, CY1 - 0.04, CY1, FLOOR_Z, CZ1, "M_Sub_HullDark")
cage_shell = clip(cg.finish("Weapon_Cage_Frame", "Storage"))
cb = B()
for yy in (CY0 + 0.02, -4.0, -3.1, CY1 - 0.02):
    cb.boxr(CX0 - 0.03, CX0 + 0.03, yy - 0.03, yy + 0.03, FLOOR_Z, CZ1, "M_Sub_HullDark")
for (y0, y1) in ((CY0, -4.0), (-3.1, CY1)):
    y = y0 + 0.08
    while y < y1 - 0.04:
        cb.seg((CX0, y, FLOOR_Z + 0.05), (CX0, y, CZ1), 0.008, "M_Sub_Steel", seg=5); y += 0.09
    for zz in (FLOOR_Z + 0.1, 1.5, CZ1 - 0.05):
        cb.seg((CX0, y0, zz), (CX0, y1, zz), 0.012, "M_Sub_Steel", seg=5)
cb.box((CX0 - 0.04, -4.3, 2.1), (0.02, 0.24, 0.12), "M_Sub_Hazard")      # warning plate
cb.finish("Weapon_Cage_Bars", "Storage")
cd2 = B()
y = -3.98
while y < -3.12:
    cd2.seg((CX0 + 0.01, y, FLOOR_Z + 0.08), (CX0 + 0.01, y, CZ1 - 0.05), 0.008, "M_Sub_Steel", seg=5); y += 0.09
for zz in (FLOOR_Z + 0.08, 1.5, CZ1 - 0.05):
    cd2.seg((CX0 + 0.01, -4.0, zz), (CX0 + 0.01, -3.1, zz), 0.014, "M_Sub_HullDark", seg=5)
for yy in (-4.0, -3.1):
    cd2.seg((CX0 + 0.01, yy, FLOOR_Z + 0.08), (CX0 + 0.01, yy, CZ1 - 0.05), 0.016, "M_Sub_HullDark", seg=6)
cd2.box((CX0 - 0.03, -3.2, 1.4), (0.06, 0.1, 0.16), "M_Sub_PaintYellow")   # padlock box
cd2.finish("Weapon_Cage_Door", "Storage", pivot=(CX0 + 0.01, -4.0, 1.5))
wp = B()
for k in range(3):                                                         # harpoon guns in the rack
    y = -4.25 + k * 0.32
    wp.box((2.0, y, 1.3), (0.08, 0.06, 0.9), "M_Sub_HullDark")
    wp.cyl((2.0, y, 1.95), 0.025, 0.5, "M_Sub_Steel", seg=8)
    wp.cyl((2.0, y, 2.22), 0.012, 0.15, "M_Sub_Steel", seg=6, r2=0.002)
    wp.box((2.0, y - 0.05, 1.05), (0.06, 0.12, 0.2), "M_Sub_Rubber")
    wp.box((2.0, y + 0.03, 1.55), (0.05, 0.08, 0.1), "M_Sub_Rubber")
wp.boxr(1.75, 2.3, -4.4, -3.4, FLOOR_Z + 0.05, 0.85, "M_Sub_HullDark")    # rack base
for k in range(3):                                                         # ammo boxes
    wp.boxr(1.45, 1.85, -3.3 + k * 0.2, -3.12 + k * 0.2, FLOOR_Z + 0.05, FLOOR_Z + 0.3, "M_Sub_Crate")
    wp.boxr(1.45, 1.85, -3.3 + k * 0.2, -3.12 + k * 0.2, FLOOR_Z + 0.3, FLOOR_Z + 0.32, "M_Sub_PaintYellow")
wp.boxr(1.7, 2.4, -4.4, -2.75, 1.9, 1.93, "M_Sub_Metal")
for k in range(4):
    wp.box((2.0, -4.2 + k * 0.4, 2.0), (0.25, 0.3, 0.14), "M_Sub_Crate")
wp.finish("Weapons", "Storage")
L((-1.1, -2.5, CEIL_Z), "Cool", mat="M_Sub_LightCool")
L((1.1, -2.5, CEIL_Z), "Flicker", mat="M_Sub_LightCool")
L((0, -1.0, CEIL_Z), "Warm", cage=False)
L((0, 2.0, CEIL_Z), "Warm", cage=False)

# =================================================================== E. ENGINE ROOM (rear)
er = B()
for sx in (-1, 1):
    cx = sx * 1.05; cz = 1.2
    er.boxr(cx - 0.42, cx + 0.42, -8.9, -6.3, FLOOR_Z, 0.78, "M_Sub_HullDark")             # mount
    er.cyl((cx, -7.6, cz), 0.45, 2.3, "M_Sub_Hull", dir=(0, 1, 0), seg=24)                # motor housing
    for k in range(7):
        er.cyl((cx, -8.55 + k * 0.32, cz), 0.49, 0.06, "M_Sub_HullDark", dir=(0, 1, 0), seg=24)
    er.cyl((cx, -6.35, cz), 0.38, 0.2, "M_Sub_HullDark", dir=(0, 1, 0), seg=20)
    er.cyl((cx, -8.85, cz), 0.4, 0.2, "M_Sub_HullDark", dir=(0, 1, 0), seg=20)
    er.box((cx, -7.2, cz + 0.55), (0.4, 0.6, 0.22), "M_Sub_HullDark")                    # junction box
    er.box((cx + sx * 0.47, -7.6, cz), (0.06, 0.8, 0.5), "M_Sub_Metal")                  # maintenance panel
    for dy in (-0.35, 0.35):
        for dz in (-0.2, 0.2):
            er.cyl((cx + sx * 0.5, -7.6 + dy, cz + dz), 0.015, 0.02, "M_Sub_Steel", dir=(1, 0, 0), seg=6)
    er.box((cx + sx * 0.49, -7.6, cz + 0.32), (0.02, 0.3, 0.06), "M_Sub_Hazard")
    # drive shaft to the stern gland (leads out to the exterior engine pod)
    er.seg((cx, -8.95, cz), (sx * 1.4, -9.4, 1.0), 0.09, "M_Sub_Steel", seg=12)
    er.cyl((cx, -9.0, cz), 0.16, 0.06, "M_Sub_Steel", dir=(0, 1, 0), seg=16)
    er.cyl((sx * 1.4, -9.37, 1.0), 0.22, 0.1, "M_Sub_HullDark", dir=(0, 1, 0), seg=16)
engines_in = er.finish("Engine_Motors", "EngineRoom")
eb = B()
for sx in (-1, 1):                                                                          # battery banks
    eb.boxr(sx * 1.55, sx * 3.0, -6.1, -4.75, FLOOR_Z, 1.5, "M_Sub_HullDark")
    eb.boxr(sx * 1.55, sx * 3.0, -6.1, -4.75, 1.5, 1.55, "M_Sub_Metal")
batteries = clip(eb.finish("Battery_Banks", "EngineRoom"))
ed = B()
for sx in (-1, 1):
    for k in range(3):
        for j in range(2):
            ed.boxr(sx * 1.54, sx * 1.56, -6.05 + k * 0.44, -5.67 + k * 0.44, 0.7 + j * 0.4, 1.05 + j * 0.4, "M_Sub_Metal")
            ed.box((sx * 1.535, -5.86 + k * 0.44, 1.0 + j * 0.4), (0.01, 0.04, 0.03), "M_Sub_LightGreen" if (k + j) % 3 else "M_Sub_LightRed")
    # cable runs from junction boxes up into the overhead tray
    cx = sx * 1.05
    ed.pipe([(cx + sx * 0.1, -7.2, 1.86), (cx + sx * 0.1, -7.2, 2.4), (sx * 0.2, -7.2, 2.78)], 0.035, "M_Sub_Rubber", seg=8)
    ed.pipe([(cx - sx * 0.1, -7.0, 1.86), (cx - sx * 0.1, -7.0, 2.3), (sx * 0.1, -7.0, 2.78)], 0.03, "M_Sub_Rubber", seg=8)
    # coolant loop with valve and gauge
    xw = hull_x(-7.0, 1.6, True) - 0.2
    ed.pipe([(cx, -6.45, cz + 0.35), (cx, -6.45, 2.2), (sx * xw, -6.45, 2.2), (sx * xw, -8.6, 2.2), (cx, -8.6, 2.2), (cx, -8.6, cz + 0.35)],
            0.05, "M_Sub_Copper", seg=10)
    ed.torus((sx * xw, -7.5, 2.36), 0.11, 0.015, "M_Sub_PaintRed", seg=16, seg2=6)
    ed.seg((sx * xw, -7.5, 2.2), (sx * xw, -7.5, 2.36), 0.02, "M_Sub_Steel", seg=6)
    ed.cyl((sx * (xw - 0.06), -8.0, 2.2), 0.07, 0.03, "M_Sub_Gauge", dir=(sx * -1, 0, 0), seg=16)
    ed.torus((sx * (xw - 0.075), -8.0, 2.2), 0.07, 0.01, "M_Sub_Steel", dir=(1, 0, 0), seg=16, seg2=4)
# centre catwalk edges
for sx in (-1, 1):
    ed.boxr(sx * 0.5, sx * 0.56, -9.35, -4.72, FLOOR_Z, FLOOR_Z + 0.01, "M_Sub_Hazard")
ed.finish("Engine_Room_Details", "EngineRoom")
# main switchboard on the stern bulkhead with the propulsion screen
sb = B()
sb.boxr(-0.75, 0.75, -9.39, -9.15, FLOOR_Z, 2.35, "M_Sub_HullDark")
for k in range(6):
    sb.cyl((-0.5 + k * 0.2, -9.14, 1.15), 0.05, 0.02, "M_Sub_Gauge", dir=(0, 1, 0), seg=14)
    sb.box((-0.5 + k * 0.2, -9.14, 0.95), (0.04, 0.02, 0.08), "M_Sub_Steel")
    sb.box((-0.5 + k * 0.2, -9.14, 0.85), (0.03, 0.02, 0.03), "M_Sub_LightGreen" if k % 3 else "M_Sub_LightAmber")
sb.boxr(-0.4, 0.4, -9.15, -9.13, 1.5, 2.0, "M_Sub_Rubber")
sb.box((0.62, -9.08, 1.6), (0.06, 0.12, 0.3), "M_Sub_PaintRed")           # emergency cut-off lever
sb.seg((0.62, -9.04, 1.7), (0.62, -8.9, 1.9), 0.02, "M_Sub_PaintRed", seg=6)
sb.finish("Engine_Switchboard", "EngineRoom")
screen("Screen_Engine_Room", (0, -9.125, 1.75), Matrix.Rotation(math.pi, 4, "Z"), 0.74, 0.46, "M_Sub_Screen_Engine", "EngineRoom")
# hull-conforming maintenance panels
mp = B()
for (sx, y, z) in ((-1, -5.3, 2.1), (1, -8.0, 1.5), (-1, -8.2, 1.4), (1, -3.6, 2.6)):
    xh = hull_x(y, z, True)
    mp.boxr(sx * (xh - 0.04), sx * 3.0, y - 0.4, y + 0.4, z - 0.3, z + 0.3, "M_Sub_Metal")
mpo = clip(mp.finish("Maintenance_Panels", "EngineRoom"))
L((0, -5.6, CEIL_Z), "Red", mat="M_Sub_LightRed")
L((0, -8.3, CEIL_Z), "Red", mat="M_Sub_LightRed")
L((-1.1, -7.0, CEIL_Z), "Flicker")
L((1.1, -7.0, CEIL_Z), "Dim")

LI.finish("Light_Fixtures", "Lights")
