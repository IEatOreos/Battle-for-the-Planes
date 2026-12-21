#!/usr/bin/env python3
"""Writes bot bench scenarios for flagged cards from templates, by reading each card's script.

Usage: python3 tools/bot_bench_gen.py zone-moves|damage|destroy|draw|pump|counter|edict|discard|loselife|sweep|gainlife|dig|tap|general CARDS.txt OUT.txt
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
    for tok in re.findall(r'\S+<[^>]*>|\S+', cost_param):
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
    ('Goblin Piker', 'Creature Goblin', 'R', 2, False), ('Murder', 'Instant', 'B', 3, False), ('Plains', 'Land Basic Plains', '', 0, False), ('Forest', 'Land Basic Forest', '', 0, False),
]
COLORS = {'White': 'W', 'Blue': 'U', 'Black': 'B', 'Red': 'R', 'Green': 'G'}
PERMANENT = ('Creature', 'Artifact', 'Enchantment', 'Land', 'Planeswalker')
IGNORED = {'YouCtrl', 'YouOwn', 'OppCtrl', 'OppOwn', 'nonToken', '!token', 'Other', 'nonLegendary', 'ControlledBy',
           'notnamedCARDNAME', 'Opp', 'cmcLEX', '!enchanted', 'unenchanted',
           # the opponent attacks in the scenario when the card has to wait for that
           'attacking', 'attackingYou'}


def prop_ok(prop, card):
    name, types, colors, cmc, flying = card
    if prop in IGNORED:
        return True
    neg = prop.startswith('non') or prop.startswith('!')
    base = prop[3:] if prop.startswith('non') else prop[1:] if prop.startswith('!') else prop
    if base in COLORS:
        return (COLORS[base] in colors) != neg
    if base in ('Colorless',):
        return (not colors) != neg
    if base in PERMANENT + ('Instant', 'Sorcery'):
        return (base in types) != neg
    if base[:1].isupper() and base not in ('Basic', 'Permanent', 'Colorless') and base.isalpha():
        return (base in types.split()) != neg  # a creature type such as Goblin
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


def pick(valid, catalog=None):
    """The best catalog card that a Forge Valid string like 'Creature.Black,Creature.Red' allows, or None."""
    for card in catalog or CATALOG:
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


def find_line(txt, api):
    """The card's first spell or ability line with this effect, or its enter trigger's: (line, 'SP'|'AB'|'ETB')."""
    for l in txt.splitlines():
        if re.match(r'^A:(SP|AB)\$ ' + api + r'\b', l):
            return l, l[2:4]
    trig = re.search(r'^T:Mode\$ ChangesZone.*Destination\$ Battlefield.*ValidCard\$ Card\.Self.*Execute\$ (\w+)', txt, re.M)
    if trig:
        sv = re.search(r'^SVar:' + trig.group(1) + r':DB\$ ' + api + r'\b.*$', txt, re.M)
        if sv:
            return sv.group(0), 'ETB'
    return None, None


def cheapest(valid):
    """The cheapest catalog card a Valid string allows (a card to sacrifice), or None."""
    for card in sorted(CATALOG, key=lambda c: (c[3], c[0] != 'Memnite')):
        if 'Land' in card[1]:
            continue
        if pick(valid, [card]):
            return card[0]
    return None


def unfit(txt):
    types = re.search(r'^Types:(.*)$', txt, re.M).group(1)
    if 'Planeswalker' in types or 'Land' in types.split() or 'Vanguard' in types:
        return 'planeswalker, land or avatar'
    if 'lose the game' in txt:
        return 'can lose the game'
    if 'Subgame' in txt:
        return 'plays a subgame'
    oracle = (re.search(r'^Oracle:(.*)$', txt, re.M) or [None, ''])[1]
    # a drawback a single board doesn't test: the bot would cast it and suffer it every turn
    if re.search(r"can't play lands|unless you sacrifice|Whenever you lose life|it deals \d+ damage to you|"
                 r"leaves the battlefield, it deals \d+ damage to you|deals that much damage to you", oracle):
        return 'drawback the bench does not test'
    return None


POWER = {'Serra Angel': 4, 'Air Elemental': 4, 'Sengir Vampire': 4, 'Craw Wurm': 6, 'Hill Giant': 3, 'Grizzly Bears': 2,
         'Savannah Lions': 2, 'Memnite': 1, 'Hypnotic Specter': 2, 'Goblin Piker': 2}
DAMAGE_TARGET = [(4, 'Serra Angel'), (3, 'Hill Giant'), (2, 'Grizzly Bears'), (1, 'Savannah Lions')]


def damage(name, path):
    """Damage to one target: the opponent's best creature it kills, or the opponent at that much life."""
    txt = open(path, errors='ignore').read()
    if 'AI:RemoveDeck:All' not in txt:
        return None, 'not flagged'
    line, kind = find_line(txt, 'DealDamage')
    if line is None:
        return None, 'no DealDamage ability or enter trigger'
    why = unfit(txt)
    if why:
        return None, why
    valid = (re.search(r'ValidTgts\$ ([^|]+)', line) or [None, ''])[1].strip()
    if not valid or any(k in line for k in ('Divided', 'TargetsAtRandom', 'DamageSource', 'ConditionDefined',
                                            'firstTurnControlled')):
        return None, 'not one plain target'
    num = (re.search(r'NumDmg\$ (\w+)', line) or [None, ''])[1]
    fodder = None
    if num.isdigit():
        dmg = int(num)
    else:
        sv = (re.search(r'^SVar:' + num + r':(.*)$', txt, re.M) or [None, ''])[1].strip()
        if sv == 'Count$xPaid':
            dmg = 3
        elif sv.startswith('Sacrificed$CardPower') or sv.startswith('Sacrificed$CardManaCost'):
            # lethal: the opponent at as much life as the card sacrificed gives
            sac = re.search(r'Sac<1/([^/>]+)', line)
            if not sac or not any(k in valid for k in ('Any', 'Player', 'Opponent')):
                return None, 'damage ' + sv
            stat = 'power' if 'Power' in sv else 'cmc'
            best = None
            for card in CATALOG:
                if 'Land' in card[1] or not pick(sac.group(1).replace(';', ','), [card]):
                    continue
                v = POWER.get(card[0], 0) if stat == 'power' else card[3]
                if v >= 1 and (best is None or v > best[1]):
                    best = (card[0], v)
            if not best:
                return None, 'damage ' + sv
            fodder, dmg = best
            if 'HalfDown' in sv:
                dmg //= 2
            elif 'HalfUp' in sv:
                dmg = (dmg + 1) // 2
            elif '/' in sv:
                return None, 'damage ' + sv
            if dmg < 1:
                return None, 'damage ' + sv
            valid = 'Player'
        else:
            return None, 'damage ' + (sv or num)
    board = {'aibattlefield': [], 'aihand': [], 'humanbattlefield': [], 'aigraveyard': [], 'ailibrary': []}
    creature = any(k in valid for k in ('Any', 'Creature'))
    player = any(k in valid for k in ('Any', 'Player', 'Opponent'))
    killable = [c for c in CATALOG if c[0] in [n for d, n in DAMAGE_TARGET if d <= dmg]]
    t = pick(valid, killable) if creature and killable else None
    if t:
        board['humanbattlefield'].append(t)
        expects = [f'zone {t} Graveyard']
        title = f"kills the opponent's {t}"
    elif player and 'Creature' not in valid:
        board['humanlife'] = [str(dmg)]
        board['humanbattlefield'] += ['Wall of Stone', 'Wall of Stone']  # so an attack can't finish them instead
        expects = ['life human <= 0']
        title = f'finishes the opponent at {dmg} life'
    else:
        return None, 'target ' + valid
    block, why = finish(name, txt, line, kind, board, expects, title, fodder)
    if block and num.isdigit() and re.search(r'Sac<1/(?!CARDNAME|NICKNAME)', line):
        # and it keeps a creature worth more than the damage when there's nothing to kill
        lines = block.splitlines()
        sick = [l for l in lines if l.startswith('aibattlefield=')][0].split(';')
        sick = [c for c in sick if c.endswith('|SummonSick')]
        if len(sick) == 1:
            keep = []
            for l in lines:
                if l.startswith('[') :
                    l = f'[{name}: keeps its Serra Angel when nothing dies]'
                elif l.startswith('aibattlefield='):
                    l = l.replace(sick[0], 'Serra Angel')
                elif l.startswith(('humanbattlefield=', 'humanlife=', 'expect=')):
                    continue
                keep.append(l)
            keep.append(f'expect=nocast {name}')
            block += '\n' + '\n'.join(keep) + '\n'
    return block, why


def keep_angel(name, block, line):
    """For a cost that sacrifices another creature: a second board where nothing is worth it and the bot keeps its Serra Angel."""
    if not block or not re.search(r'Sac<1/(?!CARDNAME|NICKNAME)', line):
        return block
    lines = block.splitlines()
    sick = [c for c in [l for l in lines if l.startswith('aibattlefield=')][0][14:].split(';') if c.endswith('|SummonSick')]
    if len(sick) != 1 or not pick(re.search(r'Sac<1/([^/>]+)', line).group(1).replace(';', ','), [CATALOG[0]]):
        return block
    keep = []
    for l in lines:
        if l.startswith('['):
            l = f'[{name}: keeps its Serra Angel when nothing is worth it]'
        elif l.startswith('aibattlefield='):
            l = l.replace(sick[0], 'Serra Angel')
        elif l.startswith(('humanbattlefield=', 'humanlife=', 'expect=')):
            continue
        keep.append(l)
    keep.append(f'expect=nocast {name}')
    return block + '\n' + '\n'.join(keep) + '\n'


def destroy(name, path):
    """Destroy one target: the opponent's best permanent the card may destroy."""
    txt = open(path, errors='ignore').read()
    if 'AI:RemoveDeck:All' not in txt:
        return None, 'not flagged'
    line, kind = find_line(txt, 'Destroy')
    if line is None:
        return None, 'no Destroy ability or enter trigger'
    why = unfit(txt)
    if why:
        return None, why
    valid = (re.search(r'ValidTgts\$ ([^|]+)', line) or [None, ''])[1].strip()
    if not valid or 'YouCtrl' in valid or 'TargetMin$ X' in line or 'ConditionDefined' in line:
        return None, 'not one plain target'
    t = pick(valid)
    if not t:
        return None, 'no catalog card for ' + valid
    board = {'aibattlefield': [], 'aihand': [], 'humanbattlefield': [t], 'aigraveyard': [], 'ailibrary': []}
    block, why = finish(name, txt, line, kind, board, [f'zone {t} Graveyard'], f"destroys the opponent's {t}")
    return keep_angel(name, block, line), why


def draw(name, path):
    """Draw cards: the bot with an empty hand and a library of big spells."""
    txt = open(path, errors='ignore').read()
    if 'AI:RemoveDeck:All' not in txt:
        return None, 'not flagged'
    line, kind = find_line(txt, 'Draw')
    if line is None:
        return None, 'no Draw ability or enter trigger'
    why = unfit(txt)
    if why:
        return None, why
    if 'ValidTgts' in line or ('Defined$' in line and 'Defined$ You' not in line) or 'Condition' in line:
        return None, 'draws for someone else or on a condition'
    num = (re.search(r'NumCards\$ (\w+)', line) or [None, '1'])[1]
    if not num.isdigit():
        return None, 'draws ' + num
    n = int(num)
    sub = (re.search(r'SubAbility\$ (\w+)', line) or [None, ''])[1]
    sub_line = (re.search(r'^SVar:' + sub + r':(.*)$', txt, re.M) or [None, ''])[1] if sub else ''
    loot = 'Discard<' in line or 'DB$ Discard' in sub_line or ('Origin$ Hand' in sub_line and 'DB$ ChangeZone' in sub_line)
    if loot:
        # looting or rummaging: spare lands to throw away, plenty of lands in play, and a library of big spells it
        # keeps (a 10-drop it can't cast yet, so it stays in hand); a wall, so a looter has no reason to attack instead
        m = re.search(r'NumCards\$ (\d+)', sub_line)
        throw = int(m.group(1)) if m and 'DB$ Discard' in sub_line else 1
        board = {'aibattlefield': ['Swamp'] * 4, 'aihand': ['Plains'] * (throw + 1), 'humanbattlefield': ['Wall of Stone'],
                 'aigraveyard': [], 'ailibrary': ['Impervious Greatwurm'] * 20}
        expects = ['zone Impervious Greatwurm Hand', 'zone Plains Graveyard']
        title = f'draws {n} and throws away a spare land'
    else:
        board = {'aibattlefield': [], 'aihand': [], 'humanbattlefield': [], 'aigraveyard': [], 'ailibrary': ['Serra Angel'] * 20}
        expects = [f'hand ai >= {n}']
        title = f'draws {n} with an empty hand'
    block, why = finish(name, txt, line, kind, board, expects, title)
    return keep_angel(name, block, line), why


def pump(name, path):
    """+N/+0 for the last points of damage (the bot attacks into an empty board, the opponent at exactly that much),
    or -N/-N that kills the opponent's creature."""
    txt = open(path, errors='ignore').read()
    if 'AI:RemoveDeck:All' not in txt:
        return None, 'not flagged'
    why = unfit(txt)
    if why:
        return None, why
    line, kind = None, None
    for l in txt.splitlines():
        if re.match(r'^A:(SP|AB)\$ Pump\b', l) and re.search(r'NumAtt\$ [+-]\d+|NumDef\$ -\d+', l):
            line, kind = l, l[2:4]
            break
    if line is None:
        return None, 'no Pump ability with a number'
    if any(k in line for k in ('TargetMin', 'ActivationPhases', 'IsPresent', 'Condition', 'ActivationZone')):
        return None, 'restricted pump'
    valid = (re.search(r'ValidTgts\$ ([^|]+)', line) or [None, ''])[1].strip()
    att = int((re.search(r'NumAtt\$ ([+-]?\d+)', line) or [None, '0'])[1])
    dfn = int((re.search(r'NumDef\$ ([+-]?\d+)', line) or [None, '0'])[1])
    types = re.search(r'^Types:(.*)$', txt, re.M).group(1)
    board = {'aibattlefield': [], 'aihand': [], 'humanbattlefield': [], 'aigraveyard': [], 'ailibrary': []}
    if dfn < 0:
        if not valid:
            return None, 'shrinks itself'
        killable = [c for c in CATALOG if c[0] in [n for d, n in DAMAGE_TARGET if d <= -dfn]]
        t = pick(valid, killable) if killable else None
        if not t:
            return None, 'no catalog card for ' + valid
        board['humanbattlefield'].append(t)
        block, why = finish(name, txt, line, kind, board, [f'zone {t} Graveyard'], f"kills the opponent's {t}")
        return keep_angel(name, block, line), why
    if att <= 0:
        return None, 'no power boost'
    power = 0
    if valid:
        if not pick(valid, [c for c in CATALOG if c[0] == 'Grizzly Bears']):
            return None, 'no catalog card for ' + valid
        board['aibattlefield'].append('Grizzly Bears')
        power = 2
    elif 'Creature' in types.split() and kind == 'AB':
        pt = re.search(r'^PT:(\d+)/(\d+)', txt, re.M)
        if not pt:
            return None, 'no power'
        power = int(pt.group(1))
        if re.search(r'Cost\$ [^|]*\bT\b', line):
            return None, 'taps itself to pump itself'
    else:
        return None, 'pumps something else'
    board['humanlife'] = [str(power + att)]
    block, why = finish(name, txt, line, kind, board, ['life human <= 0'],
                        f'gives the last {att} damage to finish the opponent at {power + att}')
    if block:
        block = block.replace('until=human:END_OF_TURN', 'until=ai:END_OF_TURN')
        if re.search(r'Sac<|Discard<|PayLife<|AtEOT', line):
            # a pump that costs a card, life or the creature itself: not worth it when it doesn't win
            lines = [l for l in block.splitlines() if not l.startswith(('humanlife=', 'expect='))]
            lines[0] = f'[{name}: keeps its cost when the pump wins nothing]'
            block += '\n' + '\n'.join(lines + [f'expect=nocast {name}']) + '\n'
    return block, why


def _start(name, path, api):
    txt = open(path, errors='ignore').read()
    if 'AI:RemoveDeck:All' not in txt:
        return None, None, None, 'not flagged'
    line, kind = find_line(txt, api)
    if line is None:
        return None, None, None, f'no {api} ability or enter trigger'
    why = unfit(txt)
    if why:
        return None, None, None, why
    if 'Condition' in line or 'IsPresent' in line or 'ActivationPhases' in line:
        return None, None, None, 'conditional'
    return txt, line, kind, None


def _at_opponent(line):
    """The effect reaches the opponent: a player target, or Defined opponent."""
    valid = (re.search(r'ValidTgts\$ ([^|]+)', line) or [None, ''])[1].strip()
    if valid:
        return all(v.strip() in ('Player', 'Opponent', 'Player.Opponent') for v in valid.split(','))
    dfn = (re.search(r'Defined\$ ([^|]+)', line) or [None, ''])[1].strip()
    return dfn in ('Opponent', 'Player.Opponent', 'Opponents', 'Player.OppCtrl', 'Player', 'Player.Other')


def _base(**kw):
    board = {'aibattlefield': [], 'aihand': [], 'humanbattlefield': [], 'aigraveyard': [], 'ailibrary': []}
    board.update(kw)
    return board


def counter(name, path):
    """Counter the opponent's Murder aimed at the bot's Serra Angel, or its creature spell."""
    txt, line, kind, why = _start(name, path, 'Counter')
    if why:
        return None, why
    valid = (re.search(r'ValidTgts\$ ([^|]+)', line) or [None, 'Card'])[1].strip()
    murder = [c for c in CATALOG if c[0] == 'Murder']
    wurm = [c for c in CATALOG if c[0] == 'Craw Wurm']
    if pick(valid, murder):
        board = _base(aibattlefield=['Serra Angel|Id:1'], humanputonstack=['Murder->1'])
        expects, title = ['zone Serra Angel Battlefield'], "counters the Murder aimed at its Serra Angel"
    elif pick(valid, wurm):
        board = _base(humanputonstack=['Craw Wurm'])
        expects, title = ['zone Craw Wurm Graveyard'], "counters the opponent's Craw Wurm"
    else:
        return None, 'no catalog spell for ' + valid
    block, why = finish(name, txt, line, kind, board, expects, title)
    if block:
        block = block.replace('activeplayer=ai', 'activeplayer=human').replace('until=ai:END_OF_TURN', 'until=human:END_OF_TURN')
    return keep_angel(name, block, line), why


def edict(name, path):
    """The opponent sacrifices a creature: its only one, a Serra Angel."""
    txt, line, kind, why = _start(name, path, 'Sacrifice')
    if why:
        return None, why
    if not _at_opponent(line) or 'Creature' not in (re.search(r'SacValid\$ ([^|]+)', line) or [None, ''])[1]:
        return None, 'not an edict on creatures'
    board = _base(humanbattlefield=['Serra Angel'])
    block, why = finish(name, txt, line, kind, board, ['zone Serra Angel Graveyard'], 'makes the opponent sacrifice its Serra Angel')
    return keep_angel(name, block, line), why


def discard(name, path):
    """The opponent discards: two good cards in its hand."""
    txt, line, kind, why = _start(name, path, 'Discard')
    if why:
        return None, why
    if not _at_opponent(line):
        return None, 'not at the opponent'
    num = (re.search(r'NumCards\$ (\w+)', line) or [None, '1'])[1]
    mode = (re.search(r'Mode\$ (\w+)', line) or [None, ''])[1]
    if not num.isdigit() or mode == 'Hand':
        return None, 'discards ' + num + ' ' + mode
    n = min(int(num), 2)
    board = _base(humanhand=['Serra Angel', 'Hill Giant'])
    block, why = finish(name, txt, line, kind, board, [f'hand human <= {2 - n}'], f'makes the opponent discard {n}')
    return keep_angel(name, block, line), why


def loselife(name, path):
    """The opponent loses the last of its life."""
    txt, line, kind, why = _start(name, path, 'LoseLife')
    if why:
        return None, why
    if not _at_opponent(line):
        return None, 'not at the opponent'
    num = (re.search(r'LifeAmount\$ (\w+)', line) or [None, ''])[1]
    if not num.isdigit():
        return None, 'loses ' + num
    board = _base(humanlife=[num], humanbattlefield=['Wall of Stone', 'Wall of Stone'])
    block, why = finish(name, txt, line, kind, board, ['life human <= 0'], f'finishes the opponent at {num} life')
    return keep_angel(name, block, line), why


def sweep(name, path):
    """Destroy all or damage all: the opponent's creatures die, the bot has none."""
    txt = open(path, errors='ignore').read()
    if 'AI:RemoveDeck:All' not in txt:
        return None, 'not flagged'
    line, kind = find_line(txt, 'DestroyAll')
    api = 'DestroyAll'
    if line is None:
        line, kind = find_line(txt, 'DamageAll')
        api = 'DamageAll'
    where = 'Graveyard'
    if line is None:
        line, kind = find_line(txt, 'ChangeZoneAll')
        api = 'ChangeZoneAll'
        if line is None or 'Origin$ Battlefield' not in line or 'AILogic' in line:
            return None, 'no DestroyAll, DamageAll or mass move from the battlefield'
        where = (re.search(r'Destination\$ (\w+)', line) or [None, ''])[1]
        if where not in ('Hand', 'Exile', 'Graveyard', 'Library'):
            return None, 'mass move to ' + where
    why = unfit(txt)
    if why:
        return None, why
    valid = (re.search(r'(?:ValidCards|ChangeType)\$ ([^|]+)', line) or [None, ''])[1].strip()
    if not valid:
        return None, 'no ValidCards'
    pool = CATALOG
    if api == 'DamageAll':
        num = (re.search(r'NumDmg\$ (\w+)', line) or [None, ''])[1]
        if not num.isdigit():
            return None, 'damage ' + num
        pool = [c for c in CATALOG if c[0] in [n for d, n in DAMAGE_TARGET if d <= int(num)]]
    t = pick(valid, pool)
    if not t:
        return None, 'no catalog card for ' + valid
    board = _base(humanbattlefield=[t, t])
    block, why = finish(name, txt, line, kind, board, [f'zone {t} {where}'], f"wipes out the opponent's two {t}s")
    return keep_angel(name, block, line), why


def gainlife(name, path):
    """Gain life in answer to the opponent's Lightning Bolt aimed at the bot at 3 life."""
    txt, line, kind, why = _start(name, path, 'GainLife')
    if why:
        return None, why
    dfn = (re.search(r'Defined\$ ([^|]+)', line) or [None, 'You'])[1].strip()
    num = (re.search(r'LifeAmount\$ (\w+)', line) or [None, ''])[1]
    if dfn != 'You' or 'ValidTgts' in line or not num.isdigit() or int(num) < 1:
        return None, 'gains ' + num + ' for ' + dfn
    instant = kind == 'AB' or 'Instant' in re.search(r'^Types:(.*)$', txt, re.M).group(1) or 'Flash' in txt
    if not instant:
        return None, 'not at instant speed'
    board = _base(ailife=['3'], humanputonstack=['Lightning Bolt->ai'])
    block, why = finish(name, txt, line, kind, board, ['life ai >= 1'], 'gains life before a Lightning Bolt kills it at 3')
    if block:
        block = block.replace('activeplayer=ai', 'activeplayer=human')
    return block, why


def dig(name, path):
    """Look at the top cards and take one: an empty hand and a library of big spells."""
    txt, line, kind, why = _start(name, path, 'Dig')
    if why:
        return None, why
    if 'Planeswalker$' in line or 'ValidTgts' in line or ('Defined$' in line and 'Defined$ You' not in line):
        return None, 'not the bot digging'
    if 'DestinationZone$' in line and 'DestinationZone$ Hand' not in line:
        return None, 'digs to another zone'
    if not re.search(r'DigNum\$ \d', line):
        return None, 'digs X'
    board = _base(ailibrary=['Serra Angel'] * 20)
    block, why = finish(name, txt, line, kind, board, ['hand ai >= 1'], 'takes a card from the top of its library')
    return keep_angel(name, block, line), why


def tap(name, path):
    """Tap the opponent's only blocker so the bot's attack is lethal."""
    txt, line, kind, why = _start(name, path, 'Tap')
    if why:
        return None, why
    valid = (re.search(r'ValidTgts\$ ([^|]+)', line) or [None, ''])[1].strip()
    if not valid or 'TargetMin' in line or not pick(valid, [c for c in CATALOG if c[0] == 'Hill Giant']):
        return None, 'no blocker it can tap: ' + valid
    board = _base(humanbattlefield=['Hill Giant'], humanlife=['2'])
    board['aibattlefield'].append('Grizzly Bears')
    block, why = finish(name, txt, line, kind, board, ['life human <= 0'], "taps the opponent's blocker for a lethal attack")
    if block:
        block = block.replace('until=human:END_OF_TURN', 'until=ai:END_OF_TURN')
    return block, why


def general(name, path, combat=False, defense=False, rich=False, siege=False, respond=False, swarm=False, lethal=False, cantrip=False, tutor=False, graveyard=False, ritual=False, selection=False, usable=False):
    """Any other card: a rich board for both players, and the card in the bot's hand. It passes when the bot plays it
    and, two turns later, Forge's board evaluation has the bot better off than the same game without the card. With
    combat, there are no walls: both players have creatures to attack and block with, for combat tricks and the like."""
    txt = open(path, errors='ignore').read()
    if 'AI:RemoveDeck:All' not in txt:
        return None, 'not flagged'
    types = re.search(r'^Types:(.*)$', txt, re.M).group(1)
    is_land = 'Land' in types.split()
    why = unfit(txt)
    # lands and planeswalkers get the same board: a land passes when the bot plays it and is better off for it
    # (with usable, only whether the bot plays it at all: drawbacks and gambles are left to whoever builds the deck)
    if usable and why and not why.startswith('planeswalker'):
        why = None
    if why and not (why.startswith('planeswalker') and 'Vanguard' not in types):
        return None, why
    if any(t in types for t in ('Scheme', 'Plane ', 'Phenomenon', 'Conspiracy', 'Dungeon', 'Attraction', 'Contraption')) \
            or types.strip() == 'Plane' or not usable and ('ALTERNATE' in txt or 'AlternateMode' in txt):
        return None, 'not a card for a normal deck'
    mana_cost = (re.search(r'^ManaCost:(.*)$', txt, re.M) or [None, ''])[1].strip()
    if is_land:
        mana_cost, color = '', 'W'
        lands = ['Plains', 'Island', 'Swamp', 'Mountain', 'Forest']
    elif not mana_cost or mana_cost == 'no cost':
        return None, 'no mana cost'
    else:
        color = main_color(mana_cost)
        lands = lands_for(mana_cost, color)
    # and mana for one activation of its first ability
    ab = re.search(r'^A:AB\$ \w+ \| Cost\$ ([^|]+)', txt, re.M)
    if ab:
        lands += lands_for(mana_of(ab.group(1))[0], color)[:-1]
    if len(lands) > 16:
        return None, 'too expensive'
    # walls on both sides, so neither player attacks and the only change between the two games is what the card does
    if ritual:
        # mana for the card and three lands more, a creature to sacrifice, and colorless fatties in hand that cost
        # more than the lands make: a ritual (or an untap) shows as a fatty cast this turn
        n = len(lands) + 3
        fat = {5: 'Karn, Silver Golem', 6: 'Wurmcoil Engine', 7: 'Phyrexian Colossus', 8: "Ulamog's Crusher",
               9: 'Colossus of Sardia'}
        board = _base(aibattlefield=lands + ['Plains'] * 3 + ['Grizzly Bears'],
                      aihand=[name] + [fat[k] for k in sorted(fat) if n < k <= n + 6],
                      humanbattlefield=['Wall of Stone', 'Hill Giant'] + ['Plains'] * 4, humanhand=['Grizzly Bears'])
        title = f'[{name}: makes the mana to cast a bigger creature this turn]'
    elif graveyard:
        # an empty hand and a graveyard full of good cards: reanimation, regrowth and graveyard engines get to work
        board = _base(aibattlefield=lands + ['Forest', 'Plains', 'Swamp', 'Grizzly Bears'], aihand=[name],
                      aigraveyard=['Craw Wurm', 'Serra Angel', 'Sengir Vampire', 'Hill Giant', 'Lightning Bolt',
                                   'Divination', 'Murder'],
                      humanbattlefield=['Wall of Stone', 'Hill Giant'] + ['Plains'] * 4, humanhand=['Grizzly Bears'])
        title = f'[{name}: makes use of a full graveyard and is better off two turns later]'
    elif tutor or selection:
        # nothing in hand but the card, and a library of lands with a Serra Angel and a Craw Wurm under them: a tutor or
        # card selection that finds the creature shows next turn, when the bot casts it
        basic = {'W': 'Plains', 'U': 'Island', 'B': 'Swamp', 'R': 'Mountain', 'G': 'Forest'}.get(color, 'Plains')
        board = _base(aibattlefield=lands + ['Forest', 'Forest', 'Plains', 'Plains', 'Grizzly Bears'], aihand=[name],
                      ailibrary=[basic] * (4 if selection else 8) + ['Serra Angel', 'Craw Wurm', 'Hill Giant']
                      + (['Darksteel Colossus'] * 8 if selection else []),
                      humanbattlefield=['Wall of Stone', 'Hill Giant'] + ['Plains'] * 4, humanhand=['Grizzly Bears'])
        title = f'[{name}: ' + ('digs past the lands on top' if selection else 'finds the creature it needs') + ' and is better off two turns later]'
    elif lethal:
        # the bot's turn, the opponent at 6 life behind two blockers: an attack is lethal only if something gets the
        # attackers past (evasion, a pump, removal, a tap): the spell that wins shows as a won game
        board = _base(aibattlefield=lands + ['Hill Giant', 'Grizzly Bears', 'Savannah Lions'], aihand=[name],
                      aigraveyard=['Serra Angel', 'Lightning Bolt'],
                      humanbattlefield=['Wall of Stone', 'Hill Giant'] + ['Plains'] * 4, humanlife=['6'],
                      humanhand=['Grizzly Bears'])
        title = f'[{name}: wins the game when the attack is one step short]'
    elif swarm:
        # the opponent's turn, attacking with many mid-sized creatures for far more than the bot's life, and the bot
        # with one small blocker: fogs, damage prevention and reflection decide whether the bot lives
        board = _base(aibattlefield=lands + ['Savannah Lions'], aihand=[name], ailife=['9'],
                      aigraveyard=['Serra Angel', 'Lightning Bolt'],
                      humanbattlefield=['Hill Giant', 'Hill Giant', 'Grizzly Bears', 'Grizzly Bears', 'Goblin Piker']
                      + ['Mountain'] * 4, humanhand=['Grizzly Bears'])
        title = f'[{name}: plays it when a swarm attacks for lethal and is better off a turn later]'
    elif respond:
        # the opponent's turn, with a big flyer and a burn spell to cast: counters, redirects and answers in response
        board = _base(aibattlefield=lands + ['Hill Giant', 'Grizzly Bears'], aihand=[name], ailife=['10'],
                      aigraveyard=['Serra Angel', 'Lightning Bolt'],
                      humanbattlefield=['Grizzly Bears'] + ['Plains'] * 5 + ['Mountain'] * 2,
                      humanhand=['Serra Angel', 'Lightning Bolt'])
        title = f"[{name}: answers the opponent's spells and is better off a turn later]"
    elif siege:
        # the opponent's turn, attacking for more than the bot's life with creatures it can't block well: a fog, a
        # shield or a trick that saves its creatures or its life shows in the evaluation
        board = _base(aibattlefield=lands + ['Grizzly Bears', 'Savannah Lions'], aihand=[name], ailife=['8'],
                      aigraveyard=['Serra Angel', 'Lightning Bolt'],
                      humanbattlefield=['Craw Wurm', 'Hill Giant', 'Goblin Piker'] + ['Mountain'] * 4,
                      humanhand=['Grizzly Bears'])
        title = f'[{name}: plays it when the opponent attacks for lethal and is better off a turn later]'
    elif rich or usable and not (defense or combat):
        # the opponent far ahead, with flyers, an artifact, an enchantment, a planeswalker, a full hand and graveyard:
        # hate cards, catch-up spells and cards that need targets of many kinds get something to work on
        board = _base(aibattlefield=lands + ['Grizzly Bears', 'Memnite'], aihand=[name, 'Plains', 'Forest'],
                      aigraveyard=['Serra Angel', 'Lightning Bolt', 'Craw Wurm', 'Hill Giant', 'Divination'],
                      humanbattlefield=['Serra Angel', 'Air Elemental', 'Sengir Vampire', 'Icy Manipulator',
                                        'Glorious Anthem', 'Jace Beleren'] + ['Island'] * 5,
                      humanhand=['Lightning Bolt', 'Divination', 'Murder', 'Hill Giant'],
                      humangraveyard=['Craw Wurm', 'Hypnotic Specter', 'Divination'])
        title = f'[{name}: plays it when far behind and is better off two turns later]'
    elif defense:
        # the opponent's turn first, with bigger creatures to attack with: tricks, fogs and shields get a fight to win
        board = _base(aibattlefield=lands + ['Hill Giant', 'Grizzly Bears', 'Savannah Lions'], aihand=[name],
                      aigraveyard=['Serra Angel', 'Lightning Bolt'],
                      humanbattlefield=['Craw Wurm', 'Hill Giant', 'Sengir Vampire'] + ['Mountain'] * 4,
                      humanhand=['Grizzly Bears'])
        title = f'[{name}: plays it when the opponent attacks first and is better off a turn later]'
    elif combat:
        board = _base(aibattlefield=lands + ['Hill Giant', 'Grizzly Bears', 'Savannah Lions'], aihand=[name],
                      aigraveyard=['Serra Angel', 'Lightning Bolt'],
                      humanbattlefield=['Hill Giant', 'Grizzly Bears', 'Goblin Piker'] + ['Mountain'] * 4,
                      humanhand=['Grizzly Bears'])
        title = f'[{name}: plays it on a board with combat and is better off two turns later]'
    else:
        board = _base(aibattlefield=lands + ['Wall of Stone', 'Grizzly Bears'], aihand=[name],
                      aigraveyard=['Serra Angel', 'Lightning Bolt'],
                      humanbattlefield=['Wall of Stone', 'Hill Giant', 'Icy Manipulator', 'Glorious Anthem'] + ['Plains'] * 4,
                      humanhand=['Grizzly Bears'])
        title = f'[{name}: plays it on a full board and is better off two turns later]'
    out = [title, f'cards={name}',
           'activeplayer=' + ('human' if defense or siege or respond or swarm else 'ai'), 'activephase=MAIN1']
    for k in ('aibattlefield', 'aihand', 'aigraveyard', 'ailife', 'ailibrary', 'humanbattlefield', 'humanhand',
              'humangraveyard', 'humanlife'):
        if board.get(k):
            out.append(f'{k}=' + ';'.join(board[k]))
    if cantrip:
        # a card that replaces itself (an egg, a bauble, cycling): it passes when the bot has used it up within two
        # turns and is no worse off for it, the card it drew included
        title = f'[{name}: uses it up for a card and is no worse off two turns later]'
        out[0] = title
        out += ['until=ai:END_OF_TURN:2', f'expect=zone {name} Graveyard', 'expect=improves 0']
        return '\n'.join(out) + '\n', None
    if usable and is_land:
        # the land alone in hand, so the bot has no other land to play first
        out = [l if not l.startswith('aihand=') else f'aihand={name}' for l in out]
    if usable:
        # only whether the bot can use the card at all: it casts it (or plays the land) within two turns, whatever it
        # is worth; whether it belongs in a bot's deck is decided apart
        kind = next((k for k, v in (('in combat', combat), ('when attacked', defense), ('when attacked for lethal', siege),
                                    ("in answer to the opponent's spells", respond), ('with a full graveyard', graveyard),
                                    ('with a creature to find', tutor)) if v), '')
        out[0] = f'[{name}: the bot can use it' + (' ' + kind if kind else '') + ']'
        out += ['until=ai:END_OF_TURN:2', f'expect=zone {name} Battlefield' if is_land else f'expect=cast {name}']
        return '\n'.join(out) + '\n', None
    if ritual:
        out += ['until=ai:END_OF_TURN', f'expect=cast {name}', 'expect=improves 30']
        return '\n'.join(out) + '\n', None
    out += ['until=ai:END_OF_TURN' + ('' if defense or siege or respond or swarm else ':2')] + ([] if is_land else [f'expect=cast {name}']) + ['expect=improves 30']
    return '\n'.join(out) + '\n', None


BLOCKERS = [('Wall of Stone', 'Creature Wall', 'R', 3, False), ('Hypnotic Specter', 'Creature', 'B', 3, True),
            ('Grizzly Bears', 'Creature', 'G', 2, False), ('Savannah Lions', 'Creature', 'W', 1, False),
            ('Memnite', 'Artifact Creature', '', 0, False)]


def breakthrough(name, path):
    """A spell that gets the bot's attack past the blockers: Hill Giant, Grizzly Bears and Savannah Lions attack an
    opponent at 5 life (4 when one blocker stays), lethal with the spell and not without it. A second board, the
    opponent at 20, checks the bot keeps the spell when the attack can't win."""
    txt = open(path, errors='ignore').read()
    if 'AI:RemoveDeck:All' not in txt:
        return None, 'not flagged'
    why = unfit(txt)
    if why:
        return None, why
    sp = (re.search(r'^A:SP\$ .*$', txt, re.M) or [None])[0]
    if not sp:
        return None, 'not a spell'
    life, blockers = 5, None
    if 'All creatures able to block CARDNAME do so' in sp:
        blockers = ['Wall of Stone'] * 2
    elif 'CARDNAME must be blocked if able' in sp:
        blockers = ['Wall of Stone']
    elif 'AILogic$ BestBlocker' in sp or 'Mode$ MustBlock' in txt:
        blockers, life = ['Wall of Stone'] * 2, 4
    elif re.search(r"^A:SP\$ Pump .*can't block", sp):
        mx = (re.search(r'TargetMax\$ (\d+)', sp) or [None, '1'])[1]
        if 'Radiance' in sp:
            blockers = ['Hypnotic Specter'] * 2
        else:
            blockers = ['Wall of Stone'] * min(2, int(mx))
    else:
        m = re.search(r"Mode\$ Continuous \| AffectedZone\$ Battlefield \| Affected\$ ([^|]+) \| AddHiddenKeyword\$ CARDNAME can't block", txt)
        if not m or 'A:SP$ Effect' not in sp:
            return None, "no can't-block or lure effect"
        b = pick(m.group(1).strip(), [c for c in BLOCKERS if c[0] not in ('Hypnotic Specter',)])
        if not b:
            return None, 'no blocker it stops: ' + m.group(1)
        blockers = [b, b]
    mana_cost = (re.search(r'^ManaCost:(.*)$', txt, re.M) or [None, ''])[1].strip()
    color = main_color(mana_cost)
    lands = lands_for(mana_cost, color)
    out = []
    for hl, title, expects in ((life, 'casts it when the attack is then lethal', [f'expect=cast {name}', 'expect=life human <= 0']),
                               (20, 'keeps it when the attack still cannot win', [f'expect=nocast {name}'])):
        out += [f'[{name}: {title}]', f'cards={name}', 'activeplayer=ai', 'activephase=MAIN1',
                'aibattlefield=' + ';'.join(lands + ['Hill Giant', 'Grizzly Bears', 'Savannah Lions']),
                f'aihand={name}', 'humanbattlefield=' + ';'.join(blockers), f'humanlife={hl}',
                'until=ai:END_OF_TURN'] + expects + ['']
    return '\n'.join(out), None


def zone_moves(name, path):
    txt = open(path, errors='ignore').read()
    if 'AI:RemoveDeck:All' not in txt:
        return None, 'not flagged'
    line, kind = find_line(txt, 'ChangeZone')
    if line is None:
        return None, 'no ChangeZone ability or enter trigger'
    why = unfit(txt)
    if why:
        return None, why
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
    if origin == 'Battlefield' and valid and 'YouCtrl' not in valid and 'YouOwn' not in valid:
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
    return finish(name, txt, line, kind, board, expects, title)


def finish(name, txt, line, kind, board, expects, title, fodder=None):
    """Adds the card, the lands and cost cards it needs, and writes the scenario."""
    mana_cost = (re.search(r'^ManaCost:(.*)$', txt, re.M) or [None, ''])[1].strip()
    types = re.search(r'^Types:(.*)$', txt, re.M).group(1)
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
        if o.startswith('Sac<1/') and fodder:
            board['aibattlefield'].append(fodder + '|SummonSick')
        elif o.startswith('Sac<1/'):
            f = cheapest(o[6:].rstrip('>').split('/')[0].replace(';', ','))
            if not f or 'Land' in o:
                f = None
            if 'Land' in o:
                board['aibattlefield'] += ['Plains', 'Plains']
            elif f:
                board['aibattlefield'].append(f + '|SummonSick')  # there to be sacrificed, not to attack
            else:
                return None, 'cost ' + o
        elif o.startswith('Discard<') and 'Creature' in o:
            board['aihand'] += ['Grizzly Bears']
        elif o.startswith('Discard<'):
            n = int(re.match(r'Discard<(\d+)', o).group(1)) if re.match(r'Discard<\d+', o) else 1
            board['aihand'] += ['Plains'] * (n + 1)  # one more, as the bot may play one as its land
        elif o.startswith('PayLife<'):
            pass
        else:
            return None, 'cost ' + o
    if 'Sorcery' in types or kind == 'ETB' or 'SorcerySpeed' in line:
        until = 'ai:END_OF_TURN'
    else:
        until = 'human:END_OF_TURN'
    out = [f'[{name}: {title}]', f'cards={name}', 'activeplayer=ai', 'activephase=MAIN1']
    for k in ('aibattlefield', 'aihand', 'aigraveyard', 'ailibrary', 'ailife', 'humanbattlefield', 'humanhand', 'humanlife',
              'humanputonstack'):
        if board.get(k):
            out.append(f'{k}=' + ';'.join(board[k]))
    out.append(f'until={until}')
    out.append(f'expect=cast {name}')
    out += [f'expect={e}' for e in expects]
    return '\n'.join(out) + '\n', None


def main():
    template, cards_file, out_file = sys.argv[1:4]
    gen = {'zone-moves': zone_moves, 'damage': damage, 'destroy': destroy, 'draw': draw, 'pump': pump, 'counter': counter, 'edict': edict,
           'discard': discard, 'loselife': loselife, 'sweep': sweep,
           'gainlife': gainlife, 'dig': dig, 'tap': tap, 'general': general,
           'general-combat': lambda n, p: general(n, p, combat=True),
           'general-defense': lambda n, p: general(n, p, defense=True),
           'general-rich': lambda n, p: general(n, p, rich=True), 'breakthrough': breakthrough,
           'general-siege': lambda n, p: general(n, p, siege=True),
           'general-respond': lambda n, p: general(n, p, respond=True),
           'general-swarm': lambda n, p: general(n, p, swarm=True),
           'general-lethal': lambda n, p: general(n, p, lethal=True),
           'cantrip': lambda n, p: general(n, p, cantrip=True),
           'tutor': lambda n, p: general(n, p, tutor=True),
           'general-graveyard': lambda n, p: general(n, p, graveyard=True),
           'ritual': lambda n, p: general(n, p, ritual=True),
           'selection': lambda n, p: general(n, p, selection=True),
           'usable': lambda n, p: general(n, p, usable=True),
           'usable-combat': lambda n, p: general(n, p, usable=True, combat=True),
           'usable-defense': lambda n, p: general(n, p, usable=True, defense=True),
           'usable-siege': lambda n, p: general(n, p, usable=True, siege=True),
           'usable-respond': lambda n, p: general(n, p, usable=True, respond=True),
           'usable-graveyard': lambda n, p: general(n, p, usable=True, graveyard=True),
           'usable-tutor': lambda n, p: general(n, p, usable=True, tutor=True)}[template]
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
