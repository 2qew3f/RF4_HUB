const {mount,E,pad,art,ico,name,tap,btn,goto,title,t,nav,identity,amount,controls,when,label,compact,space,pick,running,recent,go,render}=Kit
let sort='recent',reverse=false,expanded=true
const indexOne=w=>w?.lastRun||''
function ordered(v) {
 const compare=(a,b)=>sort==='recent'?indexOne(b).localeCompare(indexOne(a)):
   sort==='name'?a.name.localeCompare(b.name):amount(b)-amount(a)
 return v.worlds.slice().sort((a,b)=>reverse?-compare(a,b):compare(a,b))
}
function column(key,label,tip) {
 return tap('order',key,E(label)+(sort===key?ico('sort'):''),sort===key?(reverse?'asc sorted':'sorted'):'',t(tip))
}
function sheet(v){
 const worlds=ordered(v)
 return `<div class="ledger">
    <div class="legend">${column('name',t('环境名称'),'按名称排序')}
      <span>RF4</span>${column('count','MOD','按 MOD 数量排序')}
      ${column('recent',t('上次游玩'),'按最近游玩排序')}</div>
    <div class="items" data-keep>
    ${worlds.map(x=>pick(x,`<b>${ico('worlds')}${name(x)}</b>
      <small>${E(x.game)}</small><span>${amount(x)}</span><time>${when(x.lastRun,true)}</time>`)).join('')||
      `<div class="empty">${art(0)}${goto('editor')}</div>`}
    </div>
   </div>`
}
function inspector(v){
 const w=v.w
 return `<aside class="inspect">
    <div class="cap">${running(w)}${w?btn('world',w.id,'','arrow','quiet','环境详情'):''}</div>
    <div class="fold">${art(0)}</div>
    <h2>${w?name(w):title('editor')}</h2>
    ${w?identity(w):''}${controls(w)}
    ${w?`<dl><dt>${title('saves')}</dt><dd>${v.s.backups.filter(x=>x.worldId===w.id).length}</dd>
      <dt>${t('上次游玩')}</dt><dd>${when(w.lastRun,true)}</dd></dl>
      <div class="bar">${btn('backup',w.id,'创建备份','saves')}${btn('clone',w.id,'创建副本','copy')}</div>`:''}
   </aside>`
}
mount({
 shell(v,html){
   return `<div class="workspace ${expanded?'':'tight'}">
     <div class="rail">
      ${tap('go','home',art(0)+'<strong>RF4 <b>Hub</b></strong>','logo','RF4 Hub')}
      ${nav()}${space()}
     </div>
     <div class="desk">
      <header>
        <h1>${v.p===v.g?v.caption:tap('go',v.g,title(v.g),'crumb')+ico('right')+v.caption}</h1>
        ${tap('find','',ico('search')+'<span>'+t('快速查找')+'</span><kbd>Ctrl K</kbd>','lookup')}
        ${goto('editor','新建环境','plus','primary')}
      </header>
      ${html}
     </div>
   </div>`
 },
 home(v){
  const stats=[['worlds',v.count],['mods',v.s.mods.length],['archive',v.s.backups.length]]
  return `<div class="columns">
    <section class="pile">
     <div class="numbers">${stats.map(([p,n],i)=>tap('go',p,art([3,1,2][i])+`<div><small>${title(p)}</small><b>${pad(n)}</b></div>`+ico('arrow'))).join('')}</div>
     <div class="cap"><h3>${title('worlds')}</h3>
       <div class="bar"><span class="hint"><kbd>J</kbd> <kbd>K</kbd> ${t('切换环境')}</span>${goto('worlds','全部环境','arrow','quiet')}</div>
     </div>
     ${sheet(v)}
     ${recent(3)}
    </section>
    ${inspector(v)}
   </div>`
 },
 inside(v,q){
   return `<div class="columns"><section class="pile">
    <div class="ribbon">${q.titleText===v.caption?'<div class="title">'+q.meta+(q.total?'<b>× '+q.total+'</b>':'')+'</div>':q.heading}<div class="bar">${q.tools}
     ${q.rows.some(r=>r.desc)?btn('density','','','layout','',expanded?'收起摘要':'显示摘要'):''}
     </div></div>
    ${q.tabs}${q.content}
    </section>
    <aside class="stack">${q.aside}
     <div class="spare">${art(({mods:1,saves:2,library:3})[v.g]||0)}
     ${compact()}${space()}</div>
    </aside></div>`
 },
 record({k,icon,name,sub,tag,desc,ops,open}){
  return open(`<span class="cellIcon">${icon}</span>
     <div><div class="bar">${name}${tag}</div>${sub}${desc}</div>`)+ops
 },
 key(e,v){
   if(v.p!=='home'||!['j','k','ArrowDown','ArrowUp'].includes(e.key))return
   const a=ordered(v)
   if(!a.length)return
   e.preventDefault()
   const i=(a.indexOf(v.w)+(e.key==='j'||e.key==='ArrowDown'?1:-1)+a.length)%a.length
   go('home',a[i].id)
 },
 actions:{
  order(key){
    reverse=key===sort?!reverse:false
    sort=key
    render()
  },
  density(){expanded=!expanded;render()}
 },
 paint(v){
   const row=document.querySelector('.items .selected')
   if(!row)return
   const el=row.parentElement
   if(row.offsetTop<el.scrollTop||row.offsetTop+row.clientHeight>el.scrollTop+el.clientHeight)
     el.scrollTop=row.offsetTop-el.clientHeight/2
   if(!v.s.reducedMotion && v.selected)document.querySelector('.fold .sprite').animate([
      {transform:'rotate(-6deg) translate(-13px,4px)'},{transform:'none'}],{duration:340,easing:'ease-out'})
 },
 enter(v){
   document.querySelector('.columns>aside').animate([{opacity:.5,transform:'translateX(9px)'},{opacity:1,transform:'none'}],{duration:190})
 }
})
