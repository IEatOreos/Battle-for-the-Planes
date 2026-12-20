# Builds the overgrown courtyard board in Blender (bpy), renders a preview, exports FBX for Unity.
# Usage: python3 build_courtyard.py <texdir/> <out_png> <res_x> <samples> [fbx_path]
import sys, os, json, math, random
import bpy, bmesh
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import keepclear
from mathutils import Vector, Matrix, Euler, Quaternion

TEX = sys.argv[1]; OUTPNG = sys.argv[2]; RX = int(sys.argv[3]); SAMPLES = int(sys.argv[4])
FBX = sys.argv[5] if len(sys.argv) > 5 else None
L = json.load(open(TEX + 'layout.json'))
BW, BH = 16.0, 9.0
FW, FH = BW * L['margin'], BH * L['margin']
rnd = random.Random(42)

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene

def img(name, noncolor=False):
    im = bpy.data.images.load(TEX + name)
    if noncolor: im.colorspace_settings.name = 'Non-Color'
    return im

def material(name, albedo, normal=None, rough=0.85, nstrength=1.0):
    m = bpy.data.materials.new(name); m.use_nodes = True
    nt = m.node_tree; b = nt.nodes['Principled BSDF']
    t = nt.nodes.new('ShaderNodeTexImage'); t.image = img(albedo)
    nt.links.new(t.outputs['Color'], b.inputs['Base Color'])
    b.inputs['Roughness'].default_value = rough
    if normal:
        tn = nt.nodes.new('ShaderNodeTexImage'); tn.image = img(normal, True)
        nm = nt.nodes.new('ShaderNodeNormalMap'); nm.inputs['Strength'].default_value = nstrength
        nt.links.new(tn.outputs['Color'], nm.inputs['Color'])
        nt.links.new(nm.outputs['Normal'], b.inputs['Normal'])
    return m

M_FLOOR = material('CourtyardFloor', 'floor_albedo.png', 'floor_normal.png', 0.9, 1.0)
M_STONE = material('CourtyardStone', 'stone_albedo.png', 'stone_normal.png', 0.88, 0.8)
M_LEAF = material('CourtyardLeaf', 'leaf_atlas.png', None, 0.55)

def new_obj(name, bm, mat):
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    ob = bpy.data.objects.new(name, me); scene.collection.objects.link(ob)
    me.materials.append(mat)
    return ob

def floor_uv(bm):
    uvl = bm.loops.layers.uv.verify()
    for f in bm.faces:
        for lp in f.loops:
            co = lp.vert.co
            lp[uvl].uv = ((co.x + FW / 2) / FW, (co.y + FH / 2) / FH)

def box_uv(bm, scale=1.0, off=(0, 0)):
    uvl = bm.loops.layers.uv.verify()
    for f in bm.faces:
        n = f.normal; ax = max(range(3), key=lambda i: abs(n[i]))
        for lp in f.loops:
            c = lp.vert.co
            if ax == 0: u, v = c.y, c.z
            elif ax == 1: u, v = c.x, c.z
            else: u, v = c.x, c.y
            lp[uvl].uv = (u * scale + off[0], v * scale + off[1])

# ---------- floor (flat plane, all paving detail lives in its textures)
bm = bmesh.new()
bmesh.ops.create_grid(bm, x_segments=1, y_segments=1, size=0.5)
for v in bm.verts: v.co.x *= FW; v.co.y *= FH
floor_uv(bm)
floor = new_obj('Floor', bm, M_FLOOR)

# ---------- wedge ring: 24 raised, beveled blocks
def bevel_bm(bm, width, segs=2):
    bmesh.ops.bevel(bm, geom=list(bm.edges), offset=width, segments=segs, profile=0.6, affect='EDGES', clamp_overlap=True)

R0, R1, N1 = L['R0'], L['R1'], L['N1']
gap = 0.022
seg = 2 * math.pi / N1
bm_all = bmesh.new()
for k in range(N1):
    a0 = -math.pi - seg / 2 + k * seg; a1 = a0 + seg
    bm = bmesh.new()
    ri, ro = R0 + gap / 2, R1 - gap / 2
    pts = []
    n = 8
    for i in range(n + 1):
        a = a0 + (a1 - a0) * i / n
        da_o = gap / 2 / ro; a_o = min(max(a, a0 + da_o), a1 - da_o)
        pts.append((ro * math.cos(a_o), ro * math.sin(a_o)))
    for i in range(n, -1, -1):
        a = a0 + (a1 - a0) * i / n
        da_i = gap / 2 / ri; a_i = min(max(a, a0 + da_i), a1 - da_i)
        pts.append((ri * math.cos(a_i), ri * math.sin(a_i)))
    hgt = 0.09 + rnd.random() * 0.03
    if any(keepclear.in_piles(rr_ * math.cos(a0 + (a1 - a0) * j / 60), rr_ * math.sin(a0 + (a1 - a0) * j / 60))
           for j in range(61) for rr_ in (R0, (R0 + R1) / 2, R1)):
        hgt = 0.004      # a worn, sunken stone under a card pile
    vs = [bm.verts.new((x, y, 0)) for x, y in pts]
    face = bm.faces.new(vs)
    ext = bmesh.ops.extrude_face_region(bm, geom=[face])
    top = [e for e in ext['geom'] if isinstance(e, bmesh.types.BMVert)]
    tilt = (rnd.random() - 0.5) * 0.02
    for v in top: v.co.z = hgt + tilt * (v.co.x * math.cos(a0) + v.co.y * math.sin(a0)) * 0.3
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bevel_bm(bm, 0.018, 2)
    me = bpy.data.meshes.new('tmp'); bm.to_mesh(me); bm.free()
    bm_all.from_mesh(me); bpy.data.meshes.remove(me)
floor_uv(bm_all)
wedges = new_obj('WedgeRing', bm_all, M_FLOOR)

# ---------- masonry helpers (each returns a bmesh merged into one stone object)
stone_bm = bmesh.new()
def add_to(target, bm, mat_world=None):
    if mat_world: bm.transform(mat_world)
    me = bpy.data.meshes.new('tmp'); bm.to_mesh(me); bm.free()
    target.from_mesh(me); bpy.data.meshes.remove(me)

def block(x, y, z, sx, sy, sz, rotz=0.0, jag=0.0, bev=0.03, tiltx=0.0, tilty=0.0):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.subdivide_edges(bm, edges=list(bm.edges), cuts=2, use_grid_fill=True)
    for v in bm.verts:
        v.co.x *= sx; v.co.y *= sy; v.co.z = (v.co.z + 0.5) * sz
        if jag and v.co.z > sz * 0.99:
            v.co.z -= rnd.random() * jag
        # slight irregularity
        v.co.x += (rnd.random() - 0.5) * 0.02; v.co.y += (rnd.random() - 0.5) * 0.02
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    try: bevel_bm(bm, bev, 1)
    except Exception: pass
    bmesh.ops.holes_fill(bm, edges=list(bm.edges), sides=0)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    box_uv(bm, 0.6, (rnd.random(), rnd.random()))
    m = Matrix.Translation((x, y, z)) @ Euler((tiltx, tilty, rotz)).to_matrix().to_4x4()
    add_to(stone_bm, bm, m)

def column(x, y, r, hgt, broken=0.25, flutes=14, lying=False, rotz=0.0):
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, segments=flutes * 2, radius1=r, radius2=r * 0.97, depth=hgt)
    for v in bm.verts:
        ang = math.atan2(v.co.y, v.co.x); rr = math.hypot(v.co.x, v.co.y)
        if rr > 1e-4:
            k = 1 - 0.05 * (math.cos(ang * flutes) > 0)
            v.co.x *= k; v.co.y *= k
        v.co.z += hgt / 2
        if v.co.z > hgt * 0.99 and broken:
            v.co.z -= broken * hgt * (0.5 + 0.5 * math.sin(ang * 1.3 + rnd.random())) * rnd.random()
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    box_uv(bm, 0.6, (rnd.random(), rnd.random()))
    if lying:
        m = Matrix.Translation((x, y, r * 0.95)) @ Euler((0, math.pi / 2, rotz)).to_matrix().to_4x4() @ Matrix.Translation((0, 0, -hgt / 2))
    else:
        m = Matrix.Translation((x, y, 0)) @ Euler((0, 0, rotz)).to_matrix().to_4x4()
    add_to(stone_bm, bm, m)
    # plinth
    if not lying:
        block(x, y, 0, r * 2.5, r * 2.5, 0.12, rotz, bev=0.02)

def wall(x0, y0, dirx, diry, length, courses, top_drop, bw=0.55, bd=0.38, bh=0.26):
    """a broken wall run: courses of blocks, height falls off along the run"""
    rot = math.atan2(diry, dirx)
    n = int(length / bw)
    for c in range(courses):
        off = (c % 2) * bw / 2
        for i in range(n):
            t = (i * bw + off) / length
            if c >= courses * (1 - t * top_drop) - (rnd.random() < 0.25): continue
            px = x0 + dirx * (i * bw + off + bw / 2); py = y0 + diry * (i * bw + off + bw / 2)
            jag = 0.08 if c == int(courses * (1 - t * top_drop)) - 1 else 0
            block(px + (rnd.random() - 0.5) * 0.03, py + (rnd.random() - 0.5) * 0.03, c * bh + (0.006 if diry else 0.0) + rnd.random() * 0.004, bw * 0.97, bd, bh * 0.97,
                  rot + (rnd.random() - 0.5) * 0.04, jag=jag)

# far-left corner ruin: L-shaped wall, column stub, fallen drum, rubble
wall(-8.2, 3.75, 1, 0, 3.0, 6, 0.9)
wall(-7.55, 4.3, 0, -1, 2.4, 5, 0.95)
column(-4.6, 3.75, 0.34, 1.9, 0.3)
column(-5.8, 2.75, 0.30, 1.2, lying=True, rotz=0.5, broken=0)
# far-right corner ruin, set back behind the opponent's name and card piles
wall(8.2, 4.35, -1, 0, 2.8, 5, 0.9)
wall(7.55, 4.3, 0, -1, 2.8, 6, 0.9)
column(4.75, 4.55, 0.34, 1.4, 0.35)
column(6.0, 2.45, 0.28, 0.5, 0.2)
# near corners: low rubble only (keep the bottom open for the player's hand; your card piles sit just above the left one)
wall(-8.3, -4.4, 1, 0, 1.7, 2, 1.0)
wall(6.8, -4.0, 1, 0, 1.6, 2, 1.0)
# rubble and loose stones
def scatter_rubble(cx, cy, rad, n, smin, smax):
    for i in range(n):
        a = rnd.random() * 2 * math.pi; d = rad * math.sqrt(rnd.random())
        s = smin + rnd.random() * (smax - smin)
        block(cx + math.cos(a) * d, cy + math.sin(a) * d, -s * 0.15, s * (1 + rnd.random() * 0.6), s, s * 0.7,
              rnd.random() * 3, jag=s * 0.2, bev=s * 0.12, tiltx=(rnd.random() - 0.5) * 0.4, tilty=(rnd.random() - 0.5) * 0.4)
scatter_rubble(-6.0, 3.0, 1.2, 14, 0.08, 0.28)
scatter_rubble(6.4, 2.4, 0.9, 14, 0.08, 0.28)
scatter_rubble(-8.25, -3.1, 0.5, 8, 0.06, 0.2)
scatter_rubble(7.3, -3.6, 0.9, 8, 0.06, 0.2)
for i in range(40):   # pebbles along the edges
    while True:
        x = (rnd.random() - 0.5) * BW * 1.05; y = (rnd.random() - 0.5) * BH * 1.05
        e = max(abs(x) / (BW / 2), abs(y) / (BH / 2))
        if e > 0.82: break
    s = 0.04 + rnd.random() * 0.08
    block(x, y, -s * 0.2, s * 1.3, s, s * 0.6, rnd.random() * 3, bev=s * 0.2)
keepclear.clear(stone_bm, 'Masonry')      # the card piles, the opponent's name and hand stay clear
bmesh.ops.dissolve_degenerate(stone_bm, dist=1e-4, edges=list(stone_bm.edges))
bmesh.ops.triangulate(stone_bm, faces=list(stone_bm.faces))
bmesh.ops.recalc_face_normals(stone_bm, faces=stone_bm.faces)
masonry = new_obj('Masonry', stone_bm, M_STONE)

# ---------- leaves: shaped, slightly curled meshes using the atlas (4x2 tiles)
leaf_bm = bmesh.new()
def leaf(x, y, z, length, width, rot, tile, curl=0.0, pitch=0.0, roll=0.0):
    bm = bmesh.new(); uvl = bm.loops.layers.uv.verify()
    n = 7
    top, bot = [], []
    for i in range(n + 1):
        t = i / n; u = t * 2 - 1
        hw = width * max(0.0, 1 - u * u) ** 0.75 * (1 - 0.25 * u)
        zz = curl * u * u * length * 0.25
        top.append(bm.verts.new((u * length / 2, hw, zz + 0.004)))
        bot.append(bm.verts.new((u * length / 2, -hw, zz + 0.004)))
        mid = None
    mids = [bm.verts.new((((i / n) * 2 - 1) * length / 2, 0, curl * ((i / n) * 2 - 1) ** 2 * length * 0.25 + 0.012)) for i in range(n + 1)]
    tx, ty = tile % 4, tile // 4
    def uv(v):
        return (tx * 0.25 + (v.co.x / length + 0.5) * 0.25, 1 - (ty * 0.5 + (0.5 - v.co.y / (2.2 * width)) * 0.5))
    for i in range(n):
        for quad in ((top[i], top[i + 1], mids[i + 1], mids[i]), (mids[i], mids[i + 1], bot[i + 1], bot[i])):
            try: f = bm.faces.new(quad)
            except ValueError: continue
            for lp in f.loops: lp[uvl].uv = uv(lp.vert)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    for f in bm.faces:
        if f.normal.z < 0: f.normal_flip()
    m = Matrix.Translation((x, y, z)) @ Euler((roll, pitch, rot)).to_matrix().to_4x4()
    add_to(leaf_bm, bm, m)

def edge_point(min_e):
    while True:
        x = (rnd.random() - 0.5) * BW * 1.06; y = (rnd.random() - 0.5) * BH * 1.06
        e = (abs(x / (BW / 2)) ** 4 + abs(y / (BH / 2)) ** 4) ** 0.25
        if e > min_e + rnd.random() * (1 - min_e): return x, y

clusters = [edge_point(0.80) for _ in range(30)]
clusters += [(-4.2, 3.4), (5.0, 4.65), (-8.15, -2.3), (6.9, -3.1), (-3.2, 4.55), (1.9, -4.4), (-8.0, 0.6), (8.0, -0.4)]
zc = 0.0
for (cx_, cy_) in clusters:
    amber = rnd.random()
    for j in range(rnd.randint(10, 26)):
        x = cx_ + rnd.gauss(0, 0.32); y = cy_ + rnd.gauss(0, 0.26)
        ln = 0.18 + rnd.random() * 0.2
        tile = (4 + rnd.randrange(4)) if rnd.random() < 0.25 + 0.5 * amber else rnd.randrange(4)
        zc = (zc + 0.0035) % 0.05
        leaf(x, y, zc, ln, ln * (0.2 + 0.1 * rnd.random()), rnd.random() * 6.283, tile,
             curl=(rnd.random() - 0.3) * 0.5, pitch=(rnd.random() - 0.5) * 0.15, roll=(rnd.random() - 0.5) * 0.25)
# fern-like rosettes standing up near ruins and edges: leaves tilted upward around a centre
for (cx_, cy_) in [(-3.9, 4.2), (-7.0, 2.3), (-3.3, 4.7), (7.3, 2.0), (-8.25, -1.8), (7.6, -2.6), (-8.3, 2.6), (0.4, -4.6), (-8.0, -1.0), (8.1, 1.1), (-5.6, -4.6), (5.4, -4.4)]:
    nl = rnd.randint(7, 11)
    for j in range(nl):
        a = j / nl * 6.283 + rnd.random() * 0.4
        ln = 0.35 + rnd.random() * 0.25
        x = cx_ + math.cos(a) * ln * 0.45; y = cy_ + math.sin(a) * ln * 0.45
        leaf(x, y, 0.05 + ln * 0.15, ln, ln * 0.2, a, rnd.randrange(4), curl=-0.6, pitch=-0.35, roll=0)
keepclear.clear(leaf_bm, 'Leaves')
leaves = new_obj('Leaves', leaf_bm, M_LEAF)
for p in leaves.data.polygons: p.use_smooth = True

# ---------- light, world, camera
sun_d = bpy.data.lights.new('Sun', 'SUN'); sun_d.energy = 4.2; sun_d.angle = math.radians(3.0)
sun_d.color = (1.0, 0.95, 0.86)
sun = bpy.data.objects.new('Sun', sun_d); scene.collection.objects.link(sun)
to_light = Vector((-0.55, 0.62, 0.56)).normalized()
sun.rotation_euler = to_light.to_track_quat('Z', 'Y').to_euler()
world = bpy.data.worlds.new('W'); scene.world = world; world.use_nodes = True
bg = world.node_tree.nodes['Background']; bg.inputs['Color'].default_value = (0.55, 0.62, 0.72, 1); bg.inputs['Strength'].default_value = 0.55

TILT = math.radians(12); DIST = 20.0
cam_d = bpy.data.cameras.new('Cam'); cam_d.sensor_fit = 'HORIZONTAL'
cam_d.angle = 2 * math.atan(8.0 / DIST)
cam = bpy.data.objects.new('Cam', cam_d); scene.collection.objects.link(cam)
cam.location = (0, -DIST * math.sin(TILT), DIST * math.cos(TILT))
cam.rotation_euler = (TILT, 0, 0)
scene.camera = cam
scene.render.resolution_x = RX; scene.render.resolution_y = RX * 9 // 16
scene.render.engine = 'CYCLES'
scene.cycles.device = 'CPU'
scene.cycles.samples = SAMPLES
scene.cycles.use_denoising = True
scene.cycles.max_bounces = 4
scene.view_settings.view_transform = 'AgX'
scene.view_settings.look = 'AgX - Medium High Contrast'
scene.render.filepath = OUTPNG
scene.render.image_settings.file_format = 'PNG'
scene.render.threads_mode = 'AUTO'
if SAMPLES > 0:
    bpy.ops.render.render(write_still=True)
    print('rendered', OUTPNG)
if FBX:
    for ob in scene.objects: ob.select_set(ob.type == 'MESH')
    bpy.ops.export_scene.fbx(filepath=FBX, use_selection=True, object_types={'MESH'}, axis_forward='-Z', axis_up='Y',
                             apply_scale_options='FBX_SCALE_UNITS', bake_space_transform=True, use_mesh_modifiers=True,
                             mesh_smooth_type='FACE', path_mode='STRIP', embed_textures=False, add_leaf_bones=False)
    print('exported', FBX)
    for ob in scene.objects:
        if ob.type == 'MESH': print(ob.name, len(ob.data.polygons))
