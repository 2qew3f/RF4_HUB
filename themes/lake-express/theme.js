const {mount,E,pad,art,name,tap,btn,goto,host,title,pager,nav,identity,edition,controls,when,space,quick,pick,running,go,act}=Kit
const stationNo=(n)=>'L · '+pad(n+1)
function board({worlds,w,idx}) {
 const n=worlds.length
 return `<section class="board"><div class="cap"><h2>${title('worlds')}<small>DEPARTURES</small></h2>
   ${goto('editor','新建环境','plus')}</div>
   <div class="route" data-keep>
    <span class="routeLine" aria-hidden="true"></span>
    ${worlds.map((x,i)=>pick(x,`<b>${stationNo(i)}</b><i></i>
       <div>${name(x)}<small>${edition(x)}</small></div><time>${when(x.lastRun)}</time>`)).join('')||host('library','添加游戏文件')}
   </div><div class="cap platform">${pager(w,worlds)}${goto('worlds','全部环境','arrow','quiet')}</div></section>`
}
mount({
 shell({p,s},html){
  return `<div class="station">
    <header>${tap('go','home',art(0)+'<strong>湖畔站<small>LAKE EXPRESS</small></strong>','sign','RF4 Hub')}
      <div class="lineMap"><i></i><i></i><i></i><i></i><i></i></div>
      ${space()}${btn('find','','','search','quiet','快速查找')}</header>${html}
    </div>${nav()}`
 },
 home(v){
  const {s,w,worlds,idx}=v
  return `<div class="departure">${board(v)}
    <section class="ticket">
      <div class="view"><div class="trainTag">RF4 HUB <i></i> ${stationNo(idx)}</div></div>
      <div class="coupon"><section><div class="cap">${running(w)}<small>${w?when(w.lastRun,true):'RF4'}</small></div>
        <h1>${w?name(w):title('editor')}</h1>${w?identity(w):''}${controls(w)}
        </section><aside><div class="cutMark">${pad(idx+1)}</div><small>RF4 · ${E(s.version)}</small><div class="code"></div></aside>
      </div></section></div>
      ${quick(['mods','saves','history'],[1,3,2])}`
 },
 inside(v,q){
   return `<div class="inside"><aside class="rail-side"><div class="platformTitle">${art(v.p==='history'?2:1)}
    ${q.heading}</div>${q.tabs}${q.aside}</aside>
    <section class="pile"><div class="rail-top">${q.tools}<span class="perforate"></span></div>${q.content}</section></div>`
 },
 record({open,k,name,sub,tag,desc,icon,ops}){
  return open(`<div class="track"><b>${k}</b>${icon}</div><div class="fare">${name}${sub}${desc}</div>${tag}`)+ops
 },

 key(e,v) {
   if(v.p==='home' && ['ArrowUp','ArrowDown'].includes(e.key)){
     e.preventDefault();act('step',e.key==='ArrowUp'?-1:1)
   }
 },
 paint(v){
   const a=document.querySelector('.pick.selected')
   if(a)a.parentNode.scrollTop=a.offsetTop-a.parentNode.clientHeight/2+a.clientHeight/2
   if(v.s.reducedMotion)return
   if(v.selected)document.querySelector('.coupon .cutMark')?.animate([
      {transform:'rotate(-23deg) scale(1.7)',opacity:.15},{transform:'rotate(-8deg) scale(.94)',offset:.68},
      {transform:'rotate(-10deg)'}],{duration:290})
   if(v.change||v.selected)document.querySelector('.lineMap').animate([
     {clipPath:'inset(0 100% 0 0)'},{clipPath:'inset(0)'}],{duration:460})
 }
})
