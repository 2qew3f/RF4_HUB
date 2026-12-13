const {mount,pad,art,name,tap,btn,goto,title,t,pager,nav,identity,edition,amount,controls,val,space,quick,pick,running,recent,go,act}=Kit
function signal(w,s) {
  const points=Array.from({length:44},(_,i)=>{
    const z=Math.sin(i*.55)**2*.8+Math.sin(i*2.1)**2+.23
    return `<i style="height:${(z*(i%5===2?50:31)).toFixed(1)}%;--j:${i}"></i>`
  }).join('')
  return `<aside class="telemetry cut">
    <div class="cap"><small class="id">LINK / RF4</small>${running(w)}</div>
    <div class="signal">${art(2)}<div><b>${pad(amount(w))}</b><small>${t('已启用')} MOD</small></div></div>
    <div class="amplitude" aria-hidden="true">${points}</div>
    <div class="cap">${val('本地储备',pad(s.mods.length))}${val('全部备份',pad(s.backups.length))}${val('环境',pad(s.worlds.length))}</div>
  </aside>`
}
mount({
  shell(v,html){
    return `<aside class="dock">${tap('go','home','<b>4</b>','nmark','RF4 Hub')}
      ${nav()}${btn('find','','','search','quiet','快速查找')}</aside>
    <div class="deck">
      <header><strong><em>RF4</em> HUB</strong><i></i><small>NEON TIDE</small><div class="stripe"></div>
        ${space()}${btn('find','','Ctrl K','command','quiet')}</header>${html}
    </div>`
  },
  home({s,w,idx,worlds}){
    return `<div class="console">
      <section class="screen cut">
        <span class="id"><i></i>${t('我的环境')} &nbsp; / &nbsp; ${pad(idx+1)}</span>
        <h1>${w?name(w):t('新建环境')}</h1>
        ${w?identity(w):''}${controls(w)}
        ${pager(w,worlds)}
      </section>
      ${signal(w,s)}
      <div class="ports">
        <div class="cap"><h2>${title('worlds')}</h2>${goto('worlds','更多','arrow','quiet')}</div>
        <div class="stations" data-keep>${worlds.map((x,i)=>pick(x,`<small>F${pad(i+1)}</small>${name(x)}
          <small>${edition(x)}</small><b>${amount(x)} MOD</b>`)).join('')}
          </div>
      </div>
      <div class="launchers">${quick(['editor','mods','saves'],[3,1,0])}</div>
      ${recent(3)}
    </div>`
  },
  inside({s,w,p},q) {
    return `<section class="cap pageHead">${q.heading}${q.tools}</section>
      <div class="bus"><div class="stack bodyColumn">${q.tabs}${q.content}</div>
      <aside class="stack description">
        <div class="map cut">${art(({mods:1,config:2,saves:3})[p]||0)}
          <span class="id">RF // 04</span><strong>${pad(q.total)}</strong></div>
        ${q.aside}${space()}
      </aside></div>`
  },
  record({open,k,icon,name,sub,tag,desc,ops}){
    return open(`<div class="cap"><span class="channel">${icon} &nbsp; CH_${k}</span>${tag}</div>${name}${sub}${desc}`)+ops
  },
  enter(v){
    document.querySelector('.deck').animate([{opacity:.4,clipPath:'inset(0 15% 0 0)'},{opacity:1,clipPath:'inset(0)'}],{duration:270,easing:'ease-out'})
  },

  paint({selected,s,idx}){
    const slot=document.querySelector('.pick.selected')
    if(slot)slot.parentNode.scrollLeft=slot.offsetLeft-slot.parentNode.firstElementChild.offsetLeft
    if(!s.reducedMotion && selected) document.querySelector('.screen h1')?.animate(
      [{opacity:.1,transform:'skewX(-8deg) translateX(-10px)'},{opacity:1,transform:'none'}],{duration:230})
  },
  key(e,{worlds,p}){
    if(p==='home' && e.key.startsWith('Arrow')){
      e.preventDefault();act('step',e.key==='ArrowLeft'||e.key==='ArrowUp'?-1:1)
    }
  }
})
