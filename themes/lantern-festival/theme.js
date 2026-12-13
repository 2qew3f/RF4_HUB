const {mount,pad,art,ico,name,tap,btn,goto,host,title,t,pager,nav,identity,edition,amount,controls,space,pick,running,go}=Kit
function ornaments(){
  return art(1,'lamp')+art(1,'lamp')
}
mount({
 shell(v,html){
  return `<header>${tap('go','home','<i>福</i><strong>RF4 Hub</strong>','seal','RF4 Hub')}
    ${nav()}${btn('find','','','search','quiet','快速查找')}</header><div id="folio">${html}</div>`
 },
 home({w,worlds,idx,s}){
   const start=worlds.length>5?Math.max(0,Math.min(idx-2,worlds.length-5)):0
   return `<div class="festival">
     <section class="greeting">${ornaments()}
       <div class="heroInk"><div class="eyebrow">岁岁有鱼 <i></i> LUCKY KOI</div>
       <h1>${w?name(w):title('editor')}</h1>${w?identity(w):''}${controls(w)}</div>
       <div class="fish" aria-hidden="true"></div>
       ${running(w)}
     </section>
     <section class="prizes">
       ${[['mods',2,s.mods.length+' MOD'],['saves',3,s.backups.length+' · '+t('备份')],['editor',0,t('独立新档')]].map(([p,n,sub])=>
         tap('go',p,art(n)+`<span><b>${title(p)}</b><small>${sub}</small></span>`+ico('right'),'prize')).join('')}
     </section>
     <div class="gather"><div class="cap"><h2>${title('worlds')} <i>·</i> ${pad(worlds.length)}</h2>${pager(w,worlds)}${goto('worlds','更多','right','quiet')}</div>
     <div class="fortunes">${worlds.slice(start,start+5).map((x,n)=>pick(x,`<strong>${pad(n+start+1)}</strong>
       ${name(x)}<small>${edition(x)} · ${amount(x)} MOD</small>${x===w?ico('check'):''}`)).join('')||host('library','添加游戏文件')}</div></div>
     <div class="notes">${space()}${goto('history','任务与记录','history','quiet')}</div>
    </div>`
 },
 inside({p,s},q){
   return `<section class="paper"><header class="cap">${art(({mods:2,saves:3,config:1,library:3,chooser:2})[p]||0)}
     ${q.heading}${q.tools}</header>${q.tabs}<div class="cols"><div class="pile">${q.content}</div>
     <aside class="stack">${q.aside}<div class="gift">${art(3)}${space()}</div></aside></div></section>`
 },
 record({open,icon,name,desc,sub,tag,ops,k}){
  return open(`<div class="token">${icon}</div>
    <div class="copy">${name}${sub}${desc}</div>${tag}`)+ops
 },
 enter(v){document.getElementById('folio').animate([{opacity:.3,transform:'translateY(12px)'},{opacity:1}],{duration:290})},
 press(e,el,v){
  if(!el.matches('.pick,.prize,.launch'))return
  const {x,y,width,height}=el.getBoundingClientRect()
  for(let i=0;i<12;i++){
   const confetti=document.createElement('i')
   confetti.className='confetti'
   confetti.style.left=x+width/2+'px'
   confetti.style.top=y+height/2+'px'
   document.body.append(confetti)
   confetti.animate([{transform:'scale(.5)'},{opacity:0,transform:`translate(${Math.cos(i*1.8)*100}px,${Math.sin(i*1.8)*60-55}px) rotate(${i*45}deg)`}],{duration:490+i*16}).onfinish=()=>confetti.remove()
  }
 }
})
