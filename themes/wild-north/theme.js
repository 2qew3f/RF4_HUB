const {mount,E,pad,art,ico,name,tap,btn,goto,title,pager,nav,identity,amount,controls,label,space,pick,running,go,act}=Kit
const department={worlds:'TRAILS',mods:'GEAR',library:'SUPPLY',saves:'ARCHIVE',history:'LOGS',appearance:'CABIN'}
const patch={worlds:0,mods:1,saves:3,library:2,history:3,appearance:0}
let sequence=0
mount({
 shell({s},html) {
   return `<div class="issue"><header>
    ${tap('go','home','<b>RF4</b> <em>FIELD NOTES</em>','masthead','RF4 Hub')}
    ${nav()}${btn('find','','','search','quiet','快速查找')}
    </header>${html}</div>`
 },
 home({w,worlds,idx,s}){
   return `<section class="feature">
    <article class="story">
     <div class="cap"><span class="dateline"><b>FIELD / ${pad(idx+1)}</b> · RF4 ${E(s.version)}</span>${running(w)}</div>
     <div class="heroName">${art(0)}<strong>WILD<br>NORTH<span>.</span></strong></div>
     <div class="outfit"><h1>${w?name(w):title('editor')}</h1>${w?identity(w):''}</div>
     ${controls(w)}
    </article>
    <figure class="still">
     <div role="img" aria-label="Wild North" style="--shift:${(idx%3-1)*4}%"></div>
     <div class="cap"><span>RF4 &nbsp; · &nbsp; NORTHBOUND</span>${pager(w,worlds)}</div>
    </figure>
   </section>
   <div class="contents">
    <section class="chapters">
     <div class="cap"><h2>${title('worlds')} <sup>${pad(worlds.length)}</sup></h2>${goto('editor','新建环境','plus','quiet')}</div>
     <div class="index" data-keep>${worlds.map((x,i)=>pick(x,`<span>${pad(i+1)}</span>${name(x)}<small>${amount(x)} MOD</small>${ico('right')}`)).join('')||goto('library','添加游戏文件')}</div>
    </section>
    <div class="gear">
    ${[['mods',1,s.mods.length],['saves',3,s.backups.length],['library',2,s.games.length]].map(([p,i,n])=>tap('go',p,
      `<div class="cap"><span>/ ${department[p]}</span>${ico('arrow')}</div>${art(i)}<div class="cap"><strong>${title(p)}</strong><small>${pad(n)}</small></div>`)).join('')}
    </div>
   </div>
   <footer>${space()}${goto('history','最近动态','history','quiet')}</footer>`
 },
inside(v,q) {
   return `<div class="spread">
     <aside class="shelf"><div class="chapter"><strong>${department[v.g]||'NORTH'}<span>.</span></strong>${art(patch[v.g]||0)}</div>
     ${q.tabs}${q.aside}</aside>
     <section class="pile">
      <div class="ribbon">${q.heading}${q.tools}</div>
      ${q.content}
     </section>
    </div>`
 },
 record({k,icon,tag,name,sub,desc,open,ops}){
   return `<div class="marker"><b>${k}</b>${icon}</div>
     ${open(`<div class="bar">${name}${tag}</div>${sub}${desc}`)}${ops}`
 },
 key(e,v){
   if(v.p==='home' && ['ArrowLeft','ArrowRight'].includes(e.key)){
     e.preventDefault();act('step',e.key==='ArrowLeft'?-1:1)
   }
 },
 paint({p,idx,selected,change,s}){
   if(p!=='home')return
   const el=document.querySelector('.index .selected')
   if(el) el.parentElement.scrollTop=Math.max(0,el.offsetTop-el.parentElement.clientHeight/2+20)
   const direction=idx>=sequence?1:-1
   sequence=idx
   const image=document.querySelector('.still')
   let x
   image.onpointerdown=e=>{
    if(e.target.closest('button'))return
    x=e.clientX;image.setPointerCapture(e.pointerId)
   }
   image.onpointerup=e=>{
    if(x!=null && Math.abs(e.clientX-x)>48)act('step',e.clientX<x?1:-1)
    x=null
   }
   image.onpointercancel=()=>x=null
   if(!(change||selected)||s.reducedMotion)return
   image.firstElementChild.animate([{transform:'scale(1.075) translateX('+direction*2+'%)'},{transform:'scale(1)'}],{duration:620,easing:'cubic-bezier(.19,.8,.3,1)'})
   document.querySelector('.outfit').animate([{opacity:.3,transform:'translateX('+direction*24+'px)'},{opacity:1,transform:'none'}],{duration:280})
 },
 enter({p}) {
   const el=document.querySelector(p==='home'?'.heroName':'.chapter')
   el.animate([{clipPath:'inset(0 100% 0 0)'},{clipPath:'inset(0)'}],{duration:410,easing:'ease-out'})
 }
})
