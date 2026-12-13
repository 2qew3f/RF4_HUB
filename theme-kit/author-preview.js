// Local author sandbox. No WebView bridge, no account, no live library.
studio={free:true}
main.inert=$('sidebar').inert=true
const tools=$('previewTools')
tools.innerHTML = '<div class="labBar"><strong>RF4 · Theme Lab</strong>' +
  '<select id="example" aria-label="示例主题"></select>' + previewSelector() +
  '<button id="foldTools" aria-expanded="true" aria-controls="labExtra">收起工具</button></div>' +
  '<div id="labExtra" class="labExtra"><button id="openDir">打开主题目录</button><input id="dir" type="file" webkitdirectory hidden>' +
  '<button id="refreshFiles" disabled>重新读取</button>' +
  '<select id="localeSelect" aria-label="预览语言">' + Object.entries(languages).map(([key,title])=>'<option value="'+key+'">'+title+'</option>').join('') + '</select>' +
  '<select id="previewData" aria-label="示例数据"><option value="normal">常规 · 5 个环境</option>' +
  '<option value="empty">空列表</option><option value="dense">高密度 · 18 个长名称环境</option></select>' +
  '<label><input type="checkbox" id="sampleMotion">减少动效</label><output id="authorStatus" role="status"></output></div>'
examples.forEach((files,index) => $('example').add(new Option(JSON.parse(files['theme.json']).name,index)))
$('foldTools').onclick=()=>{
  const folded=!$('labExtra').hidden
  $('labExtra').hidden=folded
  $('foldTools').setAttribute('aria-expanded',String(!folded))
  $('foldTools').textContent=folded?'展开工具':'收起工具'
}
const standardData={worlds:db.worlds,backups:db.backups,events:db.events,community:db.community}
const emptyData={worlds:[],backups:[],events:[],community:[]}
function crowdedData(){
  const worlds=Array.from({length:18},(_,i)=>{
    const name=['雨天钓组测试 · 北岸水库的第二段旅程','Les lacs du Nord · Escale de printemps',
      'Вечерняя рыбалка на озере · Северная бухта','Weekend League · November riverside session'][i%4]
    return {...populated[i%populated.length],id:'long-'+i,name:name+' '+(i+1),
      lastRun:'2026-06-'+String(28-i).padStart(2,'0')+'T09:40:00'}
  })
  const backups=worlds.map((w,i)=>({...standardData.backups[i%standardData.backups.length],
    id:'b'+i,worldId:w.id,name:w.name,created:w.lastRun,digest:'sample-'+i,setup:w.setup})).reverse()
  const events=worlds.map((w,i)=>({...standardData.events[i%standardData.events.length],worldId:w.id,when:w.lastRun}))
  const community=worlds.map((w,i)=>({...standardData.community[i%standardData.community.length],id:'demo-'+i,name:w.name}))
  return {worlds,backups,events,community}
}
const samples={normal:standardData,empty:emptyData,dense:crowdedData()}
let directory
function showFiles(files){
  const d=FreeTheme.compile(files,catalog)
  appearancePreview=d
  $('authorStatus').textContent=d.source.name+' · '+(d.skipped.join(' / ') || (d.api===4 ? d.screens.length+' 个应用页面' : Object.keys(d.trees).length+' 张模板'))
  selectPreviewPage($('themePage').value,draw)
}
function report(err){$('authorStatus').textContent='⚠ '+err.message}
async function loadFiles(entries) {
  try {
    if(entries.length>FreeTheme.maxFiles || entries.reduce((sum,[name,f])=>sum+(name.endsWith('.webp')?0:f.size),0)>524288) throw Error(FreeTheme.maxFiles+' files / 512 KiB')
    const files={}
    for (const [name,file] of entries) {
      if(name.endsWith('.webp')){
        if(file.size>192*1024) throw Error('192 KiB WebP')
        const data=new Uint8Array(await file.arrayBuffer())
        let bytes=''
        for(let i=0;i<data.length;i+=8192) bytes+=String.fromCharCode(...data.subarray(i,i+8192))
        files[name]=btoa(bytes)
        continue
      }
      if(!/^(index\.html|(?:theme|base)\.css|(?:vendor|theme)\.js|theme\.json|settings\.json|README\.md|styles\/(?:theme|controls)\.css|assets\/[a-z0-9-]+\.svg|(pages|dialogs)\/[a-z0-9-]+\.html)$/.test(name)) throw Error(name)
      files[name]=new TextDecoder('utf-8',{fatal:true}).decode(await file.arrayBuffer())
    }
    showFiles(files)
    $('example').selectedIndex=-1
  } catch(err){report(err)}
}
async function refreshDirectory() {
  try {
    const entries=[]
    async function read(dir,prefix=''){
      for await(const [name,handle] of dir.entries()){
        if(handle.kind==='directory' && !prefix && ['pages','styles','dialogs','assets'].includes(name))
          await read(handle,name+'/')
        else if(handle.kind==='file' && entries.length<FreeTheme.maxFiles) entries.push([prefix+name,await handle.getFile()])
        else throw Error(name)
      }
    }
    await read(directory)
    await loadFiles(entries)
  } catch(err){report(err)}
}
$('openDir').onclick=async()=>{
  if(!window.showDirectoryPicker) return $('dir').click()
  try {
    directory=await window.showDirectoryPicker({mode:'read'})
    $('refreshFiles').disabled=false
    await refreshDirectory()
  } catch(err){if(err.name!=='AbortError') $('dir').click()}
}
$('dir').onchange=event=>{
  const files=Array.from(event.target.files,f=>[f.webkitRelativePath.split('/').slice(1).join('/'),f])
  event.target.value=''
  loadFiles(files)
}
$('refreshFiles').onclick=refreshDirectory
$('example').onchange=e=>showFiles(examples[e.target.value])
$('themePage').onchange=e=>selectPreviewPage(e.target.value,draw)
$('previewData').onchange=e=>{
  Object.assign(db,samples[e.target.value])
  model.controls=Object.fromEntries(db.worlds.map(w=>[w.id,{status:'idle',primary:'resume'}]))
  model.saveIds=db.worlds.map(w=>w.id)
  ui.homeId=ui.id=db.worlds[0]?.id || ''
  selectPreviewPage($('themePage').value,draw)
}
$('sampleMotion').onchange=e=>{db.preferences.reducedMotion=e.target.checked;draw()}
$('localeSelect').onchange=e=>{db.preferences.language=e.target.value; draw()}
showFiles(examples[0])
