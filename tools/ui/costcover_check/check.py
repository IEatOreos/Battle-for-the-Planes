# Checks the game's CostCover.cs against the reference tools/ui/cost_cover2.py on a folder of card pictures:
# both must find the same rectangle (or none) and paint exactly the same pixels.
# Usage: dotnet build tools/ui/costcover_check -o <out>; python check.py <out>/costcover_check(.exe|.dll) <folder>
import sys, os, subprocess, tempfile, numpy as np
from PIL import Image
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..'))
import cost_cover2 as cc
exe, folder = sys.argv[1], sys.argv[2]
cmd = ['dotnet', exe] if exe.endswith('.dll') else [exe]
tmp = tempfile.mkdtemp(); fin, fout = os.path.join(tmp, 'in.rgb'), os.path.join(tmp, 'out.rgb')
bad = 0
for f in sorted(x for x in os.listdir(folder) if x.lower().endswith('.jpg')):
    n, wide = cc.COSTS.get(f.split('_')[0], (0, 0))
    a = np.ascontiguousarray(np.asarray(Image.open(os.path.join(folder, f)).convert('RGB').resize((cc.W, cc.H))))
    open(fin, 'wb').write(a.tobytes())
    out = subprocess.run(cmd + [fin, str(n), str(wide), fout], capture_output=True, text=True).stdout.strip()
    span = cc.find_cost(a, n, wide)
    if span is None:
        ok = out == 'none'; msg = 'none' if ok else 'C# found ' + out
    else:
        r = (round(span[0] * cc.W), round(span[1] * cc.W), round(span[2] * cc.H), round(span[3] * cc.H))
        if out == 'none':
            ok, msg = False, 'C# none, python %s' % (r,)
        else:
            cs = tuple(int(v) for v in out.split())
            py = cc.fill(a, span)[r[2]:r[3], r[0]:r[1]]
            if cs != r:
                ok, msg = False, 'rect C# %s python %s' % (cs, r)
            else:
                d = int(np.abs(py.astype(int) - np.frombuffer(open(fout, 'rb').read(), np.uint8).reshape(py.shape).astype(int)).max())
                ok, msg = d == 0, 'rect %s, max pixel difference %d' % (r, d)
    bad += 0 if ok else 1
    print('OK  ' if ok else 'BAD ', f, msg)
print('all match' if bad == 0 else '%d mismatches' % bad)
