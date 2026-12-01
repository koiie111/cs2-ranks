import json, math, sys
from pathlib import Path
from collections import defaultdict
root=Path(sys.argv[1])
for variant in ('A','B'):
    groups=defaultdict(list)
    files=sorted(root.glob('*-'+variant+'.json'))
    for file in files:
        data=json.loads(file.read_text())
        assert data['outcome']=='ok',file
        for row in data['samples']:groups[row['Name']].append((row['Us'],row['Bytes']))
    for name,rows in groups.items():
        us=sorted(x[0] for x in rows)
        percentile=lambda p:us[max(0,math.ceil(len(us)*p)-1)]
        print(f'{variant} {len(files)} runs {name}: n={len(us)} median={percentile(.5):.3f} p95={percentile(.95):.3f} p99={percentile(.99):.3f} max={us[-1]:.3f} us mean_bytes={sum(x[1] for x in rows)/len(rows):.1f}')
