"""Run after Record.exe and Step.exe. Uses original capture intervals, no interpolation."""
import base64, csv, json, subprocess, sys
from pathlib import Path

out=Path(sys.argv[1]).resolve() if len(sys.argv)>1 else Path(__file__).resolve().parent.parent/'out'
live=out/'fresh'
def series(folder):
    with (folder/'time.csv').open(encoding='utf-8-sig') as stream:
        rows=list(csv.DictReader(stream))
    times=[int(row['t']) for row in rows]
    assert times==sorted(set(times))
    return dict(t=times,images=[base64.b64encode((folder/row['file']).read_bytes()).decode() for row in rows])
runs=[series(live),series(out/'detail')]
assert runs[1]['t']==list(range(0,401,8))
events={k:int(t) for k,t in (row.split('=') for row in (live/'events.txt').read_text().splitlines())}
assert events['first']<=events['home']<events['enter']<=events['search']<=events['paintDetected']
timeline=runs[0]['t']
with (live/'film.ffconcat').open('w',encoding='ascii') as f:
    print('ffconcat version 1.0',file=f)
    for i,t in enumerate(timeline):
        print("file 'p%04d.jpg'"%i,"option framerate 1000",sep='\n',file=f)
        if i+1<len(timeline):print('duration %.3f'%((timeline[i+1]-t)*.001),file=f)
subprocess.run(['ffmpeg','-nostdin','-hide_banner','-loglevel','error','-y','-f','concat','-safe','0','-i','film.ffconcat','-fps_mode','vfr','-c:v','libx264','-threads','3','-crf','16','-pix_fmt','yuv420p','-movflags','+faststart','../CircleSnip-live.mp4'],cwd=live,check=True)
template="""<!doctype html><html lang="ru"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>CircleSnip · просмотр движения</title>
<style>
*{box-sizing:border-box}body{margin:0;background:#0d1321;color:#f1f6ff;font:16px/1.45 'Segoe UI',sans-serif}main{display:flex;max-width:1200px;margin:3vh auto;gap:32px;align-items:center;padding:0 20px}section{flex:1}aside{width:min(38%,435px)}img{width:100%;max-height:93vh;object-fit:contain;border-radius:20px}small,p{color:#b3c4df}h1{font-weight:500;letter-spacing:-1px;margin:8px 0}button,select{font:inherit;background:#24334e;color:white;border:none;padding:8px 13px;border-radius:18px;cursor:pointer;margin:4px 2px}button:hover,button[aria-pressed=true]{background:#b6e2ff;color:#14243c}input{width:100%;accent-color:#90deff}output{display:block;font:20px 'Consolas',monospace;margin:22px 0 12px}#markers{margin:18px 0;font-size:14px}#markers button{display:flex;justify-content:space-between;width:100%;padding:9px 15px}@media(max-width:760px){main{display:block}aside{width:100%}img{max-height:53vh}}</style>
<main><section><img id="frame" alt="Захваченное окно CircleSnip"></section>
<aside><small>KRUSOFIYA &nbsp; / &nbsp; CIRCLESNIP</small><h1>Движение поиска</h1>
<button id="real">Живая запись</button><button id="step">Шаг 8 мс</button>
<p id="note"></p><output id="counter"></output>
<input type="range" id="scrub" min="0" aria-label="Номер кадра"><button id="prev" aria-label="Назад">←</button><button id="play">Смотреть</button><button id="next" aria-label="Вперёд">→</button>
<select id="speed" aria-label="Скорость"><option value="1">1×</option><option value=".5">½×</option><option value=".25">¼×</option><option value=".1">⅒×</option></select>
<div id="markers"></div><small>Стрелки переключают кадры. Пробел запускает и останавливает просмотр. Время отсчитывается от Enter.</small></aside></main>
<script>
const runs=RUNS, events=EVENTS, el=id=>document.getElementById(id);
let s=0, i=0, origin=0, start=0, handle=0;
function stop(){cancelAnimationFrame(handle);handle=0;el('play').textContent='Смотреть'}
function show(n){const a=runs[s];i=Math.min(a.t.length-1,Math.max(0,n));el('scrub').value=i;el('frame').src='data:image/jpeg;base64,'+a.images[i];el('counter').textContent=(i+1)+' / '+a.t.length+'    '+(a.t[i]-origin)+' мс'}
function go(n){stop();show(n)}
function load(n){s=n;origin=s?0:events.enter;let a=runs[s];el('scrub').max=a.t.length-1;
el('real').setAttribute('aria-pressed',!s);el('step').setAttribute('aria-pressed',!!s);
el('note').textContent=s?'51 положение за 400 мс. Реальная выдача «Альпы» уже загружена. Это проверка траектории. Частоту экрана и скорость сети здесь измерить нельзя.':'«почему лёд скрипит» · захват окна PrintWindow. Время ожидания сохранено. Первый сигнал отрисовки может относиться к заголовку страницы.';
el('markers').replaceChildren();for(const [name,t] of (s?[['Enter',0],['Самая узкая точка',144],['Раскрытие',240],['Лупа в заголовке',334],['Окно открыто',400]]:[['Первая буква',events.first],['Главная Google',events.home],['Enter',events.enter],['Начало поиска',events.search],['Замечена отрисовка',events.paintDetected],['Возврат',events.return]])){
let b=document.createElement('button');b.textContent=name;let v=document.createElement('span');v.textContent=(t-origin)+' мс';b.append(v);b.onclick=()=>go(a.t.findIndex(x=>x>=t));el('markers').append(b)}
go(0)}
function tick(now){let t=(now-start)*Number(el('speed').value),a=runs[s].t;while(i<a.length-1&&a[i+1]<=t)i++;show(i);if(i===a.length-1)stop();else handle=requestAnimationFrame(tick)}
el('play').onclick=()=>{if(handle){stop();return}if(i===runs[s].t.length-1)show(0);start=performance.now()-runs[s].t[i]/Number(el('speed').value);el('play').textContent='Пауза';handle=requestAnimationFrame(tick)};
el('speed').onchange=stop;el('real').onclick=()=>load(0);el('step').onclick=()=>load(1);el('prev').onclick=()=>go(i-1);el('next').onclick=()=>go(i+1);el('scrub').oninput=e=>go(Number(e.target.value));
document.onkeydown=e=>{if(e.key==='ArrowLeft'||e.key==='ArrowRight'){e.preventDefault();go(i+(e.key==='ArrowLeft'?-1:1))}if(e.code==='Space'){e.preventDefault();el('play').click()}};load(0);
</script></html>"""
(out/'CircleSnip-review.html').write_text(template.replace('EVENTS',json.dumps(events)).replace('RUNS',json.dumps(runs)),encoding='utf-8')
print('Captured',len(timeline),'frames. Distinct steps',len(set(runs[1]['images'])))
