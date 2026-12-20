# Builds one of the four "realm" boards in Blender (bpy), renders a preview and exports FBX for Unity:
#   astral - Astral Observatory      frost - Frostbound Keep
#   ember  - Emberforge Caldera      crypt - Moonlit Crypt
# Usage: python3 build_realm.py <theme> <texdir/> <out_png> <res_x> <samples> [fbx_path|-] ["x,y,z,tx,ty,tz,lens"]
# The last argument swaps the table camera for a cinematic one (position, look-at point, lens in mm), for menu backgrounds.
# Also writes <texdir>/lights.json: the board's sun, ambient and small lights, for Playmats.cs.
import sys, os, json, math, random
import bpy, bmesh
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import keepclear
from mathutils import Vector, Matrix, Euler

THEME = sys.argv[1]; TEX = sys.argv[2]; OUTPNG = sys.argv[3]; RX = int(sys.argv[4]); SAMPLES = int(sys.argv[5])
FBX = sys.argv[6] if len(sys.argv) > 6 and sys.argv[6] != '-' else None
L = json.load(open(TEX + 'layout.json'))
BW, BH = 16.0, 9.0
FW, FH = BW * L['margin'], BH * L['margin']
rnd = random.Random(7)
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene

LOOK = {
    # sun direction (toward the light), colour, strength; sky colour, strength; glow colours A and B
    'astral': dict(sun=(-0.50, 0.50, 0.70), sun_col=(0.62, 0.72, 1.0), sun_e=2.6, sky=(0.10, 0.14, 0.36), sky_e=0.55,
                   glow_a=(0.20, 0.95, 0.86), glow_b=(0.75, 0.85, 1.0), water=(0.02, 0.05, 0.14), metal=(0.86, 0.66, 0.30), floor_rough=0.32),
    'frost':  dict(sun=(-0.62, 0.40, 0.50), sun_col=(1.0, 0.93, 0.86), sun_e=3.4, sky=(0.50, 0.66, 0.92), sky_e=0.75,
                   glow_a=(0.45, 0.85, 1.0), glow_b=(1.0, 0.55, 0.15), water=(0.30, 0.52, 0.66), metal=(0.62, 0.68, 0.76), floor_rough=0.7),
    'ember':  dict(sun=(-0.55, 0.45, 0.62), sun_col=(1.0, 0.62, 0.40), sun_e=1.7, sky=(0.30, 0.10, 0.07), sky_e=0.55,
                   glow_a=(1.0, 0.42, 0.06), glow_b=(1.0, 0.80, 0.30), water=(0.9, 0.3, 0.05), metal=(0.30, 0.27, 0.26), floor_rough=0.8),
    'crypt':  dict(sun=(0.52, 0.48, 0.66), sun_col=(0.62, 0.72, 1.0), sun_e=2.2, sky=(0.10, 0.11, 0.24), sky_e=0.6,
                   glow_a=(1.0, 0.62, 0.22), glow_b=(0.62, 0.42, 1.0), water=(0.03, 0.06, 0.08), metal=(0.20, 0.20, 0.23), floor_rough=0.85),
}[THEME]
to_light = Vector(LOOK['sun']).normalized()
point_lights = []          # (x, y, z, colour, intensity, range) in board metres, also sent to Unity

def img(name, noncolor=False):
    im = bpy.data.images.load(TEX + name)
    if noncolor: im.colorspace_settings.name = 'Non-Color'
    return im
def material(name, albedo=None, normal=None, rough=0.85, nstrength=1.0, color=None, emission=None, estrength=1.0, metallic=0.0, emission_tex=None):
    m = bpy.data.materials.new(name); m.use_nodes = True
    nt = m.node_tree; b = nt.nodes['Principled BSDF']
    if albedo:
        t = nt.nodes.new('ShaderNodeTexImage'); t.image = img(albedo)
        nt.links.new(t.outputs['Color'], b.inputs['Base Color'])
    if color: b.inputs['Base Color'].default_value = (*color, 1)
    b.inputs['Roughness'].default_value = rough
    b.inputs['Metallic'].default_value = metallic
    if normal:
        tn = nt.nodes.new('ShaderNodeTexImage'); tn.image = img(normal, True)
        nm = nt.nodes.new('ShaderNodeNormalMap'); nm.inputs['Strength'].default_value = nstrength
        nt.links.new(tn.outputs['Color'], nm.inputs['Color']); nt.links.new(nm.outputs['Normal'], b.inputs['Normal'])
    if emission:
        b.inputs['Emission Color'].default_value = (*emission, 1); b.inputs['Emission Strength'].default_value = estrength
    if emission_tex:
        te = nt.nodes.new('ShaderNodeTexImage'); te.image = img(emission_tex)
        nt.links.new(te.outputs['Color'], b.inputs['Emission Color']); b.inputs['Emission Strength'].default_value = estrength
    return m
M_FLOOR = material('Floor', 'floor_albedo.png', 'floor_normal.png', LOOK['floor_rough'], emission_tex='floor_emission.png',
                   estrength={'astral': 3.0, 'frost': 1.2, 'ember': 4.0, 'crypt': 2.5}[THEME])
M_STONE = material('Stone', 'stone_albedo.png', 'stone_normal.png', 0.5 if THEME == 'astral' else 0.88)
M_ACCENT = material('Accent', 'mosaic_albedo.png', 'mosaic_normal.png', {'astral': 0.3, 'frost': 0.6, 'ember': 0.12, 'crypt': 0.5}[THEME])
M_LEAF = material('Leaf', 'leaf_atlas.png', None, 0.5)
M_WATER = material('Water', None, None, 0.05, color=LOOK['water'],
                   emission=LOOK['water'] if THEME == 'ember' else None, estrength=2.2)
M_METAL = material('Metal', None, None, 0.32, color=LOOK['metal'], metallic=1.0)
GLOW_E = {'astral': 2.4, 'frost': 0.9, 'ember': 2.2, 'crypt': 2.6}[THEME]
M_GLOWA = material('GlowA', None, None, 0.12 if THEME == 'frost' else 0.3, color=LOOK['glow_a'], emission=LOOK['glow_a'], estrength=GLOW_E)
M_GLOWB = material('GlowB', None, None, 0.3, color=LOOK['glow_b'], emission=LOOK['glow_b'], estrength=2.4)

def new_obj(name, bm, mat):
    if len(bm.verts) == 0: bm.free(); return None
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    ob = bpy.data.objects.new(name, me); scene.collection.objects.link(ob); me.materials.append(mat)
    return ob
def add_to(target, bm, m=None):
    if m: bm.transform(m)
    me = bpy.data.meshes.new('tmp'); bm.to_mesh(me); bm.free(); target.from_mesh(me); bpy.data.meshes.remove(me)
def box_uv(bm, scale=1.0, off=(0, 0)):
    uvl = bm.loops.layers.uv.verify()
    for f in bm.faces:
        n = f.normal; ax = max(range(3), key=lambda i: abs(n[i]))
        for lp in f.loops:
            c = lp.vert.co
            u, v = (c.y, c.z) if ax == 0 else ((c.x, c.z) if ax == 1 else (c.x, c.y))
            lp[uvl].uv = (u * scale + off[0], v * scale + off[1])

G = {k: bmesh.new() for k in ('stone', 'accent', 'water', 'metal', 'glowa', 'glowb', 'leaf', 'canopy')}
def xf(x, y, z, rot=(0, 0, 0)): return Matrix.Translation((x, y, z)) @ Euler(rot).to_matrix().to_4x4()
def box(g, x, y, z, sx, sy, sz, rotz=0.0, bev=0.03, jag=0.0, uvs=0.6, tilt=(0, 0), cuts=1):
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
    add_to(G[g], bm, xf(x, y, z, (tilt[0], tilt[1], rotz)))
def cyl(g, x, y, z, r, h, segs=32, uvs=0.6, rot=(0, 0, 0), r2=None):
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, segments=segs, radius1=r, radius2=r if r2 is None else r2, depth=h)
    for v in bm.verts: v.co.z += h / 2
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    uvl = bm.loops.layers.uv.verify()
    for f in bm.faces:
        for lp in f.loops:
            c = lp.vert.co
            if abs(f.normal.z) > 0.7: lp[uvl].uv = (c.x * uvs + 0.5, c.y * uvs + 0.5)
            else: lp[uvl].uv = ((math.atan2(c.y, c.x) / (2 * math.pi) + 0.5) * 2 * math.pi * r * uvs, c.z * uvs)
    add_to(G[g], bm, xf(x, y, z, rot))
def shard(g, x, y, z, r, h, sides=6, lean=(0.0, 0.0), rotz=0.0, tip=0.3):
    """a crystal: a faceted column that narrows to a point"""
    cyl(g, x, y, z, r, h * (1 - tip), sides, 0.8, (lean[0], lean[1], rotz), r * 0.82)
    m = xf(x, y, z, (lean[0], lean[1], rotz)) @ Matrix.Translation((0, 0, h * (1 - tip)))
    bm = bmesh.new(); bmesh.ops.create_cone(bm, cap_ends=True, segments=sides, radius1=r * 0.82, radius2=0.0, depth=h * tip)
    for v in bm.verts: v.co.z += h * tip / 2
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces); box_uv(bm, 0.8)
    add_to(G[g], bm, m)
def mound(g, x, y, z, rx, ry, h, uvs=0.4):
    """a soft heap (snow drift, ash pile, earth)"""
    bm = bmesh.new(); bmesh.ops.create_icosphere(bm, subdivisions=3, radius=1.0)
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if v.co.z < -0.02], context='VERTS')
    for v in bm.verts:
        k = 1 + (rnd.random() - 0.5) * 0.10
        v.co.x *= rx * k; v.co.y *= ry * k; v.co.z *= h
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces); box_uv(bm, uvs, (rnd.random(), rnd.random()))
    for f in bm.faces: f.smooth = True
    add_to(G[g], bm, xf(x, y, z))
def ball(g, x, y, z, r, squash=1.0):
    bm = bmesh.new(); bmesh.ops.create_icosphere(bm, subdivisions=3, radius=r)
    for v in bm.verts: v.co.z *= squash
    box_uv(bm, 0.8)
    for f in bm.faces: f.smooth = True
    add_to(G[g], bm, xf(x, y, z))
def torus(g, x, y, z, R, r, rot=(0, 0, 0), segs=48, ring=10):
    bm = bmesh.new(); verts = []
    for i in range(segs):
        a = i / segs * 2 * math.pi
        verts.append([bm.verts.new(((R + r * math.cos(b)) * math.cos(a), (R + r * math.cos(b)) * math.sin(a), r * math.sin(b)))
                      for b in [j / ring * 2 * math.pi for j in range(ring)]])
    for i in range(segs):
        for j in range(ring):
            f = bm.faces.new((verts[i][j], verts[(i + 1) % segs][j], verts[(i + 1) % segs][(j + 1) % ring], verts[i][(j + 1) % ring]))
            f.smooth = True
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces); box_uv(bm, 0.8)
    add_to(G[g], bm, xf(x, y, z, rot))
def light(x, y, z, colour, intensity, rng):
    point_lights.append((x, y, z, colour, intensity, rng))
def leaf(g, x, y, z, length, width, yaw, tile, pitch=0.0, roll=0.0, curl=0.0, fold=0.0, shape='lance'):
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
    add_to(G[g], bm, Matrix.Translation((x, y, z)) @ Euler((roll, -pitch, yaw), 'XYZ').to_matrix().to_4x4())
def plant(cx_, cy_, z0, size, kind, n=None):
    """'ear' broad leaves, 'fern' long narrow fronds (pine boughs on the frost board), 'flower' blooms among leaves"""
    if kind == 'ear':
        for j in range(n or rnd.randint(6, 9)):
            a = rnd.random() * 6.283; ln = size * (0.8 + rnd.random() * 0.5)
            leaf('leaf', cx_ + math.cos(a) * 0.05, cy_ + math.sin(a) * 0.05, z0 + 0.05 + rnd.random() * 0.25 * size, ln, ln * 0.42,
                 a, rnd.choice([0, 1, 2, 3]), pitch=0.25 + rnd.random() * 0.45, curl=-0.5, fold=0.15, shape='heart')
    elif kind == 'fern':
        for j in range(n or rnd.randint(9, 14)):
            a = j / 11 * 6.283 + rnd.random() * 0.3; ln = size * (0.8 + rnd.random() * 0.4)
            leaf('leaf', cx_, cy_, z0 + 0.03, ln, ln * 0.13, a, rnd.choice([7, 2, 0]), pitch=0.5 + rnd.random() * 0.3, curl=-1.4, fold=0.2)
    elif kind == 'flower':
        plant(cx_, cy_, z0, size * 0.8, 'ear', 5)
        for k in range(rnd.randint(3, 6)):
            fx = cx_ + rnd.gauss(0, size * 0.3); fy = cy_ + rnd.gauss(0, size * 0.3); fz = z0 + size * (0.45 + rnd.random() * 0.25)
            tile = rnd.choice([4, 4, 5, 6])
            for p in range(5):
                a = p / 5 * 6.283 + rnd.random() * 0.2
                leaf('leaf', fx, fy, fz, size * 0.22, size * 0.08, a, tile, pitch=0.35, curl=-0.6, shape='petal')
def vines(count, tiles=(0, 1, 3)):
    for c in range(count):
        x = rnd.uniform(-8.5, 8.5); y = rnd.uniform(3.9, 4.9) if rnd.random() < 0.6 else rnd.uniform(-4.9, -4.2)
        ang = rnd.uniform(0, 6.283)
        for j in range(14):
            x += math.cos(ang) * 0.12; y += math.sin(ang) * 0.12; ang += rnd.gauss(0, 0.35)
            leaf('leaf', x, y, 0.01 + j * 0.0005, 0.16, 0.06, ang + rnd.choice([1.3, -1.3]), rnd.choice(tiles), curl=0.2, shape='heart')
def rubble(g, count, smin=0.05, smax=0.13, rim=0.84):
    for i in range(count):
        while True:
            x = (rnd.random() - 0.5) * BW * 1.04; y = (rnd.random() - 0.5) * BH * 1.04
            if max(abs(x) / (BW / 2), abs(y) / (BH / 2)) > rim: break
        s = smin + rnd.random() * (smax - smin)
        box(g, x, y, -s * 0.2, s * 1.3, s, s * 0.6, rnd.random() * 3, bev=s * 0.2)
def candle(x, y, z, h=0.22, r=0.035):
    cyl('accent' if THEME == 'crypt' else 'stone', x, y, z, r, h, 10, 2.0)
    shard('glowa', x, y, z + h + 0.01, r * 0.55, 0.07, 6, tip=0.7)
def brazier(x, y, z, glow='glowa', r=0.34, power=2.2):
    box('stone', x, y, z, 0.5, 0.5, 0.5, bev=0.04, uvs=0.8)
    cyl('metal', x, y, z + 0.5, r * 0.85, 0.16, 16, 0.8, r2=r)
    ball(glow, x, y, z + 0.63, r * 0.78, 0.35)
    light(x, y, z + 1.0, LOOK['glow_a' if glow == 'glowa' else 'glow_b'], power, 5.5)

# ---------- floor
bm = bmesh.new(); bmesh.ops.create_grid(bm, x_segments=1, y_segments=1, size=0.5)
for v in bm.verts: v.co.x *= FW; v.co.y *= FH
uvl = bm.loops.layers.uv.verify()
for f in bm.faces:
    for lp in f.loops: lp[uvl].uv = ((lp.vert.co.x + FW / 2) / FW, (lp.vert.co.y + FH / 2) / FH)
new_obj('Floor', bm, M_FLOOR)

# =================================================================== ASTRAL OBSERVATORY
if THEME == 'astral':
    # far-left: a round dais with an armillary sphere (tilted brass rings around a glowing core)
    ax_, ay_ = -6.9, 3.2
    cyl('stone', ax_, ay_, 0, 1.55, 0.16, 48); cyl('stone', ax_, ay_, 0.16, 1.25, 0.16, 48)
    cyl('accent', ax_, ay_, 0.18, 1.262, 0.10, 48, 1.4)
    cyl('stone', ax_, ay_, 0.32, 0.34, 0.5, 8, r2=0.24); cyl('metal', ax_, ay_, 0.82, 0.3, 0.06, 24)
    cz = 1.55
    for R_, rot in [(0.78, (0.0, 0.0, 0.0)), (0.74, (math.radians(90), 0, math.radians(30))), (0.70, (math.radians(62), 0, math.radians(-50))),
                    (0.60, (math.radians(28), math.radians(20), 0))]:
        torus('metal', ax_, ay_, cz, R_, 0.03, rot)
    cyl('metal', ax_, ay_, 0.86, 0.035, cz - 0.86 - 0.2, 8)
    ball('glowa', ax_, ay_, cz, 0.2); light(ax_, ay_, cz + 0.3, LOOK['glow_a'], 2.4, 6.5)
    # far-right: a low balustrade (behind the opponent's name) and a brass telescope on a stone drum
    for i in range(7):
        x = 4.5 + 0.6 * i
        box('stone', x, 4.32, 0, 0.22, 0.22, 0.62, bev=0.03); ball('metal', x, 4.32, 0.7, 0.09)
    box('stone', 6.3, 4.32, 0.5, 3.8, 0.16, 0.1, bev=0.02); box('stone', 6.3, 4.32, 0, 3.8, 0.3, 0.08, bev=0.02)
    for j in range(4):
        y = 3.5 - 0.62 * j
        box('stone', 8.05, y, 0, 0.22, 0.22, 0.62, bev=0.03); ball('metal', 8.05, y, 0.7, 0.09)
    box('stone', 8.05, 2.6, 0.5, 0.16, 2.6, 0.1, bev=0.02)
    tx_, ty_ = 6.5, 2.5
    cyl('stone', tx_, ty_, 0, 0.62, 0.3, 32); cyl('accent', tx_, ty_, 0.1, 0.63, 0.12, 32, 1.4)
    cyl('metal', tx_, ty_, 0.3, 0.07, 0.6, 10)
    trot = (math.radians(-58), 0, math.radians(-95))      # aimed to the right, so it never crosses the opponent's name
    cyl('metal', tx_, ty_, 0.95, 0.15, 1.3, 20, rot=trot, r2=0.11)
    m = xf(tx_, ty_, 0.95, trot)
    p = m @ Vector((0, 0, 1.3)); cyl('metal', p.x, p.y, p.z, 0.17, 0.07, 20, rot=trot)
    p = m @ Vector((0, 0, -0.5)); cyl('metal', p.x, p.y, p.z, 0.08, 0.5, 14, rot=trot)
    # near-left: star-chart lectern against the left edge (your card piles sit beside it), scattered crystals
    box('stone', -8.25, -2.05, 0, 1.3, 0.9, 0.5, rotz=1.67, bev=0.04); box('accent', -8.25, -2.05, 0.5, 1.15, 0.75, 0.05, rotz=1.67, bev=0.01, uvs=1.2, cuts=0, tilt=(0.12, 0))
    for (x, y, s, g) in [(-8.1, -3.9, 1.0, 'glowa'), (-7.7, -4.3, 0.7, 'glowa'), (-8.4, -3.3, 0.55, 'glowb'), (-4.9, -4.3, 0.6, 'glowa'),
                         (7.9, -3.9, 1.0, 'glowa'), (8.3, -3.3, 0.7, 'glowb'), (7.4, -4.4, 0.6, 'glowa'), (5.2, -4.4, 0.45, 'glowb'),
                         (-8.5, 0.9, 0.6, 'glowb'), (8.5, -0.6, 0.6, 'glowa'), (4.6, 4.7, 0.5, 'glowa'), (-4.6, 4.5, 0.5, 'glowb')]:
        shard(g, x, y, -0.05, 0.16 * s, 0.95 * s, 6, (rnd.uniform(-0.25, 0.25), rnd.uniform(-0.25, 0.25)), rnd.random() * 3)
        for k in range(3):
            a = rnd.random() * 6.283
            shard(g, x + math.cos(a) * 0.22 * s, y + math.sin(a) * 0.22 * s, -0.05, 0.09 * s, (0.35 + rnd.random() * 0.3) * s, 6,
                  (math.sin(a) * 0.5, -math.cos(a) * 0.5), rnd.random() * 3)
    light(-8.0, -3.9, 0.9, LOOK['glow_a'], 1.6, 5.0); light(7.9, -3.8, 0.9, LOOK['glow_a'], 1.6, 5.0)
    # near-right: orrery - a brass disc with small planets on arms
    ox_, oy_ = 6.4, -3.0
    cyl('stone', ox_, oy_, 0, 1.0, 0.14, 40); cyl('metal', ox_, oy_, 0.14, 0.82, 0.04, 40); cyl('metal', ox_, oy_, 0.18, 0.05, 0.55, 10)
    ball('glowb', ox_, oy_, 0.85, 0.16); light(ox_, oy_, 1.2, LOOK['glow_b'], 1.4, 4.5)
    for k, (R_, pr) in enumerate([(0.36, 0.06), (0.56, 0.09), (0.74, 0.07)]):
        a = 0.9 + k * 2.1
        box('metal', ox_ + math.cos(a) * R_ / 2, oy_ + math.sin(a) * R_ / 2, 0.42 + k * 0.1, R_, 0.025, 0.025, rotz=a, bev=0, cuts=0)
        ball('metal', ox_ + math.cos(a) * R_, oy_ + math.sin(a) * R_, 0.44 + k * 0.1, pr)
    # side plinths with star-enamel bands
    for (x, y) in [(-7.8, -0.6), (7.8, 0.6)]:
        box('stone', x, y, 0, 0.75, 0.75, 0.2, bev=0.03); box('stone', x, y, 0.2, 0.55, 0.55, 0.7, bev=0.03)
        box('accent', x, y, 0.5, 0.585, 0.585, 0.18, bev=0.005, uvs=1.6, cuts=0); ball('metal', x, y, 1.02, 0.17)
    for (x, y, s, k) in [(-4.4, 4.4, 0.7, 'flower'), (-8.7, 1.9, 0.7, 'fern'), (8.6, 4.5, 0.9, 'flower'), (4.0, -4.5, 0.6, 'fern'),
                         (-3.6, -4.6, 0.6, 'flower'), (8.7, 1.6, 0.7, 'ear'), (-8.8, 4.6, 1.0, 'ear'), (-5.3, 2.4, 0.6, 'flower')]:
        plant(x, y, 0.0, s * 1.1, k)
    vines(6)
# =================================================================== FROSTBOUND KEEP
elif THEME == 'frost':
    # far-left: the corner of a ruined keep wall, capped with snow
    for i in range(6):
        x = -8.5 + 0.66 * i; tiers = 4 - (i // 2) if i < 5 else 1
        for t in range(tiers):
            box('stone', x, 4.0, t * 0.36, 0.64, 0.6, 0.36, bev=0.03, jag=0.07 if t == tiers - 1 else 0)
        mound('accent', x, 4.0, tiers * 0.36 - 0.05, 0.36, 0.34, 0.16)
    for j in range(4):
        y = 3.35 - 0.64 * j; tiers = 3 - j // 2
        for t in range(tiers):
            box('stone', -8.5, y, t * 0.36, 0.6, 0.62, 0.36, bev=0.03, jag=0.07 if t == tiers - 1 else 0)
        mound('accent', -8.5, y, tiers * 0.36 - 0.05, 0.34, 0.36, 0.15)
    # a toppled column half buried in a drift
    cyl('stone', -6.7, 2.8, 0.28, 0.3, 2.2, 16, rot=(math.radians(90), 0, math.radians(80)))      # clear of the 1v1 command zone
    mound('accent', -5.6, 2.75, -0.05, 1.3, 0.7, 0.42); mound('accent', -7.2, 3.2, -0.05, 1.1, 0.8, 0.5)
    brazier(-5.0, 3.7, 0, 'glowb', power=2.6)
    # far-right: a frozen pond ringed with stones, and tall ice crystals
    px_, py_ = 7.1, 1.95      # pushed right: the opponent's 1v1 card piles sit to its left
    for k in range(18):
        a = k / 18 * 6.283; s = 0.26 + rnd.random() * 0.16
        box('stone', px_ + math.cos(a) * 1.3, py_ + math.sin(a) * 0.95, -0.05, s * 1.4, s, s * 0.8, a + rnd.uniform(-0.3, 0.3), bev=0.05, jag=0.04)
    bmw = bmesh.new(); bmesh.ops.create_circle(bmw, cap_ends=True, segments=40, radius=1.0)
    for v in bmw.verts: v.co.x = v.co.x * 1.22 + px_; v.co.y = v.co.y * 0.88 + py_; v.co.z = 0.04
    bmesh.ops.recalc_face_normals(bmw, faces=bmw.faces)
    for f in bmw.faces:
        if f.normal.z < 0: f.normal_flip()
    add_to(G['water'], bmw)
    for (x, y, s) in [(7.9, 4.1, 1.5), (8.4, 3.3, 1.0), (7.3, 4.5, 0.9), (4.75, 4.6, 0.8), (8.55, 0.7, 0.7),
                      (-8.3, -3.7, 1.2), (-7.6, -4.3, 0.8), (-8.6, -2.6, 0.6), (8.0, -4.0, 1.1), (8.5, -3.2, 0.7), (6.9, -4.5, 0.6)]:
        shard('glowa', x, y, -0.05, 0.2 * s, 1.15 * s, 6, (rnd.uniform(-0.2, 0.2), rnd.uniform(-0.2, 0.2)), rnd.random() * 3)
        for k in range(4):
            a = rnd.random() * 6.283
            shard('glowa', x + math.cos(a) * 0.26 * s, y + math.sin(a) * 0.26 * s, -0.05, 0.1 * s, (0.3 + rnd.random() * 0.4) * s, 6,
                  (math.sin(a) * 0.45, -math.cos(a) * 0.45), rnd.random() * 3)
    light(7.9, 3.9, 1.2, LOOK['glow_a'], 1.5, 5.5); light(-8.1, -3.8, 1.0, LOOK['glow_a'], 1.3, 5.0)
    # near-left: fallen blocks along the near edge, in front of your card piles; near-right: a stone cairn with a second brazier
    box('stone', -6.4, -4.45, 0, 1.9, 0.8, 0.4, rotz=0.04, bev=0.05, tilt=(0.04, -0.03)); mound('accent', -6.2, -4.4, 0.3, 0.8, 0.4, 0.14)
    box('stone', -4.15, -4.35, 0, 0.8, 0.7, 0.34, rotz=0.7, bev=0.05, jag=0.08)
    for k, (dx_, dy_, s) in enumerate([(0, 0, 0.6), (0.5, 0.2, 0.45), (-0.4, 0.3, 0.42), (0.1, 0.1, 0.4)]):
        box('stone', 6.1 + dx_, -3.3 + dy_, 0.0 if k < 3 else 0.42, s * 1.3, s, s * 0.75, rnd.random() * 3, bev=0.06, jag=0.05)
    brazier(4.9, -3.9, 0, 'glowb', power=2.2)
    for (x, y, rx, ry, hh) in [(8.3, -1.2, 1.0, 1.6, 0.5), (-8.5, 0.3, 0.9, 1.5, 0.45), (0.5, 4.9, 2.6, 0.6, 0.09), (-2.2, -4.95, 2.4, 0.6, 0.3),
                               (3.2, -4.9, 1.6, 0.5, 0.28), (8.6, 4.8, 1.2, 0.8, 0.5), (-3.8, 4.8, 1.1, 0.6, 0.3)]:
        mound('accent', x, y, -0.06, rx, ry, hh)
    # pine boughs poking out of the snow
    for (x, y, s) in [(-4.2, 4.5, 0.9), (-7.6, 1.5, 0.8), (7.0, 4.72, 0.8), (8.5, 0.2, 0.9), (-8.6, -1.6, 0.8), (5.4, -4.5, 0.7),
                      (-3.6, -4.6, 0.8), (8.7, -4.6, 0.9), (-8.8, 4.7, 1.0), (-3.1, 4.78, 0.6)]:
        plant(x, y, 0.05, s * 1.2, 'fern'); plant(x + rnd.gauss(0, 0.3), y + rnd.gauss(0, 0.3), 0.1, s * 0.8, 'fern', 7)
    rubble('stone', 22)
# =================================================================== EMBERFORGE CALDERA
elif THEME == 'ember':
    def column(x, y, r, h, g='stone'):
        cyl(g, x, y, -0.05, r, h + 0.05, 6, 0.7, (0, 0, rnd.random()), r * 0.97)
    # far-left: a cliff of basalt columns stepping down toward the table, with a lava fall behind
    for i in range(34):
        x = rnd.uniform(-9.0, -4.6); y = rnd.uniform(2.2, 4.9)
        d = max(0.0, 1 - math.hypot(x + 8.6, y - 4.6) / 4.6)
        column(x, y, rnd.uniform(0.26, 0.40), 0.12 + d * 1.5 + rnd.random() * 0.2)
    cyl('water', -7.6, 4.3, 0.02, 0.9, 0.04, 24); light(-7.2, 3.9, 1.0, LOOK['glow_a'], 3.0, 7.0)
    # far-right: the forge against the right edge, its hearth facing the table - glowing coals, an anvil, and obsidian spikes
    hx, hy = 8.0, 2.5
    box('stone', hx + 0.55, hy, 0, 0.6, 2.3, 1.0, bev=0.05, jag=0.08); box('stone', hx, hy - 0.95, 0, 1.3, 0.45, 0.6, bev=0.05)
    box('stone', hx, hy + 0.95, 0, 1.3, 0.45, 0.6, bev=0.05); box('stone', hx, hy, 0, 1.1, 1.5, 0.22, bev=0.03)
    for k in range(16):
        u1 = rnd.uniform(-0.62, 0.62); u2 = rnd.uniform(-0.4, 0.35)
        ball('glowa' if k % 3 else 'glowb', hx + u2, hy + u1, 0.26, rnd.uniform(0.09, 0.16), 0.7)
    light(hx, hy, 1.0, LOOK['glow_a'], 3.2, 7.0)
    box('metal', 6.6, 2.45, 0, 0.5, 0.36, 0.3, rotz=0.4, bev=0.03); box('metal', 6.6, 2.45, 0.3, 0.9, 0.3, 0.2, rotz=0.4, bev=0.04)
    for (x, y, s) in [(8.55, 4.5, 1.5), (7.55, 4.55, 1.0), (6.95, 4.75, 0.7), (5.9, 4.7, 0.8), (-8.45, -3.05, 1.3), (-6.9, -4.6, 0.9), (-8.65, -1.75, 0.7),
                      (8.2, -3.9, 1.3), (8.7, -2.8, 0.8), (7.2, -4.6, 0.7), (-8.6, 0.6, 0.7), (8.6, 0.0, 0.6)]:
        shard('accent', x, y, -0.05, 0.22 * s, 1.1 * s, 5, (rnd.uniform(-0.3, 0.3), rnd.uniform(-0.3, 0.3)), rnd.random() * 3, 0.45)
        for k in range(3):
            a = rnd.random() * 6.283
            shard('accent', x + math.cos(a) * 0.3 * s, y + math.sin(a) * 0.3 * s, -0.05, 0.12 * s, (0.3 + rnd.random() * 0.4) * s, 5,
                  (math.sin(a) * 0.5, -math.cos(a) * 0.5), rnd.random() * 3, 0.5)
    # near-left: a small lava pool between low columns, tucked into the corner beside your card piles;
    # near-right: stacked ingots and a brazier
    cyl('water', -8.25, -4.42, 0.03, 0.5, 0.04, 28); light(-8.25, -4.42, 0.8, LOOK['glow_a'], 2.6, 6.0)
    for k in range(13):
        a = k / 13 * 6.283
        column(-8.25 + math.cos(a) * 0.62, -4.42 + math.sin(a) * 0.55, rnd.uniform(0.2, 0.3) * 0.6, 0.1 + rnd.random() * 0.3)
    for k in range(5):
        box('metal', 6.0 + (k % 3) * 0.34 - (0.17 if k >= 3 else 0), -3.1, 0.0 if k < 3 else 0.14, 0.28, 0.7, 0.13, rotz=0.2, bev=0.03)
    brazier(5.0, -4.0, 0, 'glowa', power=2.0); brazier(-4.7, 3.0, 0, 'glowa', power=1.8)
    for (x, y) in [(-7.8, -0.7), (7.8, 0.6)]:
        column(x, y, 0.42, 0.5); column(x + 0.5, y + 0.3, 0.3, 0.25); column(x - 0.3, y - 0.5, 0.3, 0.32)
    # charred brush with ember blooms
    for (x, y, s, k) in [(-4.3, 4.6, 0.7, 'flower'), (5.1, 4.75, 0.6, 'fern'), (-3.8, -4.6, 0.6, 'flower'), (3.8, -4.6, 0.6, 'fern'),
                         (8.7, -1.4, 0.6, 'flower'), (-8.8, 1.7, 0.6, 'fern'), (-3.1, 4.8, 0.5, 'flower')]:
        plant(x, y, 0.0, s * 1.1, k)
    rubble('stone', 30); rubble('accent', 14, 0.04, 0.1)
# =================================================================== MOONLIT CRYPT
elif THEME == 'crypt':
    def tomb(x, y, w=0.6, h=0.85, rotz=0.0, lean=0.0):
        box('stone', x, y, 0, w * 1.25, 0.34, 0.12, rotz=rotz, bev=0.03)
        box('stone', x, y, 0.1, w, 0.16, h, rotz=rotz, bev=0.05, tilt=(lean, 0), jag=0.03)
        m = xf(x, y, 0.1, (lean, 0, rotz)) @ Matrix.Translation((0, 0, h))
        p = m @ Vector((0, 0, 0))
        cyl('stone', p.x, p.y, p.z - w / 2, w / 2, 0.16, 20, rot=(math.radians(90) + lean, 0, rotz))
    # far-left: a mausoleum front - steps, two pillars, a lintel and a bronze door
    mx, my = -6.8, 3.6
    for i in range(3): box('stone', mx, my - 0.25 * i + 0.3, i * 0.0, 3.4 - 0.0 * i, 1.6 + 0.5 * (2 - i) - 1.0, 0.16 * (3 - i), bev=0.03)
    box('stone', mx, my + 0.55, 0.48, 3.0, 0.5, 1.25, bev=0.04, jag=0.05)
    box('accent', mx, my + 0.27, 0.5, 0.9, 0.06, 1.05, bev=0.01, uvs=1.2, cuts=0)
    for sx_ in (-1, 1):
        cyl('stone', mx + sx_ * 1.15, my + 0.05, 0.48, 0.17, 1.2, 12)
        box('stone', mx + sx_ * 1.15, my + 0.05, 1.68, 0.46, 0.46, 0.12, bev=0.03)
    box('stone', mx, my + 0.2, 1.78, 3.3, 0.9, 0.3, bev=0.05, jag=0.06)
    for sx_ in (-1, 1):
        candle(mx + sx_ * 0.62, my - 0.25, 0.48); candle(mx + sx_ * 0.78, my - 0.18, 0.48, 0.15)
    light(mx, my - 0.5, 1.0, LOOK['glow_a'], 2.4, 6.0)
    # far-right: graves behind an iron fence
    for (x, y, w, hh, rz, ln) in [(4.95, 4.42, 0.6, 0.85, 0.1, 0.05), (6.1, 4.42, 0.7, 1.0, -0.08, -0.06), (7.35, 3.4, 0.55, 0.75, 0.2, 0.12),
                                  (8.2, 4.1, 0.65, 0.9, -0.15, 0.0), (6.6, 2.7, 0.5, 0.6, 0.3, 0.2), (8.4, 2.4, 0.55, 0.7, -0.3, -0.1)]:
        tomb(x, y, w, hh, rz, ln)
    for i in range(11):
        x = 4.2 + 0.42 * i
        cyl('metal', x, 4.75, 0, 0.022, 0.95 + (0.12 if i % 5 == 0 else 0), 6); shard('metal', x, 4.75, 0.95 + (0.12 if i % 5 == 0 else 0), 0.04, 0.12, 4, tip=0.9)
    box('metal', 6.3, 4.75, 0.22, 4.3, 0.03, 0.03, bev=0, cuts=0); box('metal', 6.3, 4.75, 0.78, 4.3, 0.03, 0.03, bev=0, cuts=0)
    for (x, y) in [(5.6, 3.1), (7.7, 2.9)]:
        candle(x, y, 0, 0.2); candle(x + 0.12, y + 0.06, 0, 0.13); candle(x - 0.08, y + 0.1, 0, 0.16)
    light(6.6, 3.0, 0.7, LOOK['glow_a'], 2.0, 5.5)
    # near-left: a stone sarcophagus with a bronze lid, knocked askew, along the left edge beside your card piles
    box('stone', -8.2, -2.25, 0, 2.3, 1.0, 0.55, rotz=1.45, bev=0.05, uvs=0.5)
    box('accent', -8.17, -2.2, 0.55, 2.4, 1.08, 0.12, rotz=1.51, bev=0.03, uvs=0.9, tilt=(0.03, 0.02))
    for k in range(4): candle(-4.35 + rnd.uniform(-0.25, 0.25), -4.3 + rnd.uniform(-0.2, 0.2), 0, rnd.uniform(0.12, 0.24))
    light(-4.35, -4.2, 0.7, LOOK['glow_a'], 1.8, 5.0)
    # near-right: a broken angel plinth and an urn
    cyl('stone', 6.3, -3.2, 0, 0.95, 0.16, 8); cyl('stone', 6.3, -3.2, 0.16, 0.7, 0.5, 8); cyl('stone', 6.3, -3.2, 0.66, 0.5, 0.3, 24, r2=0.3)
    cyl('accent', 6.3, -3.2, 0.96, 0.2, 0.1, 16, 1.5, r2=0.32); cyl('accent', 6.3, -3.2, 1.06, 0.32, 0.3, 16, 1.5, r2=0.2)
    ball('glowb', 6.3, -3.2, 1.42, 0.1); light(6.3, -3.2, 1.6, LOOK['glow_b'], 1.6, 5.0)
    tomb(4.8, -4.2, 0.5, 0.55, 0.5, 0.25); tomb(8.2, -3.9, 0.55, 0.7, -0.3, -0.1)
    for (x, y) in [(-7.8, -0.5), (7.8, 0.5)]:
        box('stone', x, y, 0, 0.7, 0.7, 0.2, bev=0.03); cyl('stone', x, y, 0.2, 0.2, 0.9, 10); box('stone', x, y, 1.1, 0.5, 0.5, 0.12, bev=0.03)
        ball('glowb', x, y, 1.36, 0.13); light(x, y, 1.5, LOOK['glow_b'], 1.2, 4.5)
    for (x, y, s, k) in [(-4.4, 4.5, 0.8, 'flower'), (-8.8, 1.7, 0.8, 'ear'), (7.05, 4.4, 0.7, 'fern'), (8.7, 0.9, 0.7, 'flower'), (-7.1, -4.65, 0.7, 'fern'),
                         (-3.7, -4.6, 0.7, 'flower'), (3.6, -4.7, 0.6, 'ear'), (8.7, -1.8, 0.8, 'flower'), (-8.8, 4.7, 1.0, 'ear'), (-3.1, 4.75, 0.6, 'flower'),
                         (-8.6, -4.6, 0.9, 'fern'), (8.7, -4.7, 0.9, 'ear')]:
        plant(x, y, 0.0, s * 1.15, k)
        if rnd.random() < 0.6: plant(x + rnd.gauss(0, 0.4), y + rnd.gauss(0, 0.3), 0.0, s * 0.8, rnd.choice(['ear', 'fern']))
    vines(12); rubble('stone', 30)
    # bare branches overhead, out of view: only their shadow falls across the far side
    for i in range(46):
        sx = rnd.uniform(-9, 9); sy = rnd.uniform(1.5, 5.5); z = rnd.uniform(6, 9)
        p = Vector((sx, sy, 0)) + to_light * (z / to_light.z)
        leaf('canopy', p.x, p.y, z, rnd.uniform(2.5, 5.0), rnd.uniform(0.05, 0.12), rnd.uniform(0, 6.283), 0, pitch=rnd.uniform(-0.2, 0.2))

for name, key, mat in [('Masonry', 'stone', M_STONE), ('Mosaic', 'accent', M_ACCENT), ('Water', 'water', M_WATER), ('Metal', 'metal', M_METAL),
                       ('GlowA', 'glowa', M_GLOWA), ('GlowB', 'glowb', M_GLOWB), ('Leaves', 'leaf', M_LEAF), ('CanopyShadow', 'canopy', M_LEAF)]:
    bm = G[key]
    if key != 'canopy': keepclear.clear(bm, name)      # the card piles, the opponent's name and hand stay clear
    if name == 'Masonry':
        bmesh.ops.dissolve_degenerate(bm, dist=1e-4, edges=list(bm.edges)); bmesh.ops.triangulate(bm, faces=list(bm.faces))
    ob = new_obj(name, bm, mat)
    if ob and name == 'CanopyShadow': ob.visible_camera = False; ob.visible_glossy = False; ob.visible_diffuse = False

# ---------- light, world, camera
sun_d = bpy.data.lights.new('Sun', 'SUN'); sun_d.energy = LOOK['sun_e']; sun_d.angle = math.radians(3.0); sun_d.color = LOOK['sun_col']
sun = bpy.data.objects.new('Sun', sun_d); scene.collection.objects.link(sun)
sun.rotation_euler = to_light.to_track_quat('Z', 'Y').to_euler()
for i, (x, y, z, col, inten, rng_) in enumerate(point_lights):
    pd = bpy.data.lights.new('P%d' % i, 'POINT'); pd.energy = inten * 38; pd.color = col; pd.shadow_soft_size = 0.25
    po = bpy.data.objects.new('P%d' % i, pd); scene.collection.objects.link(po); po.location = (x, y, z)
world = bpy.data.worlds.new('W'); scene.world = world; world.use_nodes = True
bg = world.node_tree.nodes['Background']; bg.inputs['Color'].default_value = (*LOOK['sky'], 1); bg.inputs['Strength'].default_value = LOOK['sky_e']
TILT = math.radians(12); DIST = 20.0
cam_d = bpy.data.cameras.new('Cam'); cam_d.sensor_fit = 'HORIZONTAL'; cam_d.angle = 2 * math.atan(8.0 / DIST)
cam = bpy.data.objects.new('Cam', cam_d); scene.collection.objects.link(cam)
cam.location = (0, -DIST * math.sin(TILT), DIST * math.cos(TILT)); cam.rotation_euler = (TILT, 0, 0); scene.camera = cam
scene.render.resolution_x = RX; scene.render.resolution_y = RX * 9 // 16
scene.render.engine = 'CYCLES'; scene.cycles.device = 'CPU'; scene.cycles.samples = SAMPLES
scene.cycles.use_denoising = True; scene.cycles.max_bounces = 4
scene.view_settings.view_transform = 'AgX'; scene.view_settings.look = 'AgX - Medium High Contrast'
scene.render.filepath = OUTPNG; scene.render.image_settings.file_format = 'PNG'
if len(sys.argv) > 7:        # a second, cinematic camera for menu art: "x,y,z,tx,ty,tz,lens"
    cx_, cy_, cz_, tx_, ty_, tz_, lens = [float(v) for v in sys.argv[7].split(',')]
    cam.location = (cx_, cy_, cz_); cam_d.lens = lens; cam_d.sensor_fit = 'AUTO'
    cam.rotation_euler = (Vector((tx_, ty_, tz_)) - Vector((cx_, cy_, cz_))).to_track_quat('-Z', 'Y').to_euler()
    cam_d.dof.use_dof = True; cam_d.dof.focus_distance = (Vector((tx_, ty_, tz_)) - Vector((cx_, cy_, cz_))).length; cam_d.dof.aperture_fstop = 2.0
    # the board is only 16 x 9 m: lay plain stone far beyond it so a low camera never sees the edge of the world
    gb = bmesh.new(); gvs = [gb.verts.new((x, y, -0.03)) for (x, y) in [(-60, -60), (60, -60), (60, 60), (-60, 60)]]
    gf = gb.faces.new(gvs); guv = gb.loops.layers.uv.new('UVMap')
    for lp in gf.loops: lp[guv].uv = (lp.vert.co.x * 0.35, lp.vert.co.y * 0.35)
    new_obj('Ground', gb, M_STONE)
    scene.cycles.max_bounces = 5
if SAMPLES > 0:
    bpy.ops.render.render(write_still=True); print('rendered', OUTPNG)
json.dump({"sun": list(to_light), "sunColor": list(LOOK['sun_col']), "lights": [
    {"x": x, "y": z, "z": y, "r": c[0], "g": c[1], "b": c[2], "intensity": i_, "range": r_} for (x, y, z, c, i_, r_) in point_lights]},
    open(TEX + 'lights.json', 'w'), indent=1)
if FBX:
    for ob in scene.objects: ob.select_set(ob.type == 'MESH')
    bpy.ops.export_scene.fbx(filepath=FBX, use_selection=True, object_types={'MESH'}, axis_forward='-Z', axis_up='Y',
                             apply_scale_options='FBX_SCALE_UNITS', bake_space_transform=True, use_mesh_modifiers=True,
                             mesh_smooth_type='FACE', path_mode='STRIP', embed_textures=False, add_leaf_bones=False)
    print('exported', FBX)
    for ob in scene.objects:
        if ob.type == 'MESH': print(ob.name, len(ob.data.polygons))
