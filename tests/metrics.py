from pathlib import Path
from statistics import median
from bisect import bisect_left
import csv, sys
root=Path(__file__).parent
def read(f):
    return list(csv.DictReader(line for line in f.read_text(encoding='utf-8-sig').splitlines() if not line.startswith('#')))
rows=[]
for name in sys.argv[1:]:
    events=root/(name+'.csv')
    assert '# PASS' in events.read_text(encoding='utf-8-sig')
    frames=read(root/(name+'-frames.csv'))
    load=read(root/(name+'-load.csv'))
    assert all(int(x['present_status'])==0 for x in frames)
    ft=[float(x['ms']) for x in frames]
    def hz(a,b):
        return 1000*(bisect_left(ft,b)-bisect_left(ft,a))/(b-a)
    def lows(a,b):
        return min(hz(a+t,a+t+200) for t in range(0,int(b-a)-199,10))
    def longest(a,b):
        return max(float(t['interval_ms']) for t in frames if a<=float(t['ms'])<b)
    for rec in read(events):
        if "release" in rec:
            start,ready,first,release,focus,begin,grab,finish=[float(rec[k]) for k in ("invoke","ready","first_render","release","focus","grab_start","grab_end","finish")]
            assert start<=begin<grab<=ready<release<=focus<=finish and start<first<release
            assert all(int(x["thermal"])==0 for x in load if start<float(x["ms"])<=finish)
            print(name,{key:round(value,2) for key,value in dict(ready=ready-start,first=first-start,grab=grab-begin,focus=focus-release,finish=finish-release,base=hz(start-1000,start),pre=lows(start-1000,start),capture=lows(start,release),post=lows(release,release+500),gap=longest(start,release+500)).items()})
            continue
        k,s,o,fc,r,n=[float(rec[x]) for x in ('key','enter','open','paint','dom','navigate')]
        assert k<s<n<r and fc>s and s<o and int(rec['engine_launches'])==1
        end=s+2000
        assert end<float(rec['done']) and float(rec['search_start'])>=s
        assert (k<float(rec['homepage'])<s) if rec['mode']=='google' else float(rec['homepage'])==0
        t=[i for i in load if k-1000<float(i['ms'])<end]
        assert all(int(x['thermal'])==0 for x in t)
        base=hz(k-1000,k)
        lowkey=lows(k,k+1000)
        lowenter=lows(s,s+1000)
        observed=min(lowkey,lowenter,lows(k,end))
        d=dict(run=name,mode=rec['mode'],page=rec['type'],wait=s-k,init=float(rec['ready'])-float(rec['init']),nav=n-s,paint=fc-s,show=r-s,opened=o-s,base=base,base_low=lows(k-1000,k),key_fps=hz(k,k+1000),enter_fps=hz(s,s+1000),key_low=lowkey,enter_low=lowenter,min_fps=observed,drop=100*(1-observed/base),key_gap=longest(k,k+1000),enter_gap=longest(s,s+1000),maxgap=longest(k,o+200),cpu=median(float(i['cpu_pct']) for i in t),gpu=median(float(i['gpu_pct']) for i in t),temp=max(int(i['temp_c']) for i in t))
        d['maxgap']=longest(k,end)
        d['request']=float(rec['search_start'])-s
        d['layer']=float(rec['layer'])-s
        d['home']=float(rec['homepage'])-k if rec['mode']=='google' else 0
        d['renderer_gap']=float(rec['largest_gap'])
        d['render_count']=int(rec['render_count'])
        d['first_render']=float(rec['first_render'])-s
        rows.append({k:round(v,2) if type(v)==float else v for k,v in d.items()})
        print(name, ' '.join(str(rows[-1][c]) for c in ['mode','page','paint','show','opened','base','key_low','enter_low','min_fps','key_gap','enter_gap','cpu','gpu']))
if not rows: sys.exit(0)
with (root/'timings.csv').open('w',newline='',encoding='utf-8') as f:
    writer=csv.DictWriter(f,fieldnames=list(rows[0]))
    writer.writeheader()
    writer.writerows(rows)
for page in ('search',):
    for mode in ('google','first','enter'):
        ts=[r for r in rows if r['mode']==mode and (page=='all' or r['page']==page)]
        if ts:print(page,mode,{k:round(median(r[k] for r in ts),2) for k in list(rows[0])[3:]})
