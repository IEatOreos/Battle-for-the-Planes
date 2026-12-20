# Spots on the table that the game draws on: the card piles (library, graveyard, exile) of both players,
# the opponent's name and the opponent's hand of card backs. Boards keep these free of raised props.
#
# RULE FOR EVERY BOARD: each player has a dedicated library spot - flat floor at table height, with nothing
# under or around it. Plan the board's props around these spots, and keep this list in step with the game:
# the wide view (4-player Commander) and the closer 1v1 view put the piles in different places.
# Table metres, x right, y toward the far side; the table is 16 x 9 m centred on 0. Then a margin, and the height
# a piece may reach there: the piles stand straight on the floor, so nothing at all may rise under them.
import bmesh

ZONES = [
    # wide view
    ('your piles',      -7.50, -4.98, -3.77, -2.53, 0.15, 0.005),
    ('opponent piles',   1.61,  4.13,  3.16,  4.39, 0.15, 0.005),
    # closer 1v1 view (camera 15 degrees off overhead at 11 m); the game gives these in table units, 120 per metre
    ('your piles 1v1',            -5.16, -3.26, -2.96, -2.14, 0.15, 0.005),
    ('opponent piles 1v1',         2.61,  4.51,  2.575, 3.39, 0.15, 0.005),
    ('your command zone 1v1',     -5.40, -4.76, -1.36, -0.46, 0.15, 0.005),
    ('opponent command zone 1v1', -5.63, -4.99,  0.48,  1.38, 0.15, 0.005),
    # four-player Commander (the wide view): you at the bottom and the AI across use the wide view's piles above;
    # the AIs on your left and right sit at the table's short ends, turned to face the middle, with their piles
    # in a column toward the far corner and their command zone just below it (Board.cs, Layout.Four)
    ('left seat piles 4p',       -7.70, -6.88,  2.62,  4.38, 0.15, 0.005),
    ('right seat piles 4p',       6.88,  7.70,  2.62,  4.38, 0.15, 0.005),
    ('your command zone 4p',     -5.20, -4.30, -3.90, -2.76, 0.15, 0.005),
    ('across command zone 4p',   -4.37, -3.47,  3.10,  4.24, 0.15, 0.005),
    ('left seat command zone 4p',  -7.67, -6.67,  1.80,  2.70, 0.15, 0.005),
    ('right seat command zone 4p',  6.67,  7.67,  1.80,  2.70, 0.15, 0.005),
    ('opponent name',    4.10,  6.80,  3.50,  4.00, 0.10, 0.04),
    ('opponent hand',   -2.50,  1.50,  4.20,  5.50, 0.10, 0.04),
]

def blocked(x, y, z):
    for (_, x0, x1, y0, y1, m, h) in ZONES:
        if z > h and x0 - m <= x <= x1 + m and y0 - m <= y <= y1 + m: return True
    return False

def in_piles(x, y):
    """inside a card pile footprint itself (no margin), for builders that must sink a stone rather than remove it"""
    for (name, x0, x1, y0, y1, m, h) in ZONES:
        if 'piles' in name and x0 <= x <= x1 and y0 <= y <= y1: return True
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
            xs = [p.co.x for p in island]; ys = [p.co.y for p in island]
            if max(xs) - min(xs) > 0.35 or max(ys) - min(ys) > 0.35:      # a big piece: the layout should move it instead
                print('keepclear: big piece in %s at x %.2f..%.2f y %.2f..%.2f, %.2f m high' % (label, min(xs), max(xs), min(ys), max(ys), max(p.co.z for p in island)))
    if doomed: bmesh.ops.delete(bm, geom=doomed, context='VERTS')
    if pieces: print('keepclear: removed %d pieces from %s' % (pieces, label))
    return pieces
