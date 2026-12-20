# Builds the jungle sun-temple board in Blender (bpy), renders a preview, exports FBX for Unity.
# Usage: python3 build_temple.py <texdir/> <out_png> <res_x> <samples> [fbx_path]
import sys, os, json, math, random
import bpy, bmesh
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import keepclear
from mathutils import Vector, Matrix, Euler

TEX = sys.argv[1]; OUTPNG = sys.argv[2]; RX = int(sys.argv[3]); SAMPLES = int(sys.argv[4])
FBX = sys.argv[5] if len(sys.argv) > 5 else None
L = json.load(open(TEX + 'layout.json'))
BW, BH = 16.0, 9.0
FW, FH = BW * L['margin'], BH * L['margin']
rnd = random.Random(7)
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene

def img(name, noncolor=False):
    im = bpy.data.images.load(TEX + name)
    if noncolor: im.colorspace_settings.name = 'Non-Color'
    return im
def material(name, albedo=None, normal=None, rough=0.85, nstrength=1.0, color=None):
    m = bpy.data.materials.new(name); m.use_nodes = True
    nt = m.node_tree; b = nt.nodes['Principled BSDF']
    if albedo:
        t = nt.nodes.new('ShaderNodeTexImage'); t.image = img(albedo)
        nt.links.new(t.outputs['Color'], b.inputs['Base Color'])
    if color: b.inputs['Base Color'].default_value = color
    b.inputs['Roughness'].default_value = rough
    if normal:
        tn = nt.nodes.new('ShaderNodeTexImage'); tn.image = img(normal, True)
        nm = nt.nodes.new('ShaderNodeNormalMap'); nm.inputs['Strength'].default_value = nstrength
        nt.links.new(tn.outputs['Color'], nm.inputs['Color']); nt.links.new(nm.outputs['Normal'], b.inputs['Normal'])
    return m, b
M_FLOOR, _ = material('TempleFloor', 'floor_albedo.png', 'floor_normal.png', 0.9)
M_STONE, _ = material('TempleStone', 'stone_albedo.png', 'stone_normal.png', 0.88)
M_MOSAIC, _ = material('TempleMosaic', 'mosaic_albedo.png', 'mosaic_normal.png', 0.45)
M_LEAF, _ = material('TempleLeaf', 'leaf_atlas.png', None, 0.5)
M_WATER, wb = material('TempleWater', None, None, 0.04, color=(0.03, 0.16, 0.17, 1))
_nt = M_WATER.node_tree; _nz = _nt.nodes.new('ShaderNodeTexNoise'); _nz.inputs['Scale'].default_value = 6.0
_bp = _nt.nodes.new('ShaderNodeBump'); _bp.inputs['Strength'].default_value = 0.25
_nt.links.new(_nz.outputs['Fac'], _bp.inputs['Height']); _nt.links.new(_bp.outputs['Normal'], wb.inputs['Normal'])

def new_obj(name, bm, mat):
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    ob = bpy.data.objects.new(name, me); scene.collection.objects.link(ob); me.materials.append(mat)
    return ob
def add_to(target, bm, m=None):
    if m: bm.transform(m)
    me = bpy.data.meshes.new('tmp'); bm.to_mesh(me); bm.free(); target.from_mesh(me); bpy.data.meshes.remove(me)
def floor_uv(bm):
    uvl = bm.loops.layers.uv.verify()
    for f in bm.faces:
        for lp in f.loops: lp[uvl].uv = ((lp.vert.co.x + FW / 2) / FW, (lp.vert.co.y + FH / 2) / FH)
def box_uv(bm, scale=1.0, off=(0, 0)):
    uvl = bm.loops.layers.uv.verify()
    for f in bm.faces:
        n = f.normal; ax = max(range(3), key=lambda i: abs(n[i]))
        for lp in f.loops:
            c = lp.vert.co
            u, v = (c.y, c.z) if ax == 0 else ((c.x, c.z) if ax == 1 else (c.x, c.y))
            lp[uvl].uv = (u * scale + off[0], v * scale + off[1])

stone_bm = bmesh.new(); mosaic_bm = bmesh.new(); water_bm = bmesh.new()
def box(target, x, y, z, sx, sy, sz, rotz=0.0, bev=0.03, jag=0.0, uvs=0.6, tilt=(0, 0), cuts=1):
    bm = bmesh.new(); bmesh.ops.create_cube(bm, size=1.0)
    if cuts: bmesh.ops.subdivide_edges(bm, edges=list(bm.edges), cuts=cuts, use_grid_fill=True)
    for v in bm.verts:
        v.co.x *= sx; v.co.y *= sy; v.co.z = (v.co.z + 0.5) * sz
        if jag and v.co.z > sz * 0.99: v.co.z -= rnd.random() * jag
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    if bev:
        try: bmesh.ops.bevel(bm, geom=list(bm.edges), offset=bev, segments=1, profile=0.6, affect='EDGES', clamp_overlap=True)
        except Exception: pass
    bmesh.ops.holes_fill(bm, edges=list(bm.edges), sides=0)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    box_uv(bm, uvs, (rnd.random(), rnd.random()))
    add_to(target, bm, Matrix.Translation((x, y, z)) @ Euler((tilt[0], tilt[1], rotz)).to_matrix().to_4x4())
def cyl(target, x, y, z, r, h, segs=32, uvs=0.6, rot=(0, 0, 0), r2=None):
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, segments=segs, radius1=r, radius2=r2 or r, depth=h)
    for v in bm.verts: v.co.z += h / 2
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    # cylindrical uv for sides, planar for caps
    uvl = bm.loops.layers.uv.verify()
    for f in bm.faces:
        for lp in f.loops:
            c = lp.vert.co
            if abs(f.normal.z) > 0.7: lp[uvl].uv = (c.x * uvs + 0.5, c.y * uvs + 0.5)
            else: lp[uvl].uv = ((math.atan2(c.y, c.x) / (2 * math.pi) + 0.5) * 2 * math.pi * r * uvs, c.z * uvs)
    add_to(target, bm, Matrix.Translation((x, y, z)) @ Euler(rot).to_matrix().to_4x4())

# ---------- floor
bm = bmesh.new(); bmesh.ops.create_grid(bm, x_segments=1, y_segments=1, size=0.5)
for v in bm.verts: v.co.x *= FW; v.co.y *= FH
floor_uv(bm); new_obj('Floor', bm, M_FLOOR)

# ---------- far-left: stepped temple platform with mosaic friezes and a standing sun disc
x0, y0 = -8.4, 4.15
for i in range(4):
    w = 3.7 - 0.72 * i; d = 2.5 - 0.5 * i; hh = 0.34
    cxp = x0 + w / 2; cyp = y0 - d / 2
    box(stone_bm, cxp, cyp, i * hh, w, d, hh, bev=0.03, uvs=0.5)
    # frieze on the front (-y) and right (+x) faces
    box(mosaic_bm, cxp, y0 - d - 0.012, i * hh + 0.07, w - 0.12, 0.03, hh - 0.14, bev=0.005, uvs=1.6, cuts=0)
    box(mosaic_bm, x0 + w + 0.012, cyp, i * hh + 0.07, 0.03, d - 0.12, hh - 0.14, bev=0.005, uvs=1.6, cuts=0)
# sun disc on top, leaning back so its face looks at the table
top_z = 4 * 0.34
cyl(stone_bm, -7.25, 3.4, top_z - 0.1, 0.7, 0.22, 48, 0.5, rot=(math.radians(55), 0, math.radians(-25)))
cyl(mosaic_bm, -7.25, 3.4, top_z - 0.1, 0.56, 0.26, 48, 0.8, rot=(math.radians(55), 0, math.radians(-25)))
# corner braziers on the first tier
for (bx, by) in [(-4.85, 2.1), (-8.2, 1.45)]:
    box(stone_bm, bx, by, 0, 0.5, 0.5, 0.55, bev=0.04, uvs=0.8)
    cyl(stone_bm, bx, by, 0.55, 0.3, 0.16, 16, 0.8, r2=0.36)
    cyl(mosaic_bm, bx, by, 0.12, 0.29, 0.16, 16, 2.0)

# ---------- far-right: stepped wall (behind the opponent's name and card piles), carved spout and a shallow pool
for i, x in enumerate([4.6 + 0.62 * k for k in range(6)]):
    tiers = 3 if i % 2 == 0 else 2
    for t in range(tiers):
        box(stone_bm, x, 4.45 - t * 0.0, t * 0.32, 0.6, 0.55 - t * 0.1, 0.32, bev=0.03, jag=0.05 if t == tiers - 1 else 0)
box(mosaic_bm, 6.15, 4.16, 0.08, 3.6, 0.03, 0.18, bev=0.005, uvs=1.6, cuts=0)
for j, y in enumerate([3.4 - 0.6 * k for k in range(5)]):
    for t in range(3 if j < 3 else 1 + (j % 2)):
        box(stone_bm, 7.85, y, t * 0.32, 0.6, 0.58, 0.32, bev=0.03, jag=0.05 if t == 2 else 0)
# pool: rim blocks around a sunken basin with water
px_, py_, pw, pd = 6.6, 2.05, 1.7, 1.45      # narrower and further right: the opponent's 1v1 card piles sit to its left
for (x, y, sx, sy) in [(px_, py_ + pd / 2, pw + 0.3, 0.3), (px_, py_ - pd / 2, pw + 0.3, 0.3),
                       (px_ - pw / 2, py_, 0.3, pd - 0.3), (px_ + pw / 2, py_, 0.3, pd - 0.3)]:
    box(stone_bm, x, y, 0, sx, sy, 0.24, bev=0.04)
box(mosaic_bm, px_, py_, -0.02, pw - 0.25, pd - 0.25, 0.04, bev=0, uvs=1.2, cuts=0)    # mosaic basin floor
bmw = bmesh.new(); bmesh.ops.create_grid(bmw, x_segments=1, y_segments=1, size=0.5)
for v in bmw.verts: v.co.x = v.co.x * (pw - 0.28) + px_; v.co.y = v.co.y * (pd - 0.28) + py_; v.co.z = 0.17
add_to(water_bm, bmw)
# spout: a stone block on the right wall leaning over the pool
box(stone_bm, 7.3, 2.05, 0.62, 0.7, 0.34, 0.28, bev=0.04)
box(mosaic_bm, 6.95, 2.05, 0.66, 0.04, 0.26, 0.2, bev=0.005, uvs=1.6, cuts=0)

# ---------- near-left: fallen carved stele along the near edge and broken pieces, around your card piles
box(stone_bm, -6.3, -4.45, 0, 2.5, 0.95, 0.32, rotz=0.03, bev=0.05, uvs=0.5, tilt=(0.03, -0.02))
box(mosaic_bm, -6.3, -4.45, 0.30, 2.2, 0.7, 0.04, rotz=0.03, bev=0.01, uvs=1.2, cuts=0, tilt=(0.03, -0.02))
box(stone_bm, -4.25, -4.05, 0, 0.75, 0.9, 0.3, rotz=0.5, bev=0.05, jag=0.08, tilt=(0.08, 0.1))
for i in range(10):
    s = 0.08 + rnd.random() * 0.2
    box(stone_bm, -8.6 + rnd.random() * 0.9, -4.6 + rnd.random() * 2.6, -s * 0.15, s * 1.3, s, s * 0.7, rnd.random() * 3, bev=s * 0.15, jag=s * 0.2)

# ---------- near-right: round stepped altar with a mosaic band
ax_, ay_ = 6.3, -3.0
cyl(stone_bm, ax_, ay_, 0, 1.15, 0.16, 48)
cyl(stone_bm, ax_, ay_, 0.16, 0.9, 0.42, 48)
cyl(mosaic_bm, ax_, ay_, 0.24, 0.915, 0.2, 48, 1.5)
cyl(stone_bm, ax_, ay_, 0.58, 0.62, 0.1, 40, r2=0.55)

# ---------- side pillars (mid-left / mid-right), low so the battlefield stays open
for (x, y) in [(-7.75, -0.6), (7.75, 0.4)]:
    box(stone_bm, x, y, 0, 0.75, 0.75, 0.2, bev=0.03)
    box(stone_bm, x, y, 0.2, 0.55, 0.55, 0.75, bev=0.03, jag=0.12)
    box(mosaic_bm, x, y, 0.55, 0.585, 0.585, 0.16, bev=0.005, uvs=1.6, cuts=0)

# ---------- loose pebbles along edges
for i in range(36):
    while True:
        x = (rnd.random() - 0.5) * BW * 1.04; y = (rnd.random() - 0.5) * BH * 1.04
        if max(abs(x) / (BW / 2), abs(y) / (BH / 2)) > 0.84: break
    s = 0.05 + rnd.random() * 0.08
    box(stone_bm, x, y, -s * 0.2, s * 1.3, s, s * 0.6, rnd.random() * 3, bev=s * 0.2)

for bm_, label_ in [(stone_bm, 'Masonry'), (mosaic_bm, 'Mosaic'), (water_bm, 'Water')]:
    keepclear.clear(bm_, label_)      # the card piles, the opponent's name and hand stay clear
bmesh.ops.dissolve_degenerate(stone_bm, dist=1e-4, edges=list(stone_bm.edges))
bmesh.ops.triangulate(stone_bm, faces=list(stone_bm.faces))
new_obj('Masonry', stone_bm, M_STONE)
new_obj('Mosaic', mosaic_bm, M_MOSAIC)
new_obj('Water', water_bm, M_WATER)

# ---------- plants: leaf meshes from the atlas (tiles 0-3 and 7 leaves, 4-6 petals)
leaf_bm = bmesh.new(); canopy_bm = bmesh.new()
def leaf(target, x, y, z, length, width, yaw, tile, pitch=0.0, roll=0.0, curl=0.0, fold=0.0, shape='lance'):
    bm = bmesh.new(); uvl = bm.loops.layers.uv.verify()
    n = 8; rows = []
    for i in range(n + 1):
        t = i / n
        if shape == 'heart': hw = width * (math.sin(math.pi * min(1, t * 1.25)) ** 0.7 if t < 0.8 else (1 - t) * 5 * 0.55) + 1e-4
        elif shape == 'petal': hw = width * math.sin(math.pi * t) ** 0.6 * (0.6 + 0.4 * t) + 1e-4
        else: hw = width * max(0.0, 1 - (2 * t - 1) ** 2) ** 0.75 * (1 - 0.25 * (2 * t - 1)) + 1e-4
        xx_ = t * length
        zz = curl * (t ** 2) * length * 0.4
        rows.append([bm.verts.new((xx_, s_ * hw, zz + fold * hw)) for s_ in (-1, 0, 1)])
        rows[-1][1].co.z = zz
    tx, ty = tile % 4, tile // 4
    def uv(v): return (tx * 0.25 + (v.co.x / length) * 0.25, 1 - (ty * 0.5 + (0.5 - v.co.y / (2.05 * width)) * 0.5))
    for i in range(n):
        for a, b in ((0, 1), (1, 2)):
            try: f = bm.faces.new((rows[i][a], rows[i + 1][a], rows[i + 1][b], rows[i][b]))
            except ValueError: continue
            for lp in f.loops: lp[uvl].uv = uv(lp.vert)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    for f in bm.faces:
        if f.normal.z < 0: f.normal_flip()
    add_to(target, bm, Matrix.Translation((x, y, z)) @ Euler((roll, -pitch, yaw), 'XYZ').to_matrix().to_4x4())

def plant(cx_, cy_, z0, size, kind, n=None):
    """kind: 'ear' big heart leaves, 'fern' long narrow fronds, 'flower' red/yellow blooms among leaves"""
    if kind == 'ear':
        for j in range(n or rnd.randint(6, 9)):
            a = rnd.random() * 6.283
            ln = size * (0.8 + rnd.random() * 0.5)
            leaf(leaf_bm, cx_ + math.cos(a) * 0.05, cy_ + math.sin(a) * 0.05, z0 + 0.05 + rnd.random() * 0.25 * size, ln, ln * 0.42,
                 a, rnd.choice([0, 1, 2, 3]), pitch=0.25 + rnd.random() * 0.45, curl=-0.5, fold=0.15, shape='heart')
    elif kind == 'fern':
        for j in range(n or rnd.randint(9, 14)):
            a = j / 11 * 6.283 + rnd.random() * 0.3
            ln = size * (0.8 + rnd.random() * 0.4)
            leaf(leaf_bm, cx_, cy_, z0 + 0.03, ln, ln * 0.13, a, rnd.choice([7, 2, 0]), pitch=0.5 + rnd.random() * 0.3, curl=-1.4, fold=0.2)
    elif kind == 'flower':
        plant(cx_, cy_, z0, size * 0.8, 'ear', 5)
        for k in range(rnd.randint(3, 6)):
            fx = cx_ + rnd.gauss(0, size * 0.3); fy = cy_ + rnd.gauss(0, size * 0.3); fz = z0 + size * (0.45 + rnd.random() * 0.25)
            tile = rnd.choice([4, 4, 4, 5, 6])
            for p in range(5):
                a = p / 5 * 6.283 + rnd.random() * 0.2
                leaf(leaf_bm, fx, fy, fz, size * 0.22, size * 0.08, a, tile, pitch=0.35, curl=-0.6, shape='petal')

# corner jungles (bigger toward the far corners), plants hugging the ruins, a few in floor cracks
for (x, y, s, k) in [(-4.6, 4.3, 0.9, 'ear'), (-4.9, 3.0, 0.7, 'flower'), (-6.4, 2.1, 0.8, 'fern'), (-8.6, 1.4, 1.0, 'ear'),
                     (-3.9, 4.6, 0.7, 'fern'), (-8.8, 3.6, 1.1, 'flower'),
                     (4.6, 4.8, 0.9, 'flower'), (4.3, 0.9, 0.7, 'fern'), (8.1, 1.2, 1.0, 'ear'), (8.8, 3.6, 1.2, 'ear'),
                     (5.9, 0.85, 0.6, 'fern'), (7.6, 4.6, 0.9, 'flower'),
                     (-8.7, -1.6, 1.0, 'ear'), (-8.5, -4.6, 0.9, 'flower'), (-3.8, -4.5, 0.7, 'fern'), (-8.9, -0.9, 0.7, 'fern'),
                     (8.5, -2.0, 1.0, 'flower'), (8.7, -4.0, 1.1, 'ear'), (5.0, -4.3, 0.7, 'fern'), (4.6, -3.6, 0.6, 'ear'),
                     (-3.3, 4.8, 0.6, 'fern'), (1.4, -4.75, 0.6, 'fern'), (6.9, 4.85, 0.5, 'ear')]:
    plant(x, y, 0.0, s * 1.25, k)
    if rnd.random() < 0.7: plant(x + rnd.gauss(0, 0.5), y + rnd.gauss(0, 0.4), 0.0, s * 0.9, rnd.choice(['ear', 'fern', 'flower']))
# plants on top of the temple tiers
plant(-5.7, 3.9, 1.02, 0.6, 'fern'); plant(-8.0, 2.4, 0.68, 0.7, 'flower')
# creeping vines along the far edge: small leaves in chains
for c in range(10):
    x = rnd.uniform(-8.5, 8.5); y = rnd.uniform(3.9, 4.9) if rnd.random() < 0.6 else rnd.uniform(-4.9, -4.2)
    ang = rnd.uniform(0, 6.283)
    for j in range(14):
        x += math.cos(ang) * 0.12; y += math.sin(ang) * 0.12; ang += rnd.gauss(0, 0.35)
        leaf(leaf_bm, x, y, 0.01 + j * 0.0005, 0.16, 0.06, ang + rnd.choice([1.3, -1.3]), rnd.choice([0, 1, 3]), curl=0.2, shape='heart')
# canopy overhead (out of the camera's view): only its dappled shadow reaches the table
to_light = Vector((-0.60, 0.58, 0.55)).normalized()
for i in range(220):
    # target shadow spot near the far-left and far edges, then lift the leaf toward the sun
    sx = rnd.uniform(-9, 2) if rnd.random() < 0.75 else rnd.uniform(3, 9)
    sy = rnd.uniform(1.0, 5.0) if sx < -2 else rnd.uniform(3.0, 5.5)
    z = rnd.uniform(6, 9)
    p = Vector((sx, sy, 0)) + to_light * (z / to_light.z)
    leaf(canopy_bm, p.x, p.y, z, rnd.uniform(0.9, 1.8), rnd.uniform(0.3, 0.6), rnd.uniform(0, 6.283), 0, pitch=rnd.uniform(-0.3, 0.3), shape='heart')
keepclear.clear(leaf_bm, 'Leaves')
leaves = new_obj('Leaves', leaf_bm, M_LEAF)
canopy = new_obj('CanopyShadow', canopy_bm, M_LEAF)
canopy.visible_camera = False; canopy.visible_glossy = False; canopy.visible_diffuse = False

# ---------- light, world, camera
sun_d = bpy.data.lights.new('Sun', 'SUN'); sun_d.energy = 4.6; sun_d.angle = math.radians(2.5)
sun_d.color = (1.0, 0.86, 0.66)
sun = bpy.data.objects.new('Sun', sun_d); scene.collection.objects.link(sun)
sun.rotation_euler = to_light.to_track_quat('Z', 'Y').to_euler()
world = bpy.data.worlds.new('W'); scene.world = world; world.use_nodes = True
bg = world.node_tree.nodes['Background']; bg.inputs['Color'].default_value = (0.55, 0.66, 0.80, 1); bg.inputs['Strength'].default_value = 0.5
TILT = math.radians(12); DIST = 20.0
cam_d = bpy.data.cameras.new('Cam'); cam_d.sensor_fit = 'HORIZONTAL'; cam_d.angle = 2 * math.atan(8.0 / DIST)
cam = bpy.data.objects.new('Cam', cam_d); scene.collection.objects.link(cam)
cam.location = (0, -DIST * math.sin(TILT), DIST * math.cos(TILT)); cam.rotation_euler = (TILT, 0, 0); scene.camera = cam
scene.render.resolution_x = RX; scene.render.resolution_y = RX * 9 // 16
scene.render.engine = 'CYCLES'; scene.cycles.device = 'CPU'; scene.cycles.samples = SAMPLES
scene.cycles.use_denoising = True; scene.cycles.max_bounces = 4
scene.view_settings.view_transform = 'AgX'; scene.view_settings.look = 'AgX - Medium High Contrast'
scene.render.filepath = OUTPNG; scene.render.image_settings.file_format = 'PNG'
if SAMPLES > 0:
    bpy.ops.render.render(write_still=True); print('rendered', OUTPNG)
if FBX:
    for ob in scene.objects: ob.select_set(ob.type == 'MESH')
    bpy.ops.export_scene.fbx(filepath=FBX, use_selection=True, object_types={'MESH'}, axis_forward='-Z', axis_up='Y',
                             apply_scale_options='FBX_SCALE_UNITS', bake_space_transform=True, use_mesh_modifiers=True,
                             mesh_smooth_type='FACE', path_mode='STRIP', embed_textures=False, add_leaf_bones=False)
    print('exported', FBX)
    for ob in scene.objects:
        if ob.type == 'MESH': print(ob.name, len(ob.data.polygons))
