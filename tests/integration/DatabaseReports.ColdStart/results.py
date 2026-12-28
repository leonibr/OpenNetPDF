"""Summarize independent fresh workers. Run from the repository root."""
import json
import os
from pathlib import Path
from statistics import median

folder = Path('artifacts/database/cold')
next_rounds = os.environ.get('AOT_ROUNDS') == 'final'
runs = [('screen', 3, [0, *range(21,31)]), ('confirm', 7, [0,26,28,29])]
if next_rounds:
    folder /= 'next'
    runs = [('final', 15, [29,37])]
print('# Managed PDF streaming · process-cold browser measurements')
print('\nLinux x64, .NET 10.0.14, four logical processors exposed to .NET. '
      'Each cell shows single SQLite value / 500 rows. Times in ms. '
      'One fresh worker and one download per sample, shared Chromium, OS caches left intact.')
for name, count, ids in runs:
    data = [json.loads(line) for line in (folder / (name+'.jsonl')).read_text().splitlines()]
    assert len(data) == len(ids)*count*2
    print(f'\n## {name.title()} · medians of {count} launches per input')
    print('\n|Round|Host|Bind|First page¹|Click → save|Launch → save|Managed B²|RSS increase MiB|')
    print('|---|---|---:|---:|---:|---:|---:|---:|')
    def pair(key, scale=1, digits=2):
        return ' / '.join(f'{median(x[key] for x in group)/scale:,.{digits}f}' for group in groups)
    def select(i):
        groups = [[x for x in data if x['id']==i and x['mode']==m] for m in ('single','rows')]
        for group in groups:
            assert sorted(x['block'] for x in group)==list(range(count))
        return groups
    for i in ids:
        groups = select(i)
        row = groups[0][0]
        host = row['build']+' '+row['host']+(' PGO off' if i==24 else '')
        print('',i or 'Base',host,pair('boot'),pair('firstPage'),pair('elapsed'),pair('cold'),
              pair('allocated',1,0),pair('rssGrowth',2**20),'',sep='|')
print('\n¹ From handler entry to first page write completion. The browser overlap check runs separately.')
print('\n² Process-wide managed allocations during the report handler. RSS increase uses 5 ms samples from before click through save. Short peaks can be missed.')
print('\n## Confirmation detail')
print('\n|Round|Preparation ms|Preparation B|Launch → home ms|Idle RSS MiB|Handler ms|Launch → save range ms|Launches under 200 ms|')
print('|---|---:|---:|---:|---:|---:|---:|---:|')
for i in ids:
    groups = select(i)
    spread = ' / '.join(f"{min(x['cold'] for x in g):.1f}–{max(x['cold'] for x in g):.1f}" for g in groups)
    hits = ' / '.join(str(sum(x['cold']<200 for x in g)) for g in groups)
    print('',i or 'Base',pair('setup'),pair('setupAllocated',1,0),pair('navigation'),pair('idleRss',2**20),pair('total'),spread,hits,'',sep='|')

print('\n## Change from control')
print('\nPositive percentages indicate a reduction in the median. Negative values indicate an increase.')
print('\n|Round|Bind|Click → save|Launch → save|RSS increase|Managed allocations|')
print('|---|---:|---:|---:|---:|---:|')
base = select(ids[0])
for i in ids[1:]:
    groups = select(i)
    def reduction(key):
        return ' / '.join(f"{1-median(x[key] for x in g)/median(x[key] for x in b):.1%}"
                          for g, b in zip(groups, base))
    print('',i,*(reduction(k) for k in ('boot','elapsed','cold','rssGrowth','allocated')),'',sep='|')
