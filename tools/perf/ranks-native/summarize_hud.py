import json,math,sys
from pathlib import Path
for p in sorted(Path(sys.argv[1]).glob('perf-*.json')):
 d=json.loads(p.read_text());print(d['phase'])
 for name in sorted(set(x['Name'] for x in d['rows'])):
  rows=[r for r in d['rows'] if r['Name']==name];a=sorted(r['Us'] for r in rows)
  print(name,len(a),'median/p95/p99_us',*[round(a[math.ceil(len(a)*q)-1],4) for q in(.5,.95,.99)],'B',round(sum(r['Bytes'] for r in rows)/len(rows),4))
 a=sorted(d['tickIntervalsMs']);print('ticks',len(a),'median/p95/p99_ms',*[round(a[math.ceil(len(a)*q)-1],4) for q in(.5,.95,.99)],'max',round(max(a),4))
