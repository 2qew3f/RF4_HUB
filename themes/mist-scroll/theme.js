const {mount,pad,art,ico,name,btn,goto,host,title,t,pager,nav,identity,edition,controls,when,space,quick,pick,recent,act}=Kit
const cn=()=>hub.getState().language==='zh'
const numeral=i=>cn()&&i<10?'一二三四五六七八九十'[i]:pad(i+1)
function chapter(v){
 const {worlds,w,idx}=v
 const left=Math.max(0,Math.min(worlds.length-5,idx-2))
 return `<section class="chapters">
   <div class="sectionMark"><b>${title('worlds')}</b>${pager(w,worlds)}</div>
   <div class="books" data-keep>${worlds.slice(left,left+5).map((x,i)=>
    pick(x,`<span class="idx">${numeral(left+i)}</span><div>${name(x)}<small>${edition(x)}</small></div>
      <span class="stamp">${x===w?ico('check'):ico('right')}</span>`)).join('')||host('library','添加游戏文件')}</div>
    ${goto('editor','新建环境','plus','quiet')}
   </section>`
}
mount({
 shell({p},html){
  return `<aside class="edge"><div class="signature"><i>汀</i><span>RF4 Hub</span></div>${nav()}${btn('find','','','search','quiet','快速查找')}</aside>
    <section class="paper">${html}</section>`
 },
 home(v){
  const {w,s}=v
  return `<header><span class="stampName">烟雨汀洲</span><i></i><small>INK VALLEY</small>${space()}</header>
    <div class="album">
     <section class="picture">
       <small>${t('上次游玩')}　${when(w?.lastRun,true)}</small>
       <h1>${w?name(w):title('editor')}</h1>
       ${w?identity(w):''}${controls(w)}
       <div class="wash"></div>${art(1,'crane')}
     </section>
     ${chapter(v)}
    </div>
    <section class="ledger">
      ${quick(['mods','saves','library'],[3,2,0])}${recent(3)}
    </section>`
 },

 inside({s,w,p},q){
   return `<div class="scroll"><header>${art(({config:3,mods:2,history:1})[p]||0)}
     ${q.heading}${q.tools}</header>${q.tabs}
     <section class="spread"><div class="pile">${q.content}</div><aside class="stack">
      ${q.aside}<div class="flourish">${art(1)}<em>INK VALLEY</em></div></aside></section></div>`
 },
 record({open,n,name,desc,tag,sub,ops}){
  return open(`<b class="index">${numeral(n)}</b><div class="itemTitle">${name}${sub}</div>${tag}${desc}`)+ops
 },
 press(e,el,v){
   const r=el.getBoundingClientRect()
   const mark=document.createElement('i')
   mark.className='pulse'
   mark.style.cssText=`left:${e.clientX||r.left+r.width/2}px;top:${e.clientY||r.top+r.height/2}px`
   document.getElementById('ink').append(mark)
   mark.animate([{transform:'scale(.05)',opacity:.32},{transform:'scale(1)',opacity:0}],{duration:620,easing:'ease-out'}).onfinish=()=>mark.remove()
 },
 enter(){
   document.querySelector('.paper').animate([{opacity:0,transform:'translateX(14px)'},{opacity:1,transform:'none'}],{duration:370})
 },
 key(e,{p}){
   if(p==='home'&&['ArrowDown','ArrowUp'].includes(e.key)){
     e.preventDefault()
     act('step',e.key==='ArrowDown'?1:-1)
   }
 }
})
