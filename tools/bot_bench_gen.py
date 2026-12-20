#!/usr/bin/env python3
"""Writes bot bench scenarios for flagged cards from templates, by reading each card's script.

Usage: python3 tools/bot_bench_gen.py zone-moves CARDS.txt OUT.txt
  CARDS.txt: one card name per line (the flagged cards to try).
Each card gets one board on which its effect is the right play (the opponent's Serra Angel to bounce or exile, a
Serra Angel in its graveyard to bring back, one in its library to fetch), with the lands its cost needs. Cards the
templates don't fit are listed on stderr and left out. The scenarios use the bench format (see
server/src/main/resources/planes/ai/bench/tap-or-untap.txt); a card passes only if the bot casts it and the result
check holds.
"""
import os
import re
import sys

CARDS = os.path.join(os.path.dirname(__file__), '..', 'forge', 'forge-gui', 'res', 'cardsfolder')
BASIC = {'W': 'Plains', 'U': 'Island', 'B': 'Swamp', 'R': 'Mountain', 'G': 'Forest', 'C': 'Wastes'}


def index():
    idx = {}
    for dp, _, fn in os.walk(CARDS):
        for f in fn:
            if not f.endswith('.txt'):
                continue
            p = os.path.join(dp, f)
            with open(p, errors='ignore') as fh:
                for line in fh:
                    if line.startswith('Name:'):
                        idx.setdefault(line[5:].strip(), p)
                        break
    return idx


def lands_for(cost, main='W'):
    """Basic lands that pay a mana cost like '2 U U' or 'X R', plus one spare."""
    lands = []
    generic = 0
    for tok in cost.split():
        if tok.isdigit():
            generic += int(tok)
        elif tok == 'X':
            generic += 3
        else:
            sym = tok.split('/')[0]
            if len(sym) == 2 and sym[0] in BASIC:
                sym = sym[0]  # a hybrid written 'UB'
            if sym in BASIC:
                lands.append(BASIC[sym])
                main = sym if sym != 'C' else main
            elif sym.isdigit():
                generic += int(sym)
    lands += [BASIC[main]] * (generic + 1)
    return lands


def main_color(cost):
    for tok in cost.split():
        sym = tok.split('/')[0]
        if len(sym) == 1 and sym in 'WUBRG':
            return sym
        if len(sym) == 2 and sym[0] in 'WUBRG':
            return sym[0]
    return 'W'


def mana_of(cost_param):
    """The mana part of an ability cost ('1 U T Sac<1/CARDNAME>' -> '1 U') and the other parts."""
    mana, other = [], []
    for tok in cost_param.split():
        if re.fullmatch(r'[0-9]+|X|[WUBRGC](/[WUBRGP2])?', tok):
            mana.append(tok)
        else:
            other.append(tok)
    return ' '.join(mana), other


# Cards a scenario can use as a target or a card to fetch, best first: (name, types, colors, mana value, flying).
CATALOG = [
    ('Serra Angel', 'Creature', 'W', 5, True), ('Air Elemental', 'Creature', 'U', 5, True),
    ('Sengir Vampire', 'Creature', 'B', 5, True), ('Craw Wurm', 'Creature', 'G', 6, False),
    ('Hill Giant', 'Creature', 'R', 4, False), ('Grizzly Bears', 'Creature', 'G', 2, False),
    ('Savannah Lions', 'Creature', 'W', 1, False), ('Jace Beleren', 'Planeswalker', 'U', 3, False),
    ('Icy Manipulator', 'Artifact', '', 4, False), ('Glorious Anthem', 'Enchantment', 'W', 3, False),
    ('Maze of Ith', 'Land', '', 0, False), ('Counterspell', 'Instant', 'U', 2, False),
    ('Lightning Bolt', 'Instant', 'R', 1, False), ('Divination', 'Sorcery', 'U', 3, False),
    ('Memnite', 'Artifact Creature', '', 0, False), ('Hypnotic Specter', 'Creature', 'B', 3, True),
    ('Plains', 'Land Basic Plains', '', 0, False), ('Forest', 'Land Basic Forest', '', 0, False),
]
COLORS = {'White': 'W', 'Blue': 'U', 'Black': 'B', 'Red': 'R', 'Green': 'G'}
PERMANENT = ('Creature', 'Artifact', 'Enchantment', 'Land', 'Planeswalker')
IGNORED = {'YouCtrl', 'YouOwn', 'OppCtrl', 'OppOwn', 'nonToken', '!token', 'Other', 'nonLegendary', 'ControlledBy',
           'notnamedCARDNAME', 'Opp', 'cmcLEX', '!enchanted', 'unenchanted',
           # the opponent attacks in the scenario when the card has to wait for that
           'attacking', 'attackingYou'}


def prop_ok(prop, card):
    name, types, colors, cmc, flying = card
    neg = prop.startswith('non') or prop.startswith('!')
    base = prop[3:] if prop.startswith('non') else prop[1:] if prop.startswith('!') else prop
    if base in COLORS:
        return (COLORS[base] in colors) != neg
    if base in ('Colorless',):
        return (not colors) != neg
    if base in PERMANENT + ('Instant', 'Sorcery'):
        return (base in types) != neg
    if base == 'Basic':
        return ('Basic' in types) != neg
    if base == 'Permanent':
        return any(t in types for t in PERMANENT) != neg
    if prop == 'withFlying':
        return flying
    if prop == 'withoutFlying':
        return not flying
    m = re.fullmatch(r'(cmc|power|toughness)(LE|LT|GE|GT|EQ)(\d+|X)', prop)
    if m:
        v = {'cmc': cmc, 'power': {'Serra Angel': 4, 'Air Elemental': 4, 'Sengir Vampire': 4, 'Craw Wurm': 6,
                                   'Hill Giant': 3, 'Grizzly Bears': 2, 'Savannah Lions': 2}.get(name, 0),
             'toughness': {'Serra Angel': 4, 'Air Elemental': 4, 'Sengir Vampire': 4, 'Craw Wurm': 4,
                           'Hill Giant': 3, 'Grizzly Bears': 2, 'Savannah Lions': 1}.get(name, 0)}[m.group(1)]
        n = 3 if m.group(3) == 'X' else int(m.group(3))  # the scenario pays X = 3
        return {'LE': v <= n, 'LT': v < n, 'GE': v >= n, 'GT': v > n, 'EQ': v == n}[m.group(2)]
    if prop in IGNORED:
        return True
    return None  # a property the templates don't know


def pick(valid):
    """The best catalog card that a Forge Valid string like 'Creature.Black,Creature.Red' allows, or None."""
    for card in CATALOG:
        for alt in valid.split(','):
            head, _, props = alt.strip().partition('.')
            if head == 'Permanent' and not any(t in card[1] for t in PERMANENT):
                continue
            if head not in ('Card', 'Permanent') and head not in card[1].split():
                continue
            oks = [prop_ok(pr, card) for pr in props.split('+')] if props else []
            if all(o is True for o in oks):
                return card[0]
    return None


def target_card(valid):
    return pick(valid)


def zone_moves(name, path):
    txt = open(path, errors='ignore').read()
    if 'AI:RemoveDeck:All' not in txt:
        return None, 'not flagged'
    mc = re.search(r'^ManaCost:(.*)$', txt, re.M)
    mana_cost = mc.group(1).strip() if mc else ''
    types = re.search(r'^Types:(.*)$', txt, re.M).group(1)
    line = None
    kind = None
    for l in txt.splitlines():
        if re.match(r'^A:(SP|AB)\$ ChangeZone\b', l):
            line, kind = l, l[2:4]
            break
    if line is None:
        # a creature whose enter trigger moves something
        trig = re.search(r'^T:Mode\$ ChangesZone.*Destination\$ Battlefield.*ValidCard\$ Card\.Self.*Execute\$ (\w+)', txt, re.M)
        if trig:
            sv = re.search(r'^SVar:' + trig.group(1) + r':DB\$ ChangeZone\b.*$', txt, re.M)
            if sv:
                line, kind = sv.group(0), 'ETB'
    if line is None:
        return None, 'no ChangeZone ability or enter trigger'
    if 'Planeswalker' in types or 'Land' in types.split() or 'Vanguard' in types:
        return None, 'planeswalker or land'
    if 'lose the game' in txt:
        return None, 'can lose the game'
    if re.search(r'Origin\$ Exile \| Destination\$ Battlefield|Destination\$ Battlefield.*Origin\$ Exile', txt) or \
            re.search(r'^SVar:\w+:DB\$ ChangeZone\b(?=.*Defined\$ (Remembered|Targeted))(?=.*Destination\$ Battlefield)', txt, re.M):
        return None, 'blinks (exiles, then returns)'
    origin = (re.search(r'Origin\$ ([\w,]+)', line) or [None, ''])[1]
    dest = (re.search(r'Destination\$ ([\w,]+)', line) or [None, ''])[1]
    valid = (re.search(r'ValidTgts\$ ([^|]+)', line) or [None, ''])[1].strip()
    change_type = (re.search(r'ChangeType\$ ([^|]+)', line) or [None, ''])[1].strip()
    hidden = bool(change_type) and not valid
    if any(p in line for p in ('Defined$ Self', 'Defined$ Remembered', 'Defined$ Targeted')) and not valid:
        return None, 'moves itself or a defined card'
    board = {'aibattlefield': [], 'aihand': [], 'humanbattlefield': [], 'aigraveyard': [], 'ailibrary': []}
    expects = []
    if origin == 'Battlefield' and valid and 'YouCtrl' not in valid and 'You' != valid:
        t = target_card(valid)
        if not t:
            return None, 'no catalog card for ' + valid
        board['humanbattlefield'].append(t)
        where = {'Hand': 'Hand', 'Exile': 'Exile', 'Library': 'Library', 'Graveyard': 'Graveyard'}.get(dest)
        if not where:
            return None, 'battlefield to ' + dest
        expects.append(f'zone {t} {where}')
        what = {'Hand': 'returns', 'Exile': 'exiles', 'Library': 'puts back', 'Graveyard': 'puts away'}[where]
        title = f"{what} the opponent's {t}"
    elif origin == 'Graveyard' and dest in ('Hand', 'Battlefield') and valid:
        t = target_card(valid)
        if not t or 'OppOwn' in valid or 'OppCtrl' in valid:
            return None, 'graveyard target ' + valid
        if dest == 'Battlefield' and t in ('Counterspell', 'Lightning Bolt', 'Divination'):
            return None, 'graveyard target ' + valid
        board['aigraveyard'].append(t)
        if dest == 'Hand':
            expects.append(f'zone {t} Hand')
            title = f'gets its {t} back from the graveyard'
        else:
            expects.append(f'controller {t} ai')
            title = f'returns its {t} from the graveyard to the battlefield'
    elif origin == 'Library' and dest == 'Hand' and hidden:
        t = target_card(change_type)
        if not t:
            return None, 'no catalog card for ' + change_type
        board['ailibrary'] = [t] + ['Island'] * 12 + [t]
        expects.append(f'zone {t} Hand')
        title = f'fetches the {t} from its library'
    else:
        return None, f'{origin} to {dest}'
    if kind in ('SP', 'ETB'):
        board['aihand'].append(name)
        color = main_color(mana_cost)
        cost_param = (re.search(r'Cost\$ ([^|]+)', line) or [None, ''])[1] if kind == 'SP' else ''
        extra_mana, other = mana_of(cost_param) if cost_param else ('', [])
        board['aibattlefield'] += lands_for(mana_cost + ' ' + extra_mana, color)
    else:
        cost_param = (re.search(r'Cost\$ ([^|]+)', line) or [None, ''])[1].strip()
        mana, other = mana_of(cost_param)
        color = main_color(mana_cost)
        board['aibattlefield'] += lands_for(mana, color) + [name]
    for o in other:
        if o in ('T', 'Q'):
            continue
        if o.startswith('Sac<1/CARDNAME') or o.startswith('Sac<1/NICKNAME'):
            continue
        if o.startswith('Sac<') and 'Creature' in o:
            board['aibattlefield'].append('Memnite')
        elif o.startswith('Sac<') and 'Land' in o:
            board['aibattlefield'] += ['Plains', 'Plains']
        elif o.startswith('Discard<') and 'Creature' in o:
            board['aihand'] += ['Grizzly Bears']
        elif o.startswith('Discard<'):
            board['aihand'] += ['Plains', 'Plains']
        elif o.startswith('PayLife<'):
            pass
        else:
            return None, 'cost ' + o
    if 'Sorcery' in types or kind == 'ETB' or 'SorcerySpeed' in line:
        until = 'ai:END_OF_TURN'
    else:
        until = 'human:END_OF_TURN'
    out = [f'[{name}: {title}]', f'cards={name}', 'activeplayer=ai', 'activephase=MAIN1']
    for k in ('aibattlefield', 'aihand', 'aigraveyard', 'ailibrary', 'humanbattlefield'):
        if board[k]:
            out.append(f'{k}=' + ';'.join(board[k]))
    out.append(f'until={until}')
    out.append(f'expect=cast {name}')
    out += [f'expect={e}' for e in expects]
    return '\n'.join(out) + '\n', None


def main():
    template, cards_file, out_file = sys.argv[1:4]
    gen = {'zone-moves': zone_moves}[template]
    idx = index()
    blocks, skipped = [], []
    for name in [l.strip() for l in open(cards_file) if l.strip()]:
        p = idx.get(name)
        if not p:
            skipped.append((name, 'no script'))
            continue
        block, why = gen(name, p)
        if block:
            blocks.append(block)
        else:
            skipped.append((name, why))
    with open(out_file, 'w') as f:
        f.write('# Bot card bench, generated by tools/bot_bench_gen.py (' + template + '): one board per card on which\n'
                '# its effect is the right play. Format: see tap-or-untap.txt.\n\n')
        f.write('\n'.join(blocks))
    print(f'{len(blocks)} scenarios written, {len(skipped)} cards skipped', file=sys.stderr)
    for n, why in skipped:
        print(f'  skipped {n}: {why}', file=sys.stderr)


if __name__ == '__main__':
    main()
