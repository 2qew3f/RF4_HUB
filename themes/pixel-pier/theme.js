const {mount,E,pad,art,name,tap,btn,goto,title,pager,nav,identity,edition,amount,controls,space,pick,running,go,act,notify}=Kit
function slots(v){
 const {w,worlds,idx}=v
 const base=Math.floor(idx/4)*4
 return `<div class="slots">${worlds.slice(base,base+4).map((x,i)=>
  pick(x,`<div class="cap">${art([1,3,0,2][i])}<span>SLOT ${pad(base+i+1)}</span></div>
   ${name(x)}<small>${edition(x)} / ${amount(x)} MOD</small>`)).join('')}
   ${worlds.length<4?goto('editor','新建环境','plus'):''}</div>`
}
mount({
 shell({p},html){
  return `<div class="arcade"><div class="cabinet">
    <header>${tap('go','home','<b>RF4</b> <i>PIXEL PIER</i>','logo','RF4 Hub')}
      <div class="sparkles">◆ ◆ ◆</div>${space()}${btn('find','','','search','quiet','快速查找')}</header>
    ${html}
   </div>${nav()}</div>`
 },

 home(v){
  const {w,s,worlds}=v
  return `<div class="console">
   <div class="tv">
    <section class="screen"><div class="skyfall"></div><div class="cap">${running(w)} <span>RF4 · ${E(s.version)}</span></div></section>
    <section class="cartridge">
     <div><h1>${w?name(w):title('editor')}</h1>${w?identity(w):''}</div>
     ${tap('go','mods',art(0),'kitty',title('mods'))}
    </section>
    ${controls(w)}
   </div>
   <section class="saveSelect">
    <div class="cap"><h2>${title('worlds')}</h2>${pager(w,worlds)}</div>
    ${slots(v)}
    <div class="toolsRow">${goto('editor')+goto('worlds','全部环境','right')}</div>
   </section>
   </div>
   <section class="hotkeys">
    ${[['mods',1,s.mods.length],['saves',2,s.backups.length],['library',3,s.games.length]].map(([p,i,n])=>
      tap('go',p,art(i)+`<b>${title(p)}</b><span>× ${pad(n)}</span>`)).join('')}
   </section>`
 },
 inside(v,q){
  return `<div class="hud">
    <section class="paneTop">${art(v.p==='mods'?1:v.p==='saves'?2:3)}${q.heading}${q.tools}</section>
    <div class="inventory"><div class="pile">${q.tabs}${q.content}</div>
    <aside class="stack">${q.aside}<button class="buddy" data-do="pet">${art(0)}<span>+ 1 ♥</span></button></aside></div></div>`
 },
 record({icon,k,open,name,tag,sub,ops,desc}){
  return open(`<div class="cap"><i>${icon}</i>${tag}</div>${name}${sub}${desc}`)+ops
 },
 key(e,v){
  const n={ArrowUp:-2,ArrowDown:2,ArrowLeft:-1,ArrowRight:1}[e.key]
  if(n && v.p==='home') {e.preventDefault();act('step',n)}
 },
 actions:{pet(){notify('♥ +1')}},
 press(e,el,v) {
   if(!el.matches('.buddy,.pick,.kitty,.launch')) return
   const {x,y,width}=el.getBoundingClientRect()
   const life=document.createElement('b')
   life.className='heart'
   life.textContent='♥'
   life.style.cssText=`left:${x+width/2}px;top:${y}px`
   document.body.append(life)
   life.animate([{opacity:1},{opacity:0,transform:'translateY(-55px)'}],{easing:'steps(6)',duration:470}).onfinish=()=>life.remove()
 },
 paint({selected,change,s}){
  if(s.reducedMotion)return
  if(selected||change)document.querySelector('.kitty')?.animate([{transform:'translateY(0)'},{transform:'translateY(-12px)',offset:.5},
     {transform:'translateY(0)'}],{duration:380,easing:'steps(4)'})
 },
 enter(){
   document.querySelector('.cabinet').animate([{clipPath:'inset(47% 0)'},{clipPath:'inset(0)'}],{duration:245,easing:'steps(7)'})
 }
})
