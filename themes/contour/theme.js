const {mount,pad,art,ico,name,tap,btn,title,t,pager,nav,identity,amount,controls,label,space,pick,running,go,act}=Kit
const spots=[[45,43],[22,65],[75,63],[68,26],[46,78],[24,24],[86,44],[56,59]]
const cam={x:0,y:0,z:1.2}
const clamp=(n,a,b)=>Math.max(a,Math.min(b,n))
function place({idx,worlds,w}) {
 const origin=Math.floor(idx/spots.length)*spots.length
 const pins=worlds.slice(origin,origin+spots.length)
 return `<section id="map" aria-label="${t('环境地图')}">
   <div class="plane">
     ${pins.map((x,i)=>`<div class="pin" style="left:${spots[i][0]}%;top:${spots[i][1]}%">
      ${pick(x,`<b><i>${pad(origin+i+1)}</i></b>${name(x)}`,'flag')} </div>`).join('')}
   </div>
   <div class="compass">${art(1)}</div>
   <div class="scale">${btn('zoom','1','','plus','','放大')}<output></output>
    ${btn('zoom','-1','','minus','','缩小')}${btn('zoom','0','','compass','','居中')}</div>
   <div class="instructions">${ico('pin')}${t('拖动地图，点击图钉切换环境。')}</div>
   <div class="crosshair" aria-hidden="true"></div></section>`
}
function legend({worlds,w,idx}){
 return `<div class="guide">
  <div class="cap"><div class="region">${art(0)}<div><small>CONTOUR / RF4</small><h2>${title('worlds')}</h2></div></div>${btn('go','editor','','plus','','新建环境')}</div>
  <div class="trail" data-keep>
   ${worlds.map((x,i)=>pick(x,`<b>${pad(i+1)}</b>${name(x)}<small>${amount(x)} MOD</small>`)).join('')||
     `<div class="empty">${art(3)}${title('editor')}</div>`}
  </div>
  <article>
    <div class="cap">${running(w)}${pager(w,worlds)}</div>
    <h1>${w?name(w):title('editor')}</h1>
    ${w?identity(w):''}${controls(w)}
  </article>
 </div>`
}
function locate(){
 const plane=document.querySelector('.plane')
 if(!plane)return
 const ax=(cam.z-1)/2
 cam.x=clamp(cam.x,-ax,ax);cam.y=clamp(cam.y,-ax,ax)
 plane.style.transform=`translate(${cam.x*100}%, ${cam.y*100}%) scale(${cam.z})`
 plane.style.setProperty('--inv',1/cam.z)
 document.querySelector('.scale output').textContent=Math.round(cam.z*100)+'%'
}
function zoom(d,x=.5,y=.5) {
 const z=d?clamp(cam.z+d*.25,1,2.5):1
 const ratio=z/cam.z
 cam.x=(1-ratio)*(x-.5)+cam.x*ratio
 cam.y=(1-ratio)*(y-.5)+cam.y*ratio
 cam.z=z
 locate()
}

function bindMap({selected,idx,change,s}){
 const map=document.querySelector('#map')
 const plane=map.querySelector('.plane')
 if(selected||change){
   const p=spots[idx%spots.length]
   cam.x=(.5-p[0]/100)*cam.z
   cam.y=(.5-p[1]/100)*cam.z
   const trail=document.querySelector('.trail')
   const focus=trail.querySelector('.selected')
   if(focus) trail.scrollTop=focus.offsetTop-trail.clientHeight/2+26
 }
 locate()
 let move
 map.onpointerdown=e=>{
   if(e.target.closest('button,.scale')||e.button!==0)return
   if(cam.z===1)zoom(1)
   move={id:e.pointerId,x:e.clientX,y:e.clientY,left:cam.x,top:cam.y}
   map.classList.add('moving')
   map.setPointerCapture(e.pointerId)
 }
 map.onpointermove=e=>{
   if(!move||e.pointerId!==move.id)return
   cam.x=move.left+(e.clientX-move.x)/map.clientWidth
   cam.y=move.top+(e.clientY-move.y)/map.clientHeight
   locate()
 }
 map.onpointerup=map.onpointercancel=map.onlostpointercapture=()=>{
    move=null;map.classList.remove('moving')
 }
 map.addEventListener('wheel',e=>{
    if(e.ctrlKey || e.metaKey || e.deltaY===0)return
    e.preventDefault()
    const r=map.getBoundingClientRect()
    zoom(-Math.sign(e.deltaY),(e.clientX-r.x)/r.width,(e.clientY-r.y)/r.height)
 },{passive:false})
 if(!s.reducedMotion&&(selected||change)){
  plane.querySelector('.selected b')?.animate([
   {transform:'translateY(-14px) rotate(-45deg)'},{transform:'translateY(3px) rotate(-45deg)',offset:.6},{transform:'rotate(-45deg)'}
  ],{duration:380,easing:'ease-out'})
 }
}
mount({
 shell({s},html){
   return `<div class="fieldbook">
    <header>
      ${tap('go','home',ico('compass')+'<strong>Contour</strong>','brand','RF4 Hub')}
      ${nav()}${btn('find','','','search','quiet','快速查找')}
    </header>${html}</div>`
 },
 home(v) {
   return `<div class="atlas">${place(v)}${legend(v)}</div>`
 },
 inside(v,q){
   const code=({worlds:'01',mods:'02',saves:'03',library:'04',history:'05',appearance:'06'})[v.g]||'00'
   const artIndex=({worlds:0,mods:2,saves:3,library:2,history:1,appearance:0})[v.g]||0
   return `<div class="notebook">
     <section class="pile">
      <div class="ribbon">${q.heading}${q.tools}</div>
      ${q.content}
     </section>
     <aside class="stack">
      <div class="labelMap">${art(artIndex)}
       <b>RF4 / ${code}</b></div>
      ${q.tabs}${q.aside}${space()}
     </aside>
    </div>`
 },
 record({open,icon,tag,k,name,sub,desc,ops}){
    return `<span class="marker">${k}</span>${open(`<div class="bar">${icon}${tag}</div>${name}${sub}${desc}`)}${ops}`
 },
 actions:{zoom:value=>zoom(Number(value))},
 key(e,v){
   if(v.p!=='home')return
   if(['ArrowUp','ArrowDown'].includes(e.key)){
     e.preventDefault()
     act('step',e.key==='ArrowUp'?-1:1)
   }
   if(['-','+','=','0'].includes(e.key))zoom(e.key==='-'?-1:e.key==='0'?0:1)
 },
 paint(v){if(v.p==='home')bindMap(v)},
 enter(v){
   const sheet=document.querySelector('.guide,.notebook>.pile')
   sheet.animate([{opacity:.35,transform:'translate(-15px,9px) rotate(-.4deg)'},{opacity:1,transform:'none'}],{duration:260,easing:'ease-out'})
 }
})
