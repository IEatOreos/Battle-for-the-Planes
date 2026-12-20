# Builds the land around a board in Blender (bpy): ground that runs out to the edges of any screen,
# with trees, plants, rocks, ruins and lights that suit the board, so a wide window never sees past the
# table into black. Exports surround.fbx for Unity and renders a preview of the board in its setting.
#
# Usage: python3 build_surround.py <theme> <texdirs> <out_dir/> <preview_png|-> <res_x> <samples> [aspect]
#   theme    courtyard temple astral frost ember crypt sandstone river
#   texdirs  folders with the board's textures, separated by ':' (searched in order, .png then .jpg):
#            floor_*, stone_*, mosaic_*, leaf_atlas, and from surround_textures.py ground_* and bark_*
#   out_dir  gets surround.fbx and surround_lights.json
#   aspect   screen shape for the preview (default 2.18, a wide window); the camera is the game's table camera
# The board itself is read from <first texdir>/board.fbx (3D boards) or <first texdir>/painting.jpg (painted).
#
# Board metres: x right, y toward the far side, z up. The board's floor is 17.6 x 9.9 m around the origin.
# Everything here stays outside that floor, so nothing covers the board.
import sys, os, json, math, random
import bpy, bmesh
from mathutils import Vector, Matrix, Euler, noise

THEME = sys.argv[1]; DIRS = [d if d.endswith('/') else d + '/' for d in sys.argv[2].split(':')]
OUT = sys.argv[3]; PNG = sys.argv[4]; RX = int(sys.argv[5]); SAMPLES = int(sys.argv[6])
ASPECT = float(sys.argv[7]) if len(sys.argv) > 7 else 2.18
FX, FY = 8.8, 4.95                 # half size of the board's floor
rnd = random.Random({'courtyard': 1, 'temple': 2, 'astral': 3, 'frost': 4, 'ember': 5, 'crypt': 6, 'sandstone': 7, 'river': 8}[THEME])
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
point_lights = []

LOOK = {
    # sun direction (toward the light), colour, strength; sky colour, strength; glow colours; metal; water
    'courtyard': dict(sun=(-0.55, 0.56, 0.62), sun_col=(1.0, 0.95, 0.86), sun_e=3.6, sky=(0.55, 0.65, 0.80), sky_e=0.8,
                      glow_a=(1.0, 0.7, 0.3), glow_b=(1.0, 0.9, 0.6), water=(0.05, 0.22, 0.24), metal=(0.78, 0.62, 0.32)),
    'temple':    dict(sun=(-0.60, 0.55, 0.58), sun_col=(1.0, 0.88, 0.70), sun_e=3.2, sky=(0.50, 0.62, 0.70), sky_e=0.7,
                      glow_a=(1.0, 0.6, 0.2), glow_b=(1.0, 0.85, 0.5), water=(0.04, 0.22, 0.20), metal=(0.80, 0.62, 0.30)),
    'astral':    dict(sun=(-0.50, 0.50, 0.70), sun_col=(0.62, 0.72, 1.0), sun_e=2.6, sky=(0.10, 0.14, 0.36), sky_e=0.55,
                      glow_a=(0.20, 0.95, 0.86), glow_b=(0.75, 0.85, 1.0), water=(0.015, 0.03, 0.09), metal=(0.86, 0.66, 0.30)),
    'frost':     dict(sun=(-0.62, 0.40, 0.50), sun_col=(1.0, 0.93, 0.86), sun_e=3.4, sky=(0.50, 0.66, 0.92), sky_e=0.75,
                      glow_a=(0.45, 0.85, 1.0), glow_b=(1.0, 0.55, 0.15), water=(0.30, 0.52, 0.66), metal=(0.62, 0.68, 0.76)),
    'ember':     dict(sun=(-0.55, 0.45, 0.62), sun_col=(1.0, 0.62, 0.40), sun_e=1.7, sky=(0.30, 0.10, 0.07), sky_e=0.55,
                      glow_a=(1.0, 0.42, 0.06), glow_b=(1.0, 0.80, 0.30), water=(0.9, 0.3, 0.05), metal=(0.30, 0.27, 0.26)),
    'crypt':     dict(sun=(0.52, 0.48, 0.66), sun_col=(0.62, 0.72, 1.0), sun_e=2.2, sky=(0.10, 0.11, 0.24), sky_e=0.6,
                      glow_a=(1.0, 0.62, 0.22), glow_b=(0.62, 0.42, 1.0), water=(0.03, 0.06, 0.08), metal=(0.20, 0.20, 0.23)),
    'sandstone': dict(sun=(-0.55, 0.56, 0.62), sun_col=(1.0, 0.92, 0.80), sun_e=3.4, sky=(0.60, 0.66, 0.78), sky_e=0.7,
                      glow_a=(1.0, 0.7, 0.3), glow_b=(1.0, 0.9, 0.6), water=(0.05, 0.25, 0.28), metal=(0.86, 0.64, 0.28)),
    'river':     dict(sun=(-0.55, 0.56, 0.62), sun_col=(1.0, 0.95, 0.88), sun_e=3.4, sky=(0.55, 0.65, 0.80), sky_e=0.8,
                      glow_a=(1.0, 0.7, 0.3), glow_b=(1.0, 0.9, 0.6), water=(0.20, 0.42, 0.52), metal=(0.6, 0.6, 0.6)),
}[THEME]
to_light = Vector(LOOK['sun']).normalized()
GLOWING = THEME in ('astral', 'ember')

# ---------------------------------------------------------------- materials (for the preview render)
def find_tex(name):
    for d in DIRS:
        for ext in ('.png', '.jpg'):
            if os.path.exists(d + name + ext): return d + name + ext
    return None
def img(name, noncolor=False):
    p = find_tex(name)
    if p is None: return None
    im = bpy.data.images.load(p)
    if noncolor: im.colorspace_settings.name = 'Non-Color'
    return im
def material(name, albedo=None, normal=None, rough=0.85, color=None, emission=None, estrength=1.0, metallic=0.0, emission_tex=None, uvscale=None):
    m = bpy.data.materials.new(name); m.use_nodes = True
    nt = m.node_tree; b = nt.nodes['Principled BSDF']
    a = img(albedo) if albedo else None
    if a:
        t = nt.nodes.new('ShaderNodeTexImage'); t.image = a
        nt.links.new(t.outputs['Color'], b.inputs['Base Color'])
    if color: b.inputs['Base Color'].default_value = (*color, 1)
    b.inputs['Roughness'].default_value = rough
    b.inputs['Metallic'].default_value = metallic
    n = img(normal, True) if normal else None
    if n:
        tn = nt.nodes.new('ShaderNodeTexImage'); tn.image = n
        nm = nt.nodes.new('ShaderNodeNormalMap')
        nt.links.new(tn.outputs['Color'], nm.inputs['Color']); nt.links.new(nm.outputs['Normal'], b.inputs['Normal'])
    if emission:
        b.inputs['Emission Color'].default_value = (*emission, 1); b.inputs['Emission Strength'].default_value = estrength
    e = img(emission_tex) if emission_tex else None
    if e:
        te = nt.nodes.new('ShaderNodeTexImage'); te.image = e
        nt.links.new(te.outputs['Color'], b.inputs['Emission Color']); b.inputs['Emission Strength'].default_value = estrength
    return m

M = {
    'ground': material('Ground', 'ground_albedo', 'ground_normal', 0.55 if THEME == 'astral' else 0.9,
                       emission_tex='ground_emission' if GLOWING else None, estrength=3.0 if THEME == 'ember' else 2.0),
    'stone': material('Stone', 'stone_albedo', 'stone_normal', 0.5 if THEME == 'astral' else 0.88),
    'accent': material('Accent', 'mosaic_albedo', 'mosaic_normal', 0.5),
    'leaf': material('Leaf', 'leaf_atlas', None, 0.5),
    'bark': material('Bark', 'bark_albedo', 'bark_normal', 0.85),
    'water': material('Water', None, None, 0.05, color=LOOK['water'], emission=LOOK['water'] if THEME == 'ember' else None, estrength=1.2),
    'metal': material('Metal', None, None, 0.32, color=LOOK['metal'], metallic=1.0),
    'glowa': material('GlowA', None, None, 0.3, color=LOOK['glow_a'], emission=LOOK['glow_a'], estrength=2.4),
    'glowb': material('GlowB', None, None, 0.3, color=LOOK['glow_b'], emission=LOOK['glow_b'], estrength=2.4),
}
NAMES = {'ground': 'SurroundGround', 'stone': 'SurroundMasonry', 'accent': 'SurroundMosaic', 'leaf': 'SurroundLeaves', 'bark': 'SurroundBark',
         'water': 'SurroundWater', 'metal': 'SurroundMetal', 'glowa': 'SurroundGlowA', 'glowb': 'SurroundGlowB'}
G = {k: bmesh.new() for k in NAMES}

# ---------------------------------------------------------------- geometry helpers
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
def cyl(g, x, y, z, r, h, segs=24, uvs=0.6, rot=(0, 0, 0), r2=None, smooth=False):
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, segments=segs, radius1=r, radius2=r if r2 is None else r2, depth=h)
    for v in bm.verts: v.co.z += h / 2
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    uvl = bm.loops.layers.uv.verify()
    for f in bm.faces:
        if smooth and abs(f.normal.z) < 0.7: f.smooth = True
        for lp in f.loops:
            c = lp.vert.co
            if abs(f.normal.z) > 0.7: lp[uvl].uv = (c.x * uvs + 0.5, c.y * uvs + 0.5)
            else: lp[uvl].uv = ((math.atan2(c.y, c.x) / (2 * math.pi) + 0.5) * 2 * math.pi * max(r, 0.05) * uvs, c.z * uvs)
    add_to(G[g], bm, xf(x, y, z, rot))
def limb(g, a, b, r1, r2, segs=8):
    """a tapered cylinder from point a to point b (branches, bent trunks)"""
    d = Vector(b) - Vector(a)
    q = Vector((0, 0, 1)).rotation_difference(d.normalized())
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, segments=segs, radius1=r1, radius2=r2, depth=d.length)
    for v in bm.verts: v.co.z += d.length / 2
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    uvl = bm.loops.layers.uv.verify()
    for f in bm.faces:
        if abs(f.normal.z) < 0.7: f.smooth = True
        for lp in f.loops:
            c = lp.vert.co
            lp[uvl].uv = ((math.atan2(c.y, c.x) / (2 * math.pi) + 0.5) * 1.0, c.z * 0.8)
    add_to(G[g], bm, Matrix.Translation(a) @ q.to_matrix().to_4x4())
def shard(g, x, y, z, r, h, sides=6, lean=(0.0, 0.0), rotz=0.0, tip=0.3):
    cyl(g, x, y, z, r, h * (1 - tip), sides, 0.8, (lean[0], lean[1], rotz), r * 0.82)
    m = xf(x, y, z, (lean[0], lean[1], rotz)) @ Matrix.Translation((0, 0, h * (1 - tip)))
    bm = bmesh.new(); bmesh.ops.create_cone(bm, cap_ends=True, segments=sides, radius1=r * 0.82, radius2=0.0, depth=h * tip)
    for v in bm.verts: v.co.z += h * tip / 2
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces); box_uv(bm, 0.8)
    add_to(G[g], bm, m)
def mound(g, x, y, z, rx, ry, h, uvs=0.4, sub=3):
    bm = bmesh.new(); bmesh.ops.create_icosphere(bm, subdivisions=sub, radius=1.0)
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if v.co.z < -0.02], context='VERTS')
    for v in bm.verts:
        k = 1 + (rnd.random() - 0.5) * 0.10
        v.co.x *= rx * k; v.co.y *= ry * k; v.co.z *= h
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces); box_uv(bm, uvs, (rnd.random(), rnd.random()))
    for f in bm.faces: f.smooth = True
    add_to(G[g], bm, xf(x, y, z))
def ball(g, x, y, z, r, squash=1.0, sub=3):
    bm = bmesh.new(); bmesh.ops.create_icosphere(bm, subdivisions=sub, radius=r)
    for v in bm.verts: v.co.z *= squash
    box_uv(bm, 0.8)
    for f in bm.faces: f.smooth = True
    add_to(G[g], bm, xf(x, y, z))
def rock(g, x, y, z, r, h=0.6, sub=2, rough=0.35, rotz=None):
    """a boulder: a lumpy, flattened sphere half sunk into the ground"""
    bm = bmesh.new(); bmesh.ops.create_icosphere(bm, subdivisions=sub, radius=1.0)
    s = rnd.random() * 100
    for v in bm.verts:
        p = v.co.copy()
        k = 1 + rough * noise.noise(p * 1.3 + Vector((s, s, s))) + rough * 0.5 * noise.noise(p * 3.1 + Vector((s, 0, 0)))
        v.co = p * k
        v.co.x *= r * (0.8 + 0.4 * rnd.random()); v.co.y *= r; v.co.z *= r * h
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces); box_uv(bm, 0.5, (rnd.random(), rnd.random()))
    add_to(G[g], bm, xf(x, y, z - r * h * 0.25, (0, 0, rnd.random() * 6.3 if rotz is None else rotz)))
def light(x, y, z, colour, intensity, rng):
    point_lights.append((x, y, z, colour, intensity, rng))
def leaf(g, x, y, z, length, width, yaw, tile, pitch=0.0, roll=0.0, curl=0.0, fold=0.0, shape='lance', seg=6):
    bm = bmesh.new(); uvl = bm.loops.layers.uv.verify()
    rows = []
    for i in range(seg + 1):
        t = i / seg
        if shape == 'heart': hw = width * (math.sin(math.pi * min(1, t * 1.25)) ** 0.7 if t < 0.8 else (1 - t) * 5 * 0.55) + 1e-4
        elif shape == 'petal': hw = width * math.sin(math.pi * t) ** 0.6 * (0.6 + 0.4 * t) + 1e-4
        elif shape == 'blade': hw = width * (1 - t) + 1e-4
        else: hw = width * max(0.0, 1 - (2 * t - 1) ** 2) ** 0.75 * (1 - 0.25 * (2 * t - 1)) + 1e-4
        zz = curl * (t ** 2) * length * 0.4
        rows.append([bm.verts.new((t * length, s_ * hw, zz + fold * hw)) for s_ in (-1, 0, 1)])
        rows[-1][1].co.z = zz
    tx, ty = tile % 4, tile // 4
    def uv(v): return (tx * 0.25 + (v.co.x / length) * 0.25, 1 - (ty * 0.5 + (0.5 - v.co.y / (2.05 * width)) * 0.5))
    for i in range(seg):
        for a, b in ((0, 1), (1, 2)):
            try: f = bm.faces.new((rows[i][a], rows[i + 1][a], rows[i + 1][b], rows[i][b]))
            except ValueError: continue
            for lp in f.loops: lp[uvl].uv = uv(lp.vert)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    for f in bm.faces:
        if f.normal.z < 0: f.normal_flip()
    add_to(G[g], bm, Matrix.Translation((x, y, z)) @ Euler((roll, -pitch, yaw), 'XYZ').to_matrix().to_4x4())

# ---------------------------------------------------------------- terrain
def outside(x, y):
    dx = max(0.0, abs(x) - FX); dy = max(0.0, abs(y) - FY)
    return math.hypot(dx, dy)
def smooth(a, b, t):
    t = min(1.0, max(0.0, (t - a) / (b - a))); return t * t * (3 - 2 * t)
def n2(x, y, f, s=0.0): return noise.noise(Vector((x * f + s, y * f - s, s * 0.37)))
RIVERS = []        # polylines [(x, y, half width)] cut into the ground (water or lava)
CARVE = []         # (x, y, radius, depth) round hollows (ponds)
def height(x, y):
    d = outside(x, y)
    if d <= 0: return -0.05
    h = -0.03
    if THEME == 'astral':
        # a terrace 1.1 m wide around the board, then a sheer drop into the starry void
        if abs(x) > 10.05 or abs(y) > 6.25: return -9.0
        return -0.03
    if THEME == 'courtyard':
        h += smooth(1.0, 9.0, d) * (0.9 + 0.7 * n2(x, y, 0.18)) + 0.12 * n2(x, y, 0.9) * smooth(0.3, 1.5, d)
    elif THEME == 'temple':
        h += smooth(1.5, 9.0, d) * (1.2 + 0.8 * n2(x, y, 0.15)) + 0.15 * n2(x, y, 0.8) * smooth(0.3, 1.5, d)
    elif THEME == 'frost':
        h += smooth(0.6, 7.0, d) * (1.4 + 0.8 * n2(x, y, 0.2)) + 0.25 * max(0.0, n2(x, y, 0.6)) * smooth(0.2, 1.2, d)
    elif THEME == 'ember':
        ridge = 1 - abs(n2(x, y, 0.16, 3.0))
        h += smooth(0.8, 8.0, d) * (0.8 + 2.2 * ridge ** 3) + 0.15 * n2(x, y, 1.1) * smooth(0.2, 1.2, d)
    elif THEME == 'crypt':
        h += smooth(1.5, 10.0, d) * (0.6 + 0.5 * n2(x, y, 0.2)) + 0.08 * n2(x, y, 1.0) * smooth(0.3, 1.5, d)
    elif THEME == 'sandstone':
        dune = 0.5 + 0.5 * math.sin(x * 0.55 + y * 0.35 + 2.0 * n2(x, y, 0.12))
        h += smooth(2.2, 9.0, d) * (0.6 + 1.3 * dune)
    elif THEME == 'river':
        h += 0.05 * n2(x, y, 0.8) * smooth(0.3, 1.5, d)
        # the valley's mountains rise beyond the far-left corner, as in the painting
        mtn = smooth(9.0, 2.0, math.hypot((x + 12.5) * 0.8, y - 6.5))
        h += mtn * (2.6 + 1.2 * n2(x, y, 0.5)) + smooth(2.0, 10.0, d) * (0.5 + 0.4 * n2(x, y, 0.2))
    for line in RIVERS:
        dist, hw = river_dist(line, x, y)
        k = smooth(hw + 0.9, hw * 0.5, dist)          # the banks slope down into a shallow bed
        h = h * (1 - k) + (-0.12) * k
    for (cx, cy, r, dep) in CARVE:
        k = smooth(r + 0.5, r * 0.8, math.hypot(x - cx, y - cy))
        h = h * (1 - k) + (-dep) * k
    return h
def river_dist(line, x, y):
    best = (1e9, 0.3)
    for (x1, y1, w1), (x2, y2, w2) in zip(line, line[1:]):
        dx, dy = x2 - x1, y2 - y1; L2 = dx * dx + dy * dy
        t = max(0.0, min(1.0, ((x - x1) * dx + (y - y1) * dy) / L2)) if L2 else 0.0
        d = math.hypot(x - (x1 + t * dx), y - (y1 + t * dy))
        if d < best[0]: best = (d, w1 + (w2 - w1) * t)
    return best
def meander(points, width, step=0.5, wobble=0.6, seed=0.0):
    """smooth a coarse path into a winding river centre line"""
    out = []
    for (x1, y1, w1), (x2, y2, w2) in zip(points, points[1:]):
        L = math.hypot(x2 - x1, y2 - y1); n = max(1, int(L / step))
        for i in range(n):
            t = i / n; x = x1 + (x2 - x1) * t; y = y1 + (y2 - y1) * t
            nx, ny = -(y2 - y1) / L, (x2 - x1) / L
            off = wobble * noise.noise(Vector((x * 0.35 + seed, y * 0.35, seed)))
            out.append((x + nx * off, y + ny * off, w1 + (w2 - w1) * t))
    out.append(points[-1])
    return out
def ribbon(g, line, z_of, lift=0.0):
    """a flat strip along a river line, following the ground"""
    bm = bmesh.new(); uvl = bm.loops.layers.uv.verify(); prev = None; acc = 0.0
    for i, (x, y, w) in enumerate(line):
        j0 = max(0, i - 1); j1 = min(len(line) - 1, i + 1)
        tx, ty = line[j1][0] - line[j0][0], line[j1][1] - line[j0][1]; L = math.hypot(tx, ty) or 1
        nx, ny = -ty / L, tx / L
        if i: acc += math.hypot(x - line[i - 1][0], y - line[i - 1][1])
        z = z_of(x, y) + lift
        a = bm.verts.new((x + nx * w, y + ny * w, z)); b = bm.verts.new((x - nx * w, y - ny * w, z))
        if prev:
            f = bm.faces.new((prev[0], prev[1], b, a))
            for lp, uv in zip(f.loops, [(0, prev[2]), (1, prev[2]), (1, acc), (0, acc)]): lp[uvl].uv = (uv[0], uv[1] * 0.5)
        prev = (a, b, acc)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    for f in bm.faces:
        if f.normal.z < 0: f.normal_flip()
    add_to(G[g], bm)

def build_ground():
    bm = bmesh.new(); uvl = bm.loops.layers.uv.verify()
    X0, X1, Y0, Y1, S = -26.0, 26.0, -12.0, 14.0, 0.4
    nx = int((X1 - X0) / S) + 1; ny = int((Y1 - Y0) / S) + 1
    vs = [[bm.verts.new((X0 + i * S, Y0 + j * S, height(X0 + i * S, Y0 + j * S))) for i in range(nx)] for j in range(ny)]
    for j in range(ny - 1):
        for i in range(nx - 1):
            cx = X0 + (i + 0.5) * S; cy = Y0 + (j + 0.5) * S
            if abs(cx) < FX - 0.6 and abs(cy) < FY - 0.6: continue          # hidden under the board
            if max(vs[j][i].co.z, vs[j][i + 1].co.z, vs[j + 1][i].co.z, vs[j + 1][i + 1].co.z) < -1.0: continue   # the astral void
            f = bm.faces.new((vs[j][i], vs[j][i + 1], vs[j + 1][i + 1], vs[j + 1][i])); f.smooth = True
            for lp in f.loops: lp[uvl].uv = (lp.vert.co.x / 6.0, lp.vert.co.y / 6.0)
    add_to(G['ground'], bm)
def gz(x, y): return height(x, y)

# ---------------------------------------------------------------- placement
TAKEN = []          # (x, y, r) of big props, so they don't overlap
def free(x, y, r, gap=0.0):
    if outside(x, y) < r + gap: return False
    for (a, b, c) in TAKEN:
        if math.hypot(x - a, y - b) < r + c: return False
    for line in RIVERS:
        d, hw = river_dist(line, x, y)
        if d < hw + r * 0.8 + 0.2: return False
    return True
def spot(r, xr=(9.2, 19.0), yr=(-8.0, 9.0), gap=0.15, tries=400, side=0, keep=True, test=None):
    """a free place for a prop of radius r: |x| in xr (or the far / near band), y in yr"""
    for _ in range(tries):
        x = rnd.uniform(*xr) * (side or rnd.choice([-1, 1])); y = rnd.uniform(*yr)
        if test and not test(x, y): continue
        if free(x, y, r, gap):
            if keep: TAKEN.append((x, y, r))
            return x, y
    return None
def band(r, gap=0.15, keep=True, test=None):
    """anywhere around the board, in the strip a screen can show (x to 19 m, y -8 to 9 m)"""
    for _ in range(600):
        x = rnd.uniform(-19.0, 19.0); y = rnd.uniform(-8.0, 9.0)
        if test and not test(x, y): continue
        if free(x, y, r, gap):
            if keep: TAKEN.append((x, y, r))
            return x, y
    return None

# ---------------------------------------------------------------- props
def tree(x, y, h=4.5, crown=2.0, tiles=(0, 1, 2, 3), leaves=170, leaf_len=0.42, shape='lance', lean=0.3, seg=4):
    """a broadleaf tree: a bending trunk, a few limbs, and leafy clusters at their ends"""
    z0 = gz(x, y)
    ang = rnd.random() * 6.283; tr = 0.07 * h ** 0.8
    pts = [Vector((x, y, z0 - 0.2))]
    for k in range(1, 4):
        pts.append(Vector((x + math.cos(ang) * lean * k / 3 * h * 0.12, y + math.sin(ang) * lean * k / 3 * h * 0.12, z0 + h * 0.62 * k / 3)))
    for k in range(3): limb('bark', pts[k], pts[k + 1], tr * (1 - 0.22 * k), tr * (1 - 0.22 * (k + 1)), 10)
    top = pts[-1]; nb = rnd.randint(3, 5); centres = [top + Vector((0, 0, h * 0.22))]
    for b in range(nb):
        a = b / nb * 6.283 + rnd.random() * 0.6
        end = top + Vector((math.cos(a) * crown * 0.55, math.sin(a) * crown * 0.55, h * (0.12 + rnd.random() * 0.18)))
        limb('bark', top - Vector((0, 0, h * 0.1)), end, tr * 0.55, tr * 0.2, 7); centres.append(end)
    per = max(8, leaves // len(centres))
    for c in centres:
        rr = crown * (0.48 + rnd.random() * 0.15)
        for i in range(per):
            u = rnd.uniform(-0.35, 1.0); a = rnd.random() * 6.283; s = math.sqrt(max(0.0, 1 - u * u))
            p = c + Vector((math.cos(a) * s, math.sin(a) * s, u * 0.75)) * rr * (0.65 + 0.35 * rnd.random())
            ln = leaf_len * (0.8 + rnd.random() * 0.5)
            leaf('leaf', p.x, p.y, p.z, ln, ln * (0.36 if shape != 'lance' else 0.24), a + rnd.uniform(-1.2, 1.2), rnd.choice(tiles),
                 pitch=rnd.uniform(-0.4, 0.5), roll=rnd.uniform(-0.4, 0.4), curl=-0.4, fold=0.12, shape=shape, seg=seg)
def pine(x, y, h=4.0, r=1.4, tiles=(7, 0, 2), seg=4):
    z0 = gz(x, y)
    limb('bark', Vector((x, y, z0 - 0.2)), Vector((x, y, z0 + h * 0.95)), 0.06 * h ** 0.8, 0.02, 8)
    T = max(4, int(h / 0.42))
    for t in range(T):
        f = t / T; z = z0 + h * (0.16 + 0.8 * f); rr = r * (1 - f) ** 0.95 + 0.12
        nb = int(5 + rr * 9)
        for b in range(nb):
            a = b / nb * 6.283 + rnd.random() * 0.5 + t * 0.7
            leaf('leaf', x + math.cos(a) * 0.04, y + math.sin(a) * 0.04, z, rr * (0.85 + rnd.random() * 0.3), rr * 0.2, a, rnd.choice(tiles),
                 pitch=-0.12 + rnd.uniform(-0.1, 0.1), curl=-0.7, fold=0.15, seg=seg)
def palm(x, y, h=4.5, fronds=11, tiles=(7, 0, 1, 2)):
    z0 = gz(x, y); a = rnd.random() * 6.283; bend = rnd.uniform(0.6, 1.4)
    pts = []
    for k in range(6):
        t = k / 5
        pts.append(Vector((x + math.cos(a) * bend * t ** 2, y + math.sin(a) * bend * t ** 2, z0 - 0.15 + h * t)))
    for k in range(5): limb('bark', pts[k], pts[k + 1], 0.16 - 0.015 * k, 0.15 - 0.015 * (k + 1), 10)
    top = pts[-1]
    for i in range(fronds):
        b = i / fronds * 6.283 + rnd.random() * 0.3; ln = rnd.uniform(1.6, 2.4)
        leaf('leaf', top.x, top.y, top.z, ln, ln * 0.16, b, rnd.choice(tiles), pitch=rnd.uniform(0.2, 0.55), curl=-1.6, fold=0.25, seg=7)
    ball('bark', top.x, top.y, top.z - 0.05, 0.2, 0.8, 2)
def bush(x, y, r=0.7, tiles=(0, 1, 2, 3), n=None, shape='heart', flowers=0, petal_tiles=(4, 5, 6), z=None):
    z0 = gz(x, y) if z is None else z
    for i in range(n or int(26 + r * 60)):
        u = rnd.uniform(0.0, 1.0); a = rnd.random() * 6.283; s = math.sqrt(max(0.0, 1 - u * u))
        p = Vector((x + math.cos(a) * s * r, y + math.sin(a) * s * r, z0 + u * r * 0.7))
        ln = r * rnd.uniform(0.35, 0.55)
        leaf('leaf', p.x, p.y, p.z, ln, ln * 0.42, a + rnd.uniform(-0.8, 0.8), rnd.choice(tiles), pitch=rnd.uniform(-0.1, 0.6),
             curl=-0.5, fold=0.15, shape=shape, seg=4)
    for k in range(flowers):
        a = rnd.random() * 6.283; s = rnd.random() ** 0.5 * r * 0.8
        fx, fy, fz = x + math.cos(a) * s, y + math.sin(a) * s, z0 + r * 0.6 + rnd.random() * 0.1
        tile = rnd.choice(petal_tiles)
        for p in range(5):
            b = p / 5 * 6.283 + rnd.random() * 0.2
            leaf('leaf', fx, fy, fz, r * 0.16, r * 0.06, b, tile, pitch=0.3, curl=-0.6, shape='petal', seg=3)
def ear(x, y, size=1.0, n=None, tiles=(0, 1, 2, 3)):
    """big broad leaves fanning out from the ground (jungle plants)"""
    z0 = gz(x, y)
    for j in range(n or rnd.randint(6, 9)):
        a = rnd.random() * 6.283; ln = size * (0.8 + rnd.random() * 0.5)
        leaf('leaf', x + math.cos(a) * 0.05, y + math.sin(a) * 0.05, z0 + 0.05 + rnd.random() * 0.25 * size, ln, ln * 0.42,
             a, rnd.choice(tiles), pitch=0.25 + rnd.random() * 0.45, curl=-0.5, fold=0.15, shape='heart', seg=6)
def fern(x, y, size=1.0, n=None, tiles=(7, 2, 0)):
    z0 = gz(x, y)
    for j in range(n or rnd.randint(9, 13)):
        a = j / 11 * 6.283 + rnd.random() * 0.3; ln = size * (0.8 + rnd.random() * 0.4)
        leaf('leaf', x, y, z0 + 0.03, ln, ln * 0.13, a, rnd.choice(tiles), pitch=0.5 + rnd.random() * 0.3, curl=-1.4, fold=0.2, seg=6)
def tufts(count, tiles=(0, 1, 2, 3, 7), size=0.28, test=None, near=None):
    """grass: little clumps of blades scattered over the ground"""
    for _ in range(count):
        p = band(0.05, 0.05, keep=False, test=test) if near is None else near()
        if p is None: continue
        x, y = p; z0 = gz(x, y)
        for b in range(rnd.randint(5, 9)):
            a = rnd.random() * 6.283; ln = size * rnd.uniform(0.6, 1.2)
            leaf('leaf', x + rnd.gauss(0, 0.04), y + rnd.gauss(0, 0.04), z0, ln, ln * 0.07, a, rnd.choice(tiles),
                 pitch=rnd.uniform(0.7, 1.2), curl=-0.9, shape='blade', seg=2)
def deadtree(x, y, h=3.5, depth=4, leaves=0, tiles=(0, 1, 2, 3)):
    z0 = gz(x, y)
    def grow(a, d, ln, r, k):
        b = a + d * ln; limb('bark', a, b, r, r * 0.62, 7 if k < 2 else 5)
        if k >= depth:
            for i in range(leaves):
                leaf('leaf', b.x + rnd.gauss(0, 0.15), b.y + rnd.gauss(0, 0.15), b.z + rnd.gauss(0, 0.1), 0.22, 0.09,
                     rnd.random() * 6.283, rnd.choice(tiles), pitch=rnd.uniform(-0.3, 0.4), shape='heart', seg=3)
            return
        for c in range(rnd.choice([2, 2, 3])):
            nd = (d + Vector((rnd.gauss(0, 0.65), rnd.gauss(0, 0.65), rnd.uniform(-0.05, 0.45)))).normalized()
            grow(b, nd, ln * rnd.uniform(0.58, 0.78), r * 0.62, k + 1)
    grow(Vector((x, y, z0 - 0.2)), Vector((rnd.gauss(0, 0.12), rnd.gauss(0, 0.12), 1)).normalized(), h * 0.42, 0.05 * h ** 0.9, 0)
def column(x, y, r=0.32, h=2.2, broken=True, g='stone'):
    z0 = gz(x, y)
    box(g, x, y, z0 - 0.1, r * 2.8, r * 2.8, 0.32, bev=0.03)
    cyl(g, x, y, z0 + 0.2, r, h, 16, smooth=True)
    if broken:
        cyl(g, x, y, z0 + 0.2 + h, r * 0.98, 0.12, 16, rot=(rnd.uniform(-0.1, 0.1), rnd.uniform(-0.1, 0.1), 0))
    else:
        box(g, x, y, z0 + 0.2 + h, r * 2.6, r * 2.6, 0.26, bev=0.03)
def drum(x, y, r=0.32, ln=0.6):
    z0 = gz(x, y); a = rnd.random() * 6.283
    cyl('stone', x, y, z0 + r * 0.9, r, ln, 16, rot=(math.radians(90), 0, a), smooth=True)
def wall(x, y, length, rotz, h=1.2, block=0.55, depth=0.5, ruin=True, g='stone'):
    """a dry-stone wall: courses of blocks, crumbling at the top"""
    n = max(1, int(length / block))
    for i in range(n):
        t = (i + 0.5) / n - 0.5
        px = x + math.cos(rotz) * t * length; py = y + math.sin(rotz) * t * length
        z0 = gz(px, py); tiers = max(1, int(h / 0.32 * (1 - (abs(math.sin(i * 1.7)) * 0.6 if ruin else 0))))
        for k in range(tiers):
            box(g, px, py, z0 - 0.05 + k * 0.32, block * rnd.uniform(0.92, 1.0), depth, 0.32, rotz, bev=0.03, jag=0.05 if k == tiers - 1 else 0)
def brazier(x, y, glow='glowa', r=0.32, power=2.2, rng=5.5):
    z0 = gz(x, y)
    box('stone', x, y, z0 - 0.05, 0.48, 0.48, 0.5, bev=0.04)
    cyl('metal', x, y, z0 + 0.45, r * 0.85, 0.16, 16, r2=r)
    ball(glow, x, y, z0 + 0.58, r * 0.78, 0.35)
    light(x, y, z0 + 1.0, LOOK['glow_a' if glow == 'glowa' else 'glow_b'], power, rng)
def lamppost(x, y, h=2.0, glow='glowa', power=1.6):
    z0 = gz(x, y)
    cyl('metal', x, y, z0 - 0.05, 0.09, 0.15, 10); cyl('metal', x, y, z0, 0.035, h, 8)
    cyl('metal', x, y, z0 + h, 0.14, 0.04, 10); ball(glow, x, y, z0 + h + 0.12, 0.1, 1.2, 2)
    cyl('metal', x, y, z0 + h + 0.22, 0.14, 0.06, 10, r2=0.02)
    light(x, y, z0 + h + 0.2, LOOK['glow_a' if glow == 'glowa' else 'glow_b'], power, 5.0)
def crystals(x, y, s=1.0, g='glowa', z=None):
    z0 = gz(x, y) if z is None else z
    shard(g, x, y, z0 - 0.05, 0.16 * s, 0.95 * s, 6, (rnd.uniform(-0.25, 0.25), rnd.uniform(-0.25, 0.25)), rnd.random() * 3)
    for k in range(4):
        a = rnd.random() * 6.283
        shard(g, x + math.cos(a) * 0.22 * s, y + math.sin(a) * 0.22 * s, z0 - 0.05, 0.09 * s, (0.35 + rnd.random() * 0.3) * s, 6,
              (math.sin(a) * 0.5, -math.cos(a) * 0.5), rnd.random() * 3)
def tomb(x, y, w=0.6, h=0.85, rotz=0.0, lean=0.0):
    z0 = gz(x, y)
    box('stone', x, y, z0 - 0.03, w * 1.25, 0.34, 0.12, rotz=rotz, bev=0.03)
    box('stone', x, y, z0 + 0.07, w, 0.16, h, rotz=rotz, bev=0.05, tilt=(lean, 0), jag=0.03)
    m = xf(x, y, z0 + 0.07, (lean, 0, rotz)) @ Matrix.Translation((0, 0, h))
    p = m @ Vector((0, 0, 0))
    cyl('stone', p.x, p.y, p.z - w / 2, w / 2, 0.16, 20, rot=(math.radians(90) + lean, 0, rotz))
def fence(x1, y1, x2, y2, h=0.95, step=0.4):
    L = math.hypot(x2 - x1, y2 - y1); n = max(2, int(L / step)); rotz = math.atan2(y2 - y1, x2 - x1)
    for i in range(n + 1):
        t = i / n; x = x1 + (x2 - x1) * t; y = y1 + (y2 - y1) * t; z0 = gz(x, y); hh = h + (0.12 if i % 5 == 0 else 0)
        cyl('metal', x, y, z0 - 0.05, 0.022, hh + 0.05, 6); shard('metal', x, y, z0 + hh, 0.04, 0.12, 4, tip=0.9)
    for zz in (0.22, h - 0.17):
        mx, my = (x1 + x2) / 2, (y1 + y2) / 2
        box('metal', mx, my, gz(mx, my) + zz, L, 0.03, 0.03, rotz, bev=0, cuts=0)
def curb(g='stone', h=0.12, w=0.34, gaps=0.12, offset=0.2):
    """a broken kerb of blocks around the board's edge, hiding the seam between board and ground"""
    for side in range(4):
        horiz = side < 2; sgn = 1 if side % 2 == 0 else -1
        L = (FX + offset + w / 2) * 2 if horiz else FY * 2
        t = -L / 2
        while t < L / 2:
            ln = rnd.uniform(0.45, 0.95)
            if rnd.random() > gaps:
                c = t + ln / 2
                x, y = (c, sgn * (FY + offset)) if horiz else (sgn * (FX + offset), c)
                box(g, x, y, gz(x, y) - 0.04, (ln - 0.04) if horiz else w, w if horiz else (ln - 0.04), h + rnd.uniform(-0.03, 0.04),
                    rnd.uniform(-0.05, 0.05), bev=0.025, jag=0.03)
            t += ln

# ---------------------------------------------------------------- the lands
# The camera hangs only 20 m above the table, so anything tall is thrown outward on screen: a 4 m tree beside
# the board ends up off the edge of a normal wide window. So the strip right beside the board (what wide
# windows show) is packed with low growth, rocks and ruins, and the taller trees stand further out, for
# ultra-wide screens.
def pick(palette):
    tot = sum(w for w, _, _ in palette); k = rnd.uniform(0, tot)
    for w, rr, fn in palette:
        k -= w
        if k <= 0: return rr, fn
    return palette[-1][1], palette[-1][2]
def fringe(n, palette, x0=8.95, x1=11.8, ends=0.22, overhang=0.3):
    """fill the strips beside the board with a weighted mix of small props; palette: (weight, (rmin, rmax), fn(x, y, r))"""
    for i in range(n):
        rr, fn = pick(palette); r = rnd.uniform(*rr); gap = -min(overhang, r * 0.6)
        if rnd.random() < ends:
            yr = (FY + 0.05, FY + 2.2) if rnd.random() < 0.5 else (-FY - 2.2, -FY - 0.05)
            p = spot(r, (0.0, x1), yr, gap=gap)
        else:
            p = spot(r, (x0, x1), (-FY - 1.6, FY + 1.6), gap=gap)
        if p: fn(p[0], p[1], r)
def near_seam(width=2.6):
    def f():
        for _ in range(50):
            x = rnd.uniform(FX - 0.1, FX + width) * rnd.choice([-1, 1]); y = rnd.uniform(-FY - 1.5, FY + 1.5)
            if rnd.random() < 0.25: x = rnd.uniform(-FX - width, FX + width); y = rnd.choice([-1, 1]) * rnd.uniform(FY - 0.1, FY + 1.6)
            if outside(x, y) > 0.05 and free(x, y, 0.03): return x, y
        return None
    return f
def f_bush(tiles=(0, 1, 2, 3), flowers=(0, 0, 3), petals=(4, 5, 6), shape='heart'):
    return lambda x, y, r: bush(x, y, r, tiles, flowers=rnd.choice(flowers), petal_tiles=petals, shape=shape)
def f_ear(tiles=(0, 1, 2, 3)): return lambda x, y, r: ear(x, y, r * 1.4, tiles=tiles)
def f_fern(tiles=(7, 2, 0)): return lambda x, y, r: fern(x, y, r * 1.5, tiles=tiles)
def f_rock(h=0.55, g='stone', rough=0.35): return lambda x, y, r: rock(g, x, y, gz(x, y), r, h, rough=rough)
def f_stub(g='stone'): return lambda x, y, r: column(x, y, r * 0.8, rnd.uniform(0.35, 1.1), broken=True, g=g)
def f_drum(): return lambda x, y, r: drum(x, y, r * 0.75, r * 1.8)
def f_crystal(g=('glowa', 'glowb')): return lambda x, y, r: crystals(x, y, r * 2.2, rnd.choice(g))
def f_block(g='stone'):
    return lambda x, y, r: box(g, x, y, gz(x, y) - 0.08, r * 1.6, r * 1.1, r * rnd.uniform(0.6, 1.1), rnd.random() * 3, bev=0.04, jag=0.06,
                               tilt=(rnd.uniform(-0.08, 0.08), rnd.uniform(-0.08, 0.08)))

if THEME == 'courtyard':
    curb()
    for sx in (-1, 1):
        for y in (-3.4, 0.0, 3.4):
            yy = y + rnd.uniform(-0.4, 0.4); column(sx * 10.0, yy, 0.3, rnd.uniform(0.6, 1.6), broken=True); TAKEN.append((sx * 10.0, yy, 0.55))
    wall(-12.6, 1.0, 7.0, math.radians(90), 1.0); TAKEN.extend([(-12.6, y, 0.8) for y in (-2.0, 0.0, 2.0, 4.0)])
    wall(12.8, -1.5, 5.0, math.radians(88), 1.0); TAKEN.extend([(12.8, y, 0.8) for y in (-3.5, -1.5, 0.5)])
    fx, fy = 13.0, 3.6
    for k in range(18):
        a = k / 18 * 6.283
        box('stone', fx + math.cos(a) * 1.1, fy + math.sin(a) * 1.1, gz(fx, fy) - 0.05, 0.36, 0.3, 0.42, a + math.pi / 2, bev=0.03)
    cyl('water', fx, fy, gz(fx, fy) + 0.22, 1.0, 0.02, 32); cyl('stone', fx, fy, gz(fx, fy), 0.22, 0.8, 12); cyl('stone', fx, fy, gz(fx, fy) + 0.8, 0.45, 0.1, 16)
    TAKEN.append((fx, fy, 1.5))
    fringe(110, [(5, (0.35, 0.7), f_bush((0, 1, 2, 3), (0, 0, 3), (4, 5, 6, 7))), (3, (0.3, 0.55), f_ear()), (2.5, (0.2, 0.5), f_rock()),
                 (1.0, (0.3, 0.4), f_stub()), (0.8, (0.3, 0.4), f_drum()), (2, (0.3, 0.5), f_fern((0, 1, 2)))])
    for k in range(9):
        p = spot(1.6, (11.0, 18.5), (-7.5, 8.5))
        if p: tree(p[0], p[1], rnd.uniform(2.6, 3.4), rnd.uniform(1.3, 1.7), leaves=220, leaf_len=0.34)
    for k in range(14):
        p = band(0.6)
        if p: bush(p[0], p[1], rnd.uniform(0.45, 0.85))
    for k in range(10):
        p = band(0.5)
        if p: rock('stone', p[0], p[1], gz(*p), rnd.uniform(0.25, 0.6), 0.55)
    tufts(900, (0, 1, 2, 3), 0.26, near=near_seam()); tufts(500, (0, 1, 2, 3), 0.26)
elif THEME == 'temple':
    curb()
    for k in range(4):
        box('stone', -13.6 + k * 0.45, 4.6 - k * 0.2, gz(-13.6, 4.6) - 0.1 + k * 0.4, 4.2 - k * 0.9, 3.6 - k * 0.8, 0.45, 0.08, bev=0.04, jag=0.06)
    TAKEN.extend([(-13.6, 4.6, 2.4), (-12.0, 3.4, 1.2)])
    for y in (-3.6, -0.6, 2.6):
        column(10.2, y, 0.32, rnd.uniform(0.7, 1.5), broken=True); TAKEN.append((10.2, y, 0.6))
    for y in (-2.0, 1.2, 4.2):
        box('stone', -10.1, y, gz(-10.1, y) - 0.1, 0.9, 0.9, rnd.uniform(0.5, 0.9), rnd.uniform(-0.3, 0.3), bev=0.04, jag=0.08); TAKEN.append((-10.1, y, 0.7))
    px, py = 12.4, -2.8; CARVE.append((px, py, 1.4, 0.15))
    for k in range(20):
        a = k / 20 * 6.283; rx_, ry_ = px + math.cos(a) * 1.65, py + math.sin(a) * 1.4
        rock('stone', rx_, ry_, gz(rx_, ry_), rnd.uniform(0.18, 0.3), 0.5)
    cyl('water', px, py, -0.1, 1.55, 0.02, 32); TAKEN.append((px, py, 2.0))
    fringe(120, [(5, (0.45, 0.8), f_ear((0, 1, 2, 3))), (3, (0.35, 0.6), f_fern((7, 0, 1))), (3, (0.35, 0.6), f_bush((0, 1, 2, 3, 7), (0, 3, 5), (4, 5, 6))),
                 (1.5, (0.2, 0.45), f_rock()), (0.8, (0.3, 0.45), f_block())])
    for k in range(10):
        p = spot(1.3, (10.8, 18.5), (-8.0, 9.0))
        if p: palm(p[0], p[1], rnd.uniform(3.0, 4.2))
    for k in range(5):
        p = spot(1.8, (13.0, 19.0), (-8.0, 9.0))
        if p: tree(p[0], p[1], rnd.uniform(3.0, 3.8), rnd.uniform(1.6, 2.0), tiles=(0, 1, 2, 3, 7), shape='heart', leaf_len=0.48)
    for k in range(16):
        p = band(0.7)
        if p: ear(p[0], p[1], rnd.uniform(0.8, 1.3))
    tufts(600, (0, 1, 2, 3, 7), 0.32, near=near_seam()); tufts(300, (0, 1, 2, 3, 7), 0.32)
elif THEME == 'astral':
    curb('accent', 0.1, 0.3, 0.05, 0.18)
    def post(x, y):
        z0 = gz(x, y); box('stone', x, y, z0 - 0.03, 0.22, 0.22, 0.62, bev=0.03); ball('metal', x, y, z0 + 0.68, 0.09, 1, 2)
    for sx in (-1, 1):
        y = -6.0
        while y <= 6.05:
            post(sx * 9.85, y); y += 0.62
        box('stone', sx * 9.85, 0, -0.03 + 0.5, 0.16, 12.2, 0.1, bev=0.02)
        TAKEN.extend([(sx * 9.85, y, 0.2) for y in range(-6, 7)])
    for sy in (-1, 1):
        x = -9.85
        while x <= 9.9:
            post(x, sy * 6.05); x += 0.62
        box('stone', 0, sy * 6.05, -0.03 + 0.5, 19.8, 0.16, 0.1, bev=0.02)
    for sx in (-1, 1):
        for y in (-3.6, 0.4, 4.4):
            x = sx * 9.35; cyl('stone', x, y, -0.03, 0.34, 0.26, 20); cyl('accent', x, y, 0.2, 0.36, 0.06, 20)
            bush(x, y, 0.36, tiles=(0, 1, 2, 3), n=26, flowers=4, petal_tiles=(4, 5, 6), z=0.22)
            TAKEN.append((x, y, 0.45))
    fringe(40, [(3, (0.2, 0.32), f_bush((0, 1, 2, 3), (2, 3), (4, 5, 6))), (2, (0.15, 0.3), f_crystal())], x0=8.9, x1=9.62, ends=0.3)
    light(-9.4, 2.4, 0.9, LOOK['glow_a'], 1.4, 4.0); light(9.4, -1.6, 0.9, LOOK['glow_a'], 1.4, 4.0)
    for (x, y, z, r) in [(-12.4, -2.5, -1.2, 1.2), (-15.8, 3.2, -3.0, 1.9), (-11.8, 4.4, -1.6, 0.9), (12.2, 2.6, -1.3, 1.3),
                         (15.6, -3.0, -2.8, 1.8), (11.8, -4.6, -1.8, 1.0), (-18.4, -4.6, -4.2, 2.2), (18.6, 5.2, -4.0, 2.0)]:
        cyl('stone', x, y, z - r * 1.6, r * 0.15, r * 1.6, 9, r2=r)
        cyl('ground', x, y, z, r * 1.02, 0.08, 24)
        crystals(x + rnd.uniform(-0.3, 0.3) * r, y + rnd.uniform(-0.3, 0.3) * r, r * 0.8, 'glowa', z=z + 0.05)
        for k in range(int(r * 3)):
            a = rnd.random() * 6.283; s = rnd.uniform(0.3, 0.85) * r
            bush(x + math.cos(a) * s, y + math.sin(a) * s, rnd.uniform(0.2, 0.35), tiles=(0, 1, 2, 3), n=14, flowers=2, z=z + 0.05)
    light(-12.4, -2.5, -0.3, LOOK['glow_a'], 1.6, 5.0); light(12.2, 2.6, -0.4, LOOK['glow_a'], 1.6, 5.0)
    for k in range(420):
        x = rnd.uniform(-26, 26); y = rnd.uniform(-12, 14)
        if abs(x) < 10.4 and abs(y) < 6.5: continue
        ball('glowb' if rnd.random() < 0.8 else 'glowa', x, y, rnd.uniform(-12, -4), rnd.uniform(0.025, 0.07), 1, 1)
    cyl('water', 0, 0, -13.0, 40, 0.02, 8)
elif THEME == 'frost':
    curb()
    for (x, y, r) in [(-12.6, 3.2, 1.3), (12.8, -3.4, 1.2)]:
        for k in range(16):
            a = k / 16 * 6.283; tiers = 1 + int(3 * abs(math.sin(k * 0.9)))
            for t in range(tiers):
                box('stone', x + math.cos(a) * r, y + math.sin(a) * r, gz(x, y) - 0.1 + t * 0.36, 0.55, 0.5, 0.36, a + math.pi / 2, bev=0.03, jag=0.05)
            mound('accent', x + math.cos(a) * r, y + math.sin(a) * r, gz(x, y) - 0.12 + tiers * 0.36, 0.3, 0.3, 0.14, sub=2)
        mound('accent', x, y, gz(x, y) - 0.05, r * 0.9, r * 0.9, 0.5)
        TAKEN.append((x, y, r + 0.5))
    px, py = 12.2, 3.0; CARVE.append((px, py, 1.5, 0.12))
    for k in range(18):
        a = k / 18 * 6.283; s = 0.26 + rnd.random() * 0.16
        rock('stone', px + math.cos(a) * 1.75, py + math.sin(a) * 1.4, -0.05, s, 0.6)
    cyl('water', px, py, -0.1, 1.65, 0.02, 40); TAKEN.append((px, py, 2.1))
    brazier(-10.0, -1.0, 'glowb', power=2.4); TAKEN.append((-10.0, -1.0, 0.6))
    brazier(10.0, 1.6, 'glowb', power=2.4); TAKEN.append((10.0, 1.6, 0.6))
    def snowrock(x, y, r):
        rock('stone', x, y, gz(x, y), r, 0.55); mound('accent', x, y, gz(x, y) + r * 0.12, r * 0.8, r * 0.75, r * 0.4, sub=2)
    def drift(x, y, r): mound('accent', x, y, gz(x, y) - 0.05, r * 1.2, r * rnd.uniform(1.0, 2.0), r * 0.45)
    def smallpine(x, y, r): pine(x, y, rnd.uniform(1.2, 2.0), r)
    def log(x, y, r):
        a = rnd.random() * 6.283; cyl('bark', x, y, gz(x, y) + 0.12, 0.14, r * 2.6, 12, rot=(math.radians(90), 0, a), smooth=True)
        mound('accent', x, y, gz(x, y) + 0.16, r * 1.2, 0.25, 0.12, sub=2)
    fringe(100, [(3, (0.4, 0.8), drift), (3, (0.3, 0.6), snowrock), (2.5, (0.5, 0.75), smallpine), (1.5, (0.2, 0.4), f_crystal(('glowa',))),
                 (0.8, (0.4, 0.6), log)])
    light(-10.0, 4.4, 1.0, LOOK['glow_a'], 1.2, 4.5)
    for k in range(18):
        p = spot(1.2, (11.0, 19.0), (-8.0, 9.0))
        if p: pine(p[0], p[1], rnd.uniform(2.4, 3.6), rnd.uniform(1.0, 1.4))
elif THEME == 'ember':
    curb('stone', 0.14)
    RIVERS.append(meander([(-10.3, 14.0, 0.26), (-10.2, 6.0, 0.3), (-10.6, 0.0, 0.34), (-10.1, -5.0, 0.32), (-10.8, -12.0, 0.4)], 0.3, wobble=0.45, seed=1.0))
    RIVERS.append(meander([(10.4, 14.0, 0.26), (10.2, 5.0, 0.3), (10.7, -1.0, 0.34), (10.2, -6.0, 0.32), (10.9, -12.0, 0.4)], 0.3, wobble=0.45, seed=2.0))
    for line in RIVERS:
        ribbon('water', line, gz, 0.04)
        for i in range(len(line)):
            x, y, w = line[i]
            if any(abs(y - t) < 0.3 for t in (-4.0, 0.0, 4.0)) and not any(abs(L[1] - y) < 2 and abs(L[0] - x) < 1 for L in point_lights):
                light(x, y, 0.8, LOOK['glow_a'], 2.0, 5.5)
    def colcluster(x, y, r, hmax=None):
        hmax = hmax or r * 1.5
        for i in range(int(4 + r * 9)):
            a = rnd.random() * 6.283; s = rnd.random() ** 0.7 * r
            px, py = x + math.cos(a) * s, y + math.sin(a) * s
            if outside(px, py) < 0.15: continue
            hh = hmax * (1 - s / r * 0.7) * rnd.uniform(0.5, 1.0)
            cyl('stone', px, py, gz(px, py) - 0.1, rnd.uniform(0.18, 0.3), hh + 0.1, 6, 0.7, (0, 0, rnd.random()))
    def obsidian(x, y, r):
        shard('accent', x, y, gz(x, y) - 0.05, r * 0.4, r * rnd.uniform(1.6, 2.6), 5, (rnd.uniform(-0.3, 0.3), rnd.uniform(-0.3, 0.3)), rnd.random() * 3, 0.45)
        for k in range(3):
            a = rnd.random() * 6.283
            shard('accent', x + math.cos(a) * r * 0.5, y + math.sin(a) * r * 0.5, gz(x, y) - 0.05, r * 0.22, r * rnd.uniform(0.6, 1.2), 5,
                  (math.sin(a) * 0.5, -math.cos(a) * 0.5), rnd.random() * 3, 0.5)
    fringe(70, [(3, (0.35, 0.6), colcluster), (2, (0.25, 0.45), obsidian), (2.5, (0.2, 0.45), f_rock(0.5, rough=0.5))], x0=8.95, x1=9.7, ends=0.3)
    fringe(60, [(3, (0.6, 1.3), colcluster), (2, (0.3, 0.6), obsidian), (2, (0.25, 0.55), f_rock(0.5, rough=0.5))], x0=11.0, x1=14.0, ends=0.0)
    for k in range(14):
        p = spot(1.4, (13.0, 19.0), (-8.0, 9.0))
        if p: colcluster(p[0], p[1], rnd.uniform(1.0, 1.6), rnd.uniform(1.4, 2.6))
    for k in range(6):
        p = spot(1.0, (11.2, 19.0), (-8.0, 9.0))
        if p: deadtree(p[0], p[1], rnd.uniform(2.0, 2.8), 3)
elif THEME == 'crypt':
    curb()
    fence(-9.75, -5.6, -9.75, 5.8); fence(9.75, -5.6, 9.75, 5.8)
    for sx in (-1, 1):
        for y in (-5.6, 5.8):
            x = sx * 9.75; z0 = gz(x, y)
            box('stone', x, y, z0 - 0.05, 0.42, 0.42, 1.3, bev=0.03); box('stone', x, y, z0 + 1.25, 0.52, 0.52, 0.12, bev=0.02)
            ball('glowb', x, y, z0 + 1.48, 0.12, 1, 2)
        TAKEN.extend([(sx * 9.75, y, 0.15) for y in range(-6, 7)])
    def candles(x, y, r):
        for c in range(rnd.randint(2, 5)):
            cx, cy = x + rnd.uniform(-r, r) * 0.6, y + rnd.uniform(-r, r) * 0.6
            cyl('stone', cx, cy, gz(cx, cy) - 0.02, 0.03, rnd.uniform(0.1, 0.24), 8)
            shard('glowa', cx, cy, gz(cx, cy) + 0.24, 0.02, 0.06, 6, tip=0.7)
    def grave(x, y, r): tomb(x, y, r * 1.2, rnd.uniform(0.55, 0.95), rnd.uniform(-0.25, 0.25), rnd.uniform(-0.15, 0.15))
    fringe(60, [(3, (0.25, 0.5), f_bush((0, 1, 2, 3), (0, 0, 2))), (2, (0.15, 0.3), candles), (2, (0.2, 0.4), f_rock()), (1.5, (0.3, 0.5), f_fern((7, 2, 0)))],
           x0=8.95, x1=9.55, ends=0.35)
    fringe(70, [(5, (0.4, 0.55), grave), (1.5, (0.3, 0.6), f_bush((0, 1, 2, 3), (0, 3))), (1, (0.2, 0.3), candles)], x0=10.1, x1=13.5, ends=0.0)
    mx, my = -15.0, 4.2
    box('stone', mx, my, gz(mx, my) - 0.1, 3.2, 2.6, 0.3, bev=0.04); box('stone', mx, my + 0.2, gz(mx, my) + 0.2, 2.6, 2.0, 2.0, bev=0.05, jag=0.05)
    box('stone', mx, my + 0.2, gz(mx, my) + 2.2, 3.0, 2.4, 0.35, bev=0.05); box('accent', mx, my - 0.82, gz(mx, my) + 0.25, 0.9, 0.06, 1.3, bev=0.01, cuts=0)
    TAKEN.append((mx, my, 2.0))
    for (x, y) in [(-10.25, -2.0), (10.25, 2.4), (-10.25, 3.4), (10.25, -3.8)]:
        if free(x, y, 0.1, -0.5): lamppost(x, y, 1.6, 'glowa', 1.5); TAKEN.append((x, y, 0.3))
    for k in range(9):
        p = spot(1.3, (12.0, 19.0), (-8.0, 9.0))
        if p: deadtree(p[0], p[1], rnd.uniform(2.4, 3.2), 4, leaves=2)
    tufts(600, (0, 1, 3, 7), 0.28, near=near_seam()); tufts(300, (0, 1, 3, 7), 0.28)
elif THEME == 'sandstone':
    for sx in (-1, 1):
        for y in range(-5, 5):
            box('stone', sx * 9.2 + rnd.uniform(-0.02, 0.02), y + 0.5, -0.06, 0.72, 0.97, 0.07, rnd.uniform(-0.01, 0.01), bev=0.02, cuts=0)
    for sy in (-1, 1):
        for x in range(-9, 9):
            box('stone', x + 0.5, sy * 5.35, -0.06, 0.97, 0.72, 0.07, rnd.uniform(-0.01, 0.01), bev=0.02, cuts=0)
    for sx in (-1, 1):
        for y in (-3.3, 0.0, 3.3):
            x = sx * 10.1; z0 = gz(x, y)
            box('stone', x, y, z0 - 0.06, 0.9, 2.2, 0.5, bev=0.04); box('accent', x, y, z0 + 0.4, 0.97, 2.27, 0.1, bev=0.02)
            for k in range(4):
                bush(x + rnd.uniform(-0.15, 0.15), y - 0.8 + k * 0.53, 0.42, tiles=(0, 1, 2, 3, 7), n=34, flowers=4, petal_tiles=(4, 5, 6), z=z0 + 0.45)
            TAKEN.append((x, y, 1.2))
        for y in (-4.95, -1.65, 1.65, 4.95):
            x = sx * 10.1; z0 = gz(x, y)
            box('stone', x, y, z0 - 0.06, 0.5, 0.5, 0.62, bev=0.03); cyl('metal', x, y, z0 + 0.56, 0.17, 0.2, 16, r2=0.24)
            ball('metal', x, y, z0 + 0.88, 0.2, 1.0, 2)
            TAKEN.append((x, y, 0.35))
    for k in range(12):
        p = spot(1.3, (11.4, 19.0), (-8.0, 9.0))
        if p: palm(p[0], p[1], rnd.uniform(3.0, 4.2), tiles=(0, 1, 2, 3, 7))
    for (x, y) in [(-14.5, 5.5), (15.5, -5.0)]:
        z0 = gz(x, y); box('stone', x, y, z0 - 0.2, 1.1, 1.1, 0.6, bev=0.04)
        cyl('stone', x, y, z0 + 0.4, 0.42, 3.0, 4, r2=0.22, rot=(0, 0, math.radians(45))); cyl('metal', x, y, z0 + 3.4, 0.24, 0.4, 4, r2=0.0, rot=(0, 0, math.radians(45)))
        TAKEN.append((x, y, 0.9))
    fringe(50, [(2, (0.3, 0.6), f_rock(0.45, rough=0.45)), (3, (0.3, 0.5), lambda x, y, r: fern(x, y, r * 1.3, n=7, tiles=(3, 7))),
                (2, (0.35, 0.55), f_bush((0, 1, 2, 3, 7), (0, 2, 4), (4, 5, 6)))], x0=10.8, x1=13.0, ends=0.0)
    fringe(30, [(2, (0.3, 0.5), f_bush((0, 1, 2, 3, 7), (0, 3), (4, 5, 6))), (1, (0.2, 0.4), f_rock(0.45))], x0=0.0, x1=9.6, ends=1.0)
    for k in range(14):
        p = band(0.6, test=lambda x, y: abs(x) > 11.0 or abs(y) > 6.2)
        if p: rock('stone', p[0], p[1], gz(*p), rnd.uniform(0.25, 0.7), 0.45, rough=0.45)
elif THEME == 'river':
    RIVERS.append(meander([(-8.6, -0.87, 0.19), (-12.0, -1.6, 0.21), (-15.5, -0.6, 0.24), (-19.0, -2.4, 0.26), (-26.0, -1.8, 0.3)], 0.2, wobble=0.5, seed=4.0))
    for line in RIVERS:
        ribbon('water', line, gz, 0.03)
        for i in range(0, len(line), 2):
            x, y, w = line[i]
            for s in (-1, 1):
                if rnd.random() < 0.6:
                    rock('stone', x + rnd.gauss(0, 0.1), y + s * (w + 0.06 + rnd.random() * 0.08), gz(x, y), rnd.uniform(0.03, 0.06), 0.6, sub=1)
    for (x, y, r, h) in [(-11.4, 6.0, 2.2, 1.2), (-14.6, 5.0, 2.4, 1.2), (-10.0, 7.4, 1.6, 1.0), (-13.2, 8.6, 2.8, 1.1), (-17.0, 7.6, 2.2, 1.3)]:
        rock('stone', x, y, gz(x, y), r, h, sub=3, rough=0.45)
        TAKEN.append((x, y, r * 0.9))
    for (x, y, r) in [(10.8, 4.8, 1.0), (13.2, 3.2, 1.5), (12.0, 7.6, 1.4), (15.4, 6.4, 1.0), (15.8, 1.2, 1.1)]:
        z0 = gz(x, y); hh = 0.0
        for k in range(3):
            rr = r * (1 - 0.12 * k); th = rnd.uniform(0.25, 0.36)
            cyl('accent', x, y, z0 - 0.1 + hh, rr, th + 0.1, 28, 0.5, r2=rr * 0.93); hh += th
        cyl('ground', x, y, z0 + hh, r * 0.74, 0.03, 28)
        TAKEN.append((x, y, r + 0.2))
    def mini(x, y, r=0.12):
        if rnd.random() < 0.55: pine(x, y, rnd.uniform(0.35, 0.6), rnd.uniform(0.13, 0.2), tiles=(0, 2, 7), seg=2)
        else: tree(x, y, rnd.uniform(0.3, 0.5), rnd.uniform(0.16, 0.24), tiles=(0, 1, 2, 3) if rnd.random() < 0.85 else (4, 5, 6),
                   leaves=50, leaf_len=0.08, shape='heart', seg=2)
    def forest(cx, cy, n, spread):
        for k in range(n):
            p = (cx + rnd.gauss(0, spread), cy + rnd.gauss(0, spread * 0.8))
            if not free(p[0], p[1], 0.12, -0.1): continue
            TAKEN.append((p[0], p[1], 0.12)); mini(*p)
    for (cx, cy, n, s) in [(-9.6, -4.0, 70, 0.8), (-9.8, 2.6, 60, 0.7), (-10.4, -2.6, 30, 0.6), (9.6, -1.0, 80, 0.8), (9.8, 3.6, 50, 0.7),
                           (9.7, -4.4, 60, 0.8), (-13.5, -6.0, 70, 1.4), (-16.5, 1.6, 60, 1.4), (13.0, -4.6, 80, 1.4), (16.5, -1.6, 60, 1.6),
                           (0.0, 6.0, 70, 2.6), (-6.0, 6.0, 40, 1.6), (6.0, -6.0, 50, 2.0), (-4.0, -6.0, 40, 1.8), (18.0, 4.0, 40, 1.4), (-19.0, -5.0, 40, 1.6)]:
        forest(cx, cy, n, s)
    for k in range(60):
        p = band(0.12)
        if p: mini(*p)
    CARVE.append((12.4, -6.8, 1.0, 0.06))
    cyl('water', 12.4, -6.8, -0.04, 1.1, 0.02, 32)
    tufts(500, (0, 1, 3), 0.09, near=near_seam(3.0)); tufts(300, (0, 1, 3), 0.09)

build_ground()
SURROUND_LIGHTS = len(point_lights)       # the board's own lights are added after this, for the preview only

# ---------------------------------------------------------------- the board itself, for the preview
def board_material(name):
    n = name.split('.')[0]
    if n.startswith('Floor'):
        if find_tex('floor_emission'):
            return material('BFloor', 'floor_albedo', 'floor_normal', 0.6, emission_tex='floor_emission',
                            estrength={'astral': 3.0, 'frost': 1.2, 'ember': 4.0, 'crypt': 2.5}.get(THEME, 1.0))
        return material('BFloor', 'floor_albedo', 'floor_normal', 0.8)
    for k, key in [('Masonry', 'stone'), ('Mosaic', 'accent'), ('Leaves', 'leaf'), ('Canopy', 'leaf'), ('Water', 'water'),
                   ('Metal', 'metal'), ('GlowA', 'glowa'), ('GlowB', 'glowb')]:
        if n.startswith(k): return M[key]
    return M['stone']
if os.path.exists(DIRS[0] + 'board.fbx'):
    bpy.ops.import_scene.fbx(filepath=DIRS[0] + 'board.fbx')
    for ob in list(scene.objects):
        if ob.type != 'MESH': continue
        n = ob.name; ob.data.materials.clear(); ob.data.materials.append(board_material(n))
        if n.startswith('Canopy'): ob.visible_camera = False; ob.visible_glossy = False; ob.visible_diffuse = False
        ob.name = 'Board_' + n
    try:
        lj = json.load(open(DIRS[0] + 'lights.json'))
        for L in lj.get('lights', []):
            light(L['x'], L['z'], L['y'], (L['r'], L['g'], L['b']), L['intensity'], L['range'])
    except Exception: pass
else:
    p = find_tex('painting')
    if p:
        bm = bmesh.new(); bmesh.ops.create_grid(bm, x_segments=1, y_segments=1, size=0.5)
        for v in bm.verts: v.co.x *= FX * 2; v.co.y *= FY * 2
        uvl = bm.loops.layers.uv.verify()
        for f in bm.faces:
            for lp in f.loops: lp[uvl].uv = (lp.vert.co.x / (FX * 2) + 0.5, lp.vert.co.y / (FY * 2) + 0.5)
        me = bpy.data.meshes.new('Painting'); bm.to_mesh(me); bm.free()
        ob = bpy.data.objects.new('Board_Painting', me); scene.collection.objects.link(ob)
        m = bpy.data.materials.new('Painting'); m.use_nodes = True; nt = m.node_tree
        for nd in list(nt.nodes):
            if nd.type == 'BSDF_PRINCIPLED': nt.nodes.remove(nd)
        t = nt.nodes.new('ShaderNodeTexImage'); t.image = bpy.data.images.load(p)
        em = nt.nodes.new('ShaderNodeEmission'); nt.links.new(t.outputs['Color'], em.inputs['Color'])
        nt.links.new(em.outputs['Emission'], nt.nodes['Material Output'].inputs['Surface'])
        me.materials.append(m)

# ---------------------------------------------------------------- objects, lights, camera
SURROUND = []
for key, name in NAMES.items():
    bm = G[key]
    if len(bm.verts) == 0: bm.free(); continue
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    ob = bpy.data.objects.new(name, me); scene.collection.objects.link(ob); me.materials.append(M[key]); SURROUND.append(ob)
sun_d = bpy.data.lights.new('Sun', 'SUN'); sun_d.energy = LOOK['sun_e']; sun_d.angle = math.radians(3.0); sun_d.color = LOOK['sun_col']
sun = bpy.data.objects.new('Sun', sun_d); scene.collection.objects.link(sun)
sun.rotation_euler = to_light.to_track_quat('Z', 'Y').to_euler()
for i, (x, y, z, col, inten, rng_) in enumerate(point_lights):
    pd = bpy.data.lights.new('P%d' % i, 'POINT'); pd.energy = inten * 38; pd.color = col; pd.shadow_soft_size = 0.25
    po = bpy.data.objects.new('P%d' % i, pd); scene.collection.objects.link(po); po.location = (x, y, z)
world = bpy.data.worlds.new('W'); scene.world = world; world.use_nodes = True
bg = world.node_tree.nodes['Background']; bg.inputs['Color'].default_value = (*LOOK['sky'], 1); bg.inputs['Strength'].default_value = LOOK['sky_e']
# the game's table camera: 20 m from the centre, tilted 12 degrees, showing at least 16 x 9 m at any window shape
TILT = math.radians(12); DIST = 20.0
hf = 2 * math.atan(8.0 / DIST); vf = max(2 * math.atan(math.tan(hf / 2) / ASPECT), 2 * math.atan(4.5 / DIST))
cam_d = bpy.data.cameras.new('Cam'); cam_d.sensor_fit = 'VERTICAL'; cam_d.angle_y = vf; cam_d.clip_end = 80
cam = bpy.data.objects.new('Cam', cam_d); scene.collection.objects.link(cam)
cam.location = (0, -DIST * math.sin(TILT), DIST * math.cos(TILT)); cam.rotation_euler = (TILT, 0, 0); scene.camera = cam
scene.render.resolution_x = RX; scene.render.resolution_y = int(round(RX / ASPECT))
scene.render.engine = 'CYCLES'; scene.cycles.device = 'CPU'; scene.cycles.samples = max(1, SAMPLES)
scene.cycles.use_denoising = True; scene.cycles.max_bounces = 4
scene.view_settings.view_transform = 'AgX'; scene.view_settings.look = 'AgX - Medium High Contrast'
if PNG != '-' and SAMPLES > 0:
    scene.render.filepath = PNG; scene.render.image_settings.file_format = 'PNG'
    bpy.ops.render.render(write_still=True); print('rendered', PNG)

# ---------------------------------------------------------------- export for Unity
os.makedirs(OUT, exist_ok=True)
json.dump({"lights": [{"x": x, "y": z, "z": y, "r": c[0], "g": c[1], "b": c[2], "intensity": i_, "range": r_}
                      for (x, y, z, c, i_, r_) in point_lights[:SURROUND_LIGHTS]]}, open(OUT + 'surround_lights.json', 'w'), indent=1)
# a reference floor the same size as the board's (Unity lines the two models up by it, then hides it), and two
# tiny markers far outside the view that tell Unity which way is up and which side is far, as on the boards
def plate(name, pts, z):
    bm = bmesh.new(); vs = [bm.verts.new((x, y, z)) for (x, y) in pts]; bm.faces.new(vs)
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    ob = bpy.data.objects.new(name, me); scene.collection.objects.link(ob); return ob
ref = [plate('Floor', [(-FX, -FY), (FX, -FY), (FX, FY), (-FX, FY)], 0.0),
       plate('Masonry', [(0, 40), (0.01, 40), (0.01, 40.01)], -1.0),
       plate('Leaves', [(0, 40), (0.01, 40), (0.01, 40.01)], 3.0)]
for ob in scene.objects: ob.select_set(ob in SURROUND or ob in ref)
bpy.ops.export_scene.fbx(filepath=OUT + 'surround.fbx', use_selection=True, object_types={'MESH'}, axis_forward='-Z', axis_up='Y',
                         apply_scale_options='FBX_SCALE_UNITS', bake_space_transform=True, use_mesh_modifiers=True,
                         mesh_smooth_type='FACE', path_mode='STRIP', embed_textures=False, add_leaf_bones=False)
for ob in SURROUND: print(ob.name, len(ob.data.polygons))
print('exported', OUT + 'surround.fbx', 'lights', SURROUND_LIGHTS)
