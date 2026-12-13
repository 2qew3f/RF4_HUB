const {mount,E,art,ico,name,tap,btn,goto,title,pager,nav,edition,amount,controls,compact,space,pick,running,recent,go,act}=Kit
const totem={home:0,worlds:1,mods:2,saves:3,library:2,history:0,appearance:1}
function constellation({w,idx,worlds}) {
 const offset=Math.max(0,Math.min(idx-2,worlds.length-5))
 const visible=worlds.slice(offset,offset+5)
 return !visible.length?'':`<section class="orbit">
   <div class="cap">${goto('worlds','我的环境','worlds','quiet')}${pager(w,worlds)}</div>
   <div class="points">
    ${visible.map((x,i)=>{
      const y=Math.round(Math.pow((i-(visible.length-1)/2),2)*5)
      return pick(x,`<span class="orb" style="--rise:${y}px"><i></i></span>${name(x)}<small>${amount(x)} MOD</small>`)
    }).join('')}
   </div>
 </section>`
}

mount({
 shell({p,g,w},html){
   return `<div class="night">
    <header>${tap('go','home',ico('moon')+'<strong>Moonwake</strong>','mark','RF4 Hub')}
    ${space()}${btn('find','','','search','quiet','快速查找')}</header>
    ${html}
    ${nav()}
   </div>`
 },
 home(v){
  const {w,s}=v
  return `<div class="cove">
    <article>
     <div class="bar">${running(w)}<span class="phase">✧</span><small>RF4 ${E(w?.game||s.version)}</small></div>
     <h1>${w?name(w):title('editor')}</h1>
     ${w?`<p>${edition(w)} <i>·</i> ${amount(w)} MOD</p>`:''}
     ${controls(w)}
    </article>
    <div class="harbor">
      ${constellation(v)}
      <section class="dream">
       ${tap('go','editor',art(1)+`<span>${title('editor')}</span>`)}
       ${tap('go','mods',art(2)+`<span>${title('mods')}</span><small>${s.mods.length}</small>`)}
       ${tap('go','saves',art(3)+`<span>${title('saves')}</span><small>${s.backups.length}</small>`)}
      </section>
    </div>
   </div>`
 },
 inside(v,q){
    return `<div class="lounge">
      <div class="astral">${art(totem[v.g]||0)}${q.heading}${q.tools}</div>
      <div class="panels"><section class="pile">${q.tabs}${q.content}</section>
      <aside class="stack">${q.aside}${v.p!=='history'?recent(2):compact()}
      ${tap('go','home',art(0)+title('home'),'fox')}</aside></div>
    </div>`
 },
 record({k,icon,name,tag,sub,open,desc,ops}) {
    return open(`<div class="badgeLine"><i>${icon}</i>${tag}</div>${name}${sub}${desc}`)+ops
 },
 key(e,v){
   if(v.p==='home'&&['ArrowRight','ArrowLeft'].includes(e.key)){
    e.preventDefault();act('step',e.key==='ArrowLeft'?-1:1)
   }
 },
 press(e,el,v){
    if(!el.matches('.pick,.launch,.dream button'))return
    const r=el.getBoundingClientRect()
    const halo=document.createElement('i')
    halo.className='halo'
    halo.style.cssText=`top:${r.y+r.height/2}px;left:${r.x+r.width/2}px`
    document.body.append(halo)
    halo.animate([{opacity:.9,transform:'scale(.25)'},{opacity:0,transform:'scale(2)'}],{duration:820,easing:'ease-out'}).onfinish=()=>halo.remove()
 },
 paint(v) {
   if(v.s.reducedMotion||!v.selected)return
   document.querySelector('.cove article')?.animate([{opacity:.38,transform:'translateY(11px)'},{opacity:1,transform:'none'}],{duration:410,easing:'ease-out'})
 },
 enter({p}){
   const panels=document.querySelectorAll(p==='home'?'.harbor section':'.lounge .record,.lounge .pane')
   Array.from(panels).slice(0,8).forEach((el,i)=>el.animate([
     {opacity:0,transform:'translateY(12px)'},{opacity:1,transform:'none'}
   ],{duration:360,delay:i*29,easing:'ease-out',fill:'backwards'}))
 }
})
