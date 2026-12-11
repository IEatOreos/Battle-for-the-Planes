# Spots on the table that the game draws on: the card piles (library, graveyard, exile) of both players,
# the opponent's name and the opponent's hand of card backs. Boards keep these free of raised props.
# Table metres, x right, y toward the far side; the table is 16 x 9 m centred on 0. Then a margin, and the height
# a piece may reach there: the piles stand straight on the floor, so nothing at all may rise under them.
import bmesh

ZONES = [
    ('your piles',      -7.50, -4.98, -3.77, -2.53, 0.15, 0.005),
    ('opponent piles',   1.61,  4.13,  3.16,  4.39, 0.15, 0.005),
    ('opponent name',    4.10,  6.80,  3.50,  4.00, 0.10, 0.04),
    ('opponent hand',   -2.50,  1.50,  4.20,  5.50, 0.10, 0.04),
]

def blocked(x, y, z):
    for (_, x0, x1, y0, y1, m, h) in ZONES:
        if z > h and x0 - m <= x <= x1 + m and y0 - m <= y <= y1 + m: return True
    return False

def clear(bm, label=''):
    """Deletes each loose piece of bm that rises above a zone's height limit (metres over the floor) inside it.
    Under the piles nothing may rise; under the name and hand, flat things such as leaf litter stay. Returns the number of pieces removed."""
    bm.verts.ensure_lookup_table(); bm.verts.index_update()
    seen = set(); doomed = []; pieces = 0
    for v in bm.verts:
        if v.index in seen: continue
        stack = [v]; seen.add(v.index); island = []
        while stack:
            a = stack.pop(); island.append(a)
            for e in a.link_edges:
                b = e.other_vert(a)
                if b.index not in seen: seen.add(b.index); stack.append(b)
        if any(blocked(p.co.x, p.co.y, p.co.z) for p in island):
            doomed.extend(island); pieces += 1
    if doomed: bmesh.ops.delete(bm, geom=doomed, context='VERTS')
    if pieces: print('keepclear: removed %d pieces from %s' % (pieces, label))
    return pieces
