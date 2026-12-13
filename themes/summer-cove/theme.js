const {mount,art,ico,name,tap,btn,goto,host,title,t,pager,nav,identity,edition,controls,when,label,space,pick,running,go}=Kit
const stamp=(p,i,label,count)=>tap('go',p,art(i)+`<div><b>${t(label)}</b><small>${count}</small></div>`,'stampBtn')
function inbox(v) {
 const {worlds,w}=v
 return `<aside class="inbox"><div class="cap"><h2>${title('worlds')}</h2>${btn('go','editor','','plus','','新建环境')}</div>
   <div data-keep class="letters">${worlds.map((x,n)=>pick(x,`<i class="portrait tone-${n%4}">${ico(['fish','sun','wave','flag'][n%4])}</i>
     <div>${name(x)}<small>${edition(x)}</small></div><time>${when(x.lastRun)}</time>`)).join('')||host('library','添加游戏文件')}</div>
   ${goto('worlds','全部环境','arrow','quiet')}</aside>`
}
mount({
 shell(v,html){
  return `<header>${tap('go','home',ico('sun')+'<strong>RF4 Hub</strong>','brand','RF4 Hub')}
    ${nav()}${btn('find','','','search','quiet','快速查找')}</header>
    <div class="airmail">${html}</div>`
 },
 home(v){
  const {w,s,worlds}=v
  return `<div class="mailbox">
    ${inbox(v)}
    <section class="letterside">
      <section class="postcard">
        <div class="image"><i class="seal"></i><span>SUMMER COVE</span></div>
        <section class="message">
          ${art(0,'gull')}<div class="ink">晴海来信 / RF4</div>
          ${running(w)}<h1>${w?name(w):title('editor')}</h1>
          ${w?identity(w):''}${controls(w)}
        </section>
      </section>
      <div class="stamps">
        ${stamp('mods',1,'MOD 中心',s.mods.length+' MOD')}
        ${stamp('saves',2,'存档与备份',s.backups.length+' '+t('备份'))}
        ${stamp('history',3,'最近动态',when(s.events[0]?.when,true))}
      </div>
    </section>
    <footer>${pager(w,worlds)}${space()}</footer>
   </div>`
 },

 inside(v,q){
  return `<div class="sorting"><section class="sideTop">${art(({config:1,mods:3,saves:2})[v.p]||0)}${q.heading}${q.tools}</section>
   <div class="sheets"><aside class="stack">${q.tabs}${q.aside}</aside><section class="pile">${q.content}</section></div></div>`
 },
 record({open,name,sub,desc,tag,k,ops,icon}){
  return open(`<div class="cap">${icon}${tag}</div><div class="cap">${name}<i class="no">${k}</i></div>${sub}${desc}`)+ops
 },
 paint({s,selected,change}){
   const picked=document.querySelector('.letters>.selected')
   if(picked)picked.parentElement.scrollTop=picked.offsetTop-60
   if(s.reducedMotion)return
   if(change||selected)document.querySelector('.gull')?.animate([{transform:'translate(60px,-30px) rotate(11deg)',opacity:.1},
     {transform:'translate(0px,4px) rotate(-4deg)',offset:.72},{transform:'none'}],{duration:490,easing:'ease-out'})
 },
 enter(){document.querySelector('.airmail').animate([{transform:'rotate(-1deg) translateY(16px)',opacity:.2},{transform:'none',opacity:1}],{duration:320})}
})
