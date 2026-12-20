# Clears keepclear.py's spots out of a board.fbx that is already built, without building the board again:
# the pieces that rise into a spot go, the way the builders' keepclear.clear() removes them, and so does whatever
# rested on them (a trim or cap left floating). The board is exported again with its builder's FBX settings.
#   python3 clear_board.py <board.fbx> <out.fbx> [zone filter, default 4p: only the four-player Commander spots]
import sys, bpy, bmesh
import os; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import keepclear
ONLY = sys.argv[3] if len(sys.argv) > 3 else '4p'
keepclear.ZONES = [z for z in keepclear.ZONES if ONLY in z[0]]
src, dst = sys.argv[1], sys.argv[2]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=src)

def islands(bm):
    bm.verts.ensure_lookup_table(); bm.verts.index_update()
    seen = set()
    for v in bm.verts:
        if v.index in seen: continue
        stack = [v]; seen.add(v.index); isl = []
        while stack:
            a = stack.pop(); isl.append(a)
            for e in a.link_edges:
                b = e.other_vert(a)
                if b.index not in seen: seen.add(b.index); stack.append(b)
        yield isl

def bbox(isl):
    xs = [p.co.x for p in isl]; ys = [p.co.y for p in isl]; zs = [p.co.z for p in isl]
    return min(xs), max(xs), min(ys), max(ys), min(zs), max(zs)

meshes = []
removed_boxes = []
for ob in list(bpy.context.scene.objects):
    if ob.type != 'MESH': continue
    M = ob.matrix_world.copy()
    bm = bmesh.new(); bm.from_mesh(ob.data); bm.transform(M)
    doomed = []
    for isl in islands(bm):
        if any(keepclear.blocked(p.co.x, p.co.y, p.co.z) for p in isl):
            doomed.extend(isl); removed_boxes.append(bbox(isl))
    meshes.append([ob, M, bm, doomed])
# second pass: pieces that floated on a removed piece (off the floor, inside its footprint)
extra = 0
for m in meshes:
    ob, M, bm, doomed = m
    ids = set(v.index for v in doomed)
    for isl in islands(bm):
        if isl[0].index in ids: continue
        x0, x1, y0, y1, z0, z1 = bbox(isl)
        if z0 < 0.03: continue
        cx, cy = (x0 + x1) / 2, (y0 + y1) / 2
        for (a0, a1, b0, b1, c0, c1) in removed_boxes:
            if a0 - 0.05 <= cx <= a1 + 0.05 and b0 - 0.05 <= cy <= b1 + 0.05 and z0 <= c1 + 0.05:
                doomed.extend(isl); extra += 1; break
total = 0
for ob, M, bm, doomed in meshes:
    if doomed:
        bmesh.ops.delete(bm, geom=list(set(doomed)), context='VERTS')
        bm.transform(M.inverted()); bm.to_mesh(ob.data); ob.data.update(); total += 1
    bm.free()
print('removed pieces', len(removed_boxes), 'floating', extra)
for ob in bpy.context.scene.objects: ob.select_set(ob.type == 'MESH')
if 'orrery' in src:     # build_orrery.py's own settings
    bpy.ops.export_scene.fbx(filepath=dst, object_types={'MESH'}, axis_forward='-Z', axis_up='Y', apply_scale_options='FBX_SCALE_UNITS',
                             bake_space_transform=True, add_leaf_bones=False, bake_anim=False, path_mode='STRIP')
else: bpy.ops.export_scene.fbx(filepath=dst, use_selection=True, object_types={'MESH'}, axis_forward='-Z', axis_up='Y',
                         apply_scale_options='FBX_SCALE_UNITS', bake_space_transform=True, use_mesh_modifiers=True,
                         mesh_smooth_type='FACE', path_mode='STRIP', embed_textures=False, add_leaf_bones=False)
