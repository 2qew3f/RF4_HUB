// SDK only: isolated markup + fake data. No Hub bridge or real environment commands.
const frame = document.querySelector('iframe')
const notice = document.querySelector('output')
const worldList = [
  {number:'L-01',name:'我的湖畔',edition:'双端 MOD 增强版',count:3,status:'可出发'},
  {number:'L-02',name:'松林水库',edition:'纯净版',count:0,status:'可出发'},
  {number:'L-03',name:'冰湖日记',edition:'客户端 MOD 增强版',count:1,status:'可出发'}
]
let chosen=worldList[0], source=sample
const tagNames = new Set('meta title style main header footer nav section aside article h1 h2 h3 p b strong code small span button div img i em ol ul li time hr br'.split(' '))
const messages={play:'启动',configure:'配置',mods:'MOD 中心',saves:'存档与备份'}
function paint(html) {
  const doc=frame.contentDocument
  const tpl=doc.createElement('template')
  tpl.innerHTML=html
  const view=tpl.content
  if(view.querySelectorAll('*').length>350) throw Error('元素过多')
  for(const el of view.querySelectorAll('*')){
    if(!tagNames.has(el.localName) || el.namespaceURI!=='http://www.w3.org/1999/xhtml') throw Error(el.localName)
    for(const attr of el.attributes)
      if(!/^(class|id|style|lang|alt|aria-label|charset|data-(text|each|action|art))$/.test(attr.name)) throw Error(attr.name)
    if(el.dataset.action && (el.localName!=='button'||!(Object.hasOwn(messages,el.dataset.action)||el.dataset.action==='select'))) throw Error('未知操作')
  }
  if(!view.querySelector('button[data-action=play]') || !view.querySelector('[data-text=name]')) throw Error('缺少名称或启动按钮')
  function bind(node,data) {
    for(const el of node.querySelectorAll('[data-text]')){
      if(!Object.hasOwn(data,el.dataset.text)) throw Error(el.dataset.text)
      el.textContent=data[el.dataset.text]
    }
  }
  for(const img of view.querySelectorAll('img[data-art=cabin]')) img.src=illustration
  for(const list of view.querySelectorAll('[data-each]')){
    if(list.dataset.each!=='worlds'||list.children.length!==1||list.querySelector('[data-each]')) throw Error('列表结构错误')
    const row=list.firstElementChild
    list.replaceChildren(...worldList.map(w=>{
      const item=row.cloneNode(true)
      item.setAttribute('aria-current',String(chosen===w))
      bind(item,w)
      for(const button of item.querySelectorAll('[data-action=select]'))button.addEventListener('click',()=>{chosen=w;render()})
      return item
    }))
    list.querySelectorAll('[data-text]').forEach(el=>el.removeAttribute('data-text'))
  }
  bind(view,chosen)
  for(const el of view.querySelectorAll('button[data-action]')){
    const key=el.dataset.action
    if(key!=='select')el.addEventListener('click',()=>{notice.textContent='模拟操作：'+messages[key]+' · '+chosen.name})
  }
  doc.body.replaceChildren(view)
  const play=doc.body.querySelector('button[data-action=play]')
  if(!play?.getClientRects().length)throw Error('没有可见的启动按钮')
}
function render(){
  try{paint(source);notice.textContent='当前环境 · '+chosen.name}
  catch(err){source=sample;paint(sample);notice.textContent='已恢复示例 · '+err.message}
}
frame.onload=render
frame.srcdoc=`<!doctype html><meta charset="utf-8"><meta http-equiv="Content-Security-Policy" content="default-src 'none';style-src 'unsafe-inline';img-src data:;form-action 'none';base-uri 'none'"><body></body>`
document.querySelector('#reset').onclick=()=>{source=sample;render()}
document.querySelector('input').onchange=async event=>{
  const file=event.target.files[0]
  event.target.value=''
  if(!file)return
  if(file.size>65536){notice.textContent='最大 64 KiB';return}
  source=await file.text()
  render()
}
