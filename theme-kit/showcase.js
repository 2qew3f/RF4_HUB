// The offline tour has no native bridge. All state lives in this tab until it reloads.
// Resolve gallery thumbnails from the same inline CSS as the world covers.
const thumb=document.createElement('div')
thumb.hidden=true
document.body.append(thumb)
const tourCovers=coverNames().map((_,index)=>{
  thumb.className='lake'+index
  return getComputedStyle(thumb).backgroundImage.replaceAll('"',"'")
})
thumb.remove()
const sceneThumb = key=>tourCovers[catalog.themes.find(t=>t.landscape===key)?.cover??0]
themeCover = t => tourCovers[t.cover??0]
model.reserve=0
const tour = window.parent.document
const tourThemes = [...freeCatalog().values()]
const tourPicker = tour.getElementById('look')
let tourNumber = 0
const tourHint = '离线预览 · 此操作需要在 Hub 中完成'
const simulate = '离线预览 · 仅修改本页的示例数据'
function syncTour() {
  const index = tourThemes.findIndex(d=>d === selectedDesign())
  if(index>=0) tourNumber=index
  tourPicker.value=String(index)
  tour.getElementById('motion').checked=!!db.preferences.reducedMotion
  tour.getElementById('count').textContent=(index<0?'—':String(index+1).padStart(2,'0'))+' / '+tourThemes.length
}
function stopTourDialogs(){
  if(studio) exitStudio()
  if(dlg.open) dlg.close()
}
function chooseLook(n){
  stopTourDialogs()
  tourNumber=(n+tourThemes.length)%tourThemes.length
  const d=tourThemes[tourNumber]
  Object.assign(db.preferences,{freeTheme:d.source.id,theme:d.source.extends,localTheme:''})
  draw()
  if(d.api===4) ThemeHost.reset()
  syncTour()
}
function tourPage(route){
  stopTourDialogs()
  if(ThemeHost.ready && FreeTheme.screens.includes(route)) return ThemeHost.navigate(route)
  const w=homeWorld()
  if(route==='config') return actions.worldConfig(w.id)
  if(route==='chooser'){actions.worldConfig(w.id);return actions.selectMods(w.id)}
  if(route==='editor') return actions.new()
  if(route==='gallery') return actions.openFreeLibrary()
  if(route==='saves'){ui.saveScope='all';return go('saves',w.id)}
  if(route==='library') return library('base')
  return actions.nav(route)
}
for(const [i,d] of tourThemes.entries()) tourPicker.add(new Option(d.source.name,String(i)))
tourPicker.onchange=()=>chooseLook(Number(tourPicker.value))
tour.getElementById('prev').onclick=()=>chooseLook(tourNumber-1)
tour.getElementById('next').onclick=()=>chooseLook(tourNumber+1)
tour.getElementById('jump').onchange=e=>{tourPage(e.target.value);e.target.selectedIndex=0}
tour.getElementById('motion').onchange=e=>{
  stopTourDialogs()
  db.preferences.reducedMotion=e.target.checked
  draw()
}
function tourAction(method,args,execute) {
  if(method==='start' && world(args.id)) return tourPlay(args.id)
  if(method==='stop') return tourStop()
  if(method==='backup' && world(args.id)) return actions.backup(args.id)
  if(['previewTheme','review','new','configure','edit','clone','verify','checkSave','motion','language','transfer','getMod','restoreBackup'].includes(method))
    return execute(method,args)
  toast(tourHint)
  return false
}
function tourPlay(id){
  const current=world(id)
  current.lastRun=new Date().toISOString()
  live={busy:true,worldId:id,ready:true,active:['RF4 Hub'],conflicts:[]}
  for(const w of db.worlds) model.controls[w.id]=w===current?
    {status:'game',primary:'returnGame',current:true}:{status:'busy',primary:'blocked'}
  draw()
  toast('模拟启动 · '+current.name)
}
function tourStop(){
  live={busy:false,conflicts:[]}
  for(const w of db.worlds) model.controls[w.id]={status:'idle',primary:'resume'}
  draw()
  toast('已结束模拟运行')
}
function tourApply(){
  const w=draft.id ? world(draft.id) : {
    id:'temp-'+db.worlds.length,name:draft.name,cover:draft.cover,created:new Date().toISOString()
  }
  if(!draft.id) {
    db.worlds.push(w)
    model.controls[w.id]={status:'idle',primary:'start'}
  }
  w.setup=structuredClone(draft.setup)
  draft=null
  go('world',w.id,'config')
  toast(simulate)
}
async function post(action,args={}){
  if(action==='settings') return true
  if(action==='plan'){
    const s=args.setup
    return {blocks:[],steps:[],client:[clientTitle(s)],server:[serverTitle(pkg(s.serverId))],
      proposed:s,additional:160000*s.mods.length,temporary:320000*s.mods.length,notices:[simulate]}
  }
  if(action==='editionImpact'){
    const {client,server,mods}=args.draft
    return mods.filter(m=>(!client&&m.client)||(!server&&m.server)).map(m=>m.id)
  }
  toast(tourHint)
  return null
}
async function run(action,args,after){
  if(action==='plan')return after(await post(action,args))
  if(action==='measure')return draw()
  toast(tourHint)
}
Object.assign(actions,{
  start:tourPlay,stop:tourStop,login:tourPlay,commitDraft:tourApply,
  returnGame:()=>toast('离线预览 · 正在模拟运行'),
  previewFree:id=>{chooseLook(tourThemes.findIndex(d=>d.source.id===id));go('home')},
  useFree:id=>{chooseLook(tourThemes.findIndex(d=>d.source.id===id));go('home')},
  backup:id=>{
    const w=world(id)
    db.backups.push({id:'tour-'+db.backups.length,name:w.name,worldId:id,created:new Date().toISOString(),
      count:3,digest:'tour-'+id,bytes:22700000,setup:structuredClone(w.setup)})
    draw()
    toast(simulate)
  },
})
for(const key of ['report','export','studioNew','switchRoot','controller','previewTransfer','recheck','refreshCommunity',
  'scan','pickMod','importListing','readPlan','exportFree','removeFree','deleteWorld','deleteSave','importFree',
  'acquire','focus','undoAsk','release','checkSave','acquireMod','downloadAsk'])actions[key]=()=>toast(tourHint)
new MutationObserver(syncTour).observe(main,{childList:true})
chooseLook(0)
