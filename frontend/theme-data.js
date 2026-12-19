'use strict'
// The workshop and the offline author kit always start with a fictional library.
function themeFixture(catalog,examples) {
  const populated = []
  const db = {
    preferences:{theme:'morning', language:'zh', layout:'classic'}, worlds:populated, events:[], packages:[],
    bases:[], pending:[], snapshots:[], community:[], backups:[], releases:[], externals:[],
  }
  const model = {
    db, appearance:catalog, version:'0.4.4', root:'Library', available:225485783040, downloadSize:0,
    ofcm:{api:'0.8.0',stock:'v0.1.13',compatibleBuilds:['plus'],
      builds:['a','b'].map(x=>({commit:x.repeat(40),stock:'v0.1.13',date:'2026-12-12',game:'4.0.25034',
        api:'0.8.0',release:x==='a'?{tag:'preview-'+x.repeat(12),preview:true,client:{bytes:97908879},overlay:{bytes:186183}}:null}))}, controls:{}, saveIds:[], themeBundles:examples, partials:[], diagnostics:{}
  }
  const v='4.0.25034'
  db.bases.push({id:'b',version:v,channel:'standalone-win64',proof:'package',healthy:true,
    sharedBytes:43890000000,bytes:44430000000,build:'25034'})
  db.community = [
    ['Lake Journal','钓获笔记，按水域整理每次出发的收获。'],
    ['Weather Glass','在小地图旁显示风向和当前气温。'],
    ['Quiet Shore','收起非必要提示，让视野更开阔。'],
    ['Lake Compass','在地图上标记上次垂钓的位置。'],
  ].map(([name,description],i)=>({
    id:'note'+i,name,description,sides:i===0||i===3?['client','server']:['client'],
    categories:[],author:'RF4 Hub',version:'1.0.'+i,apiVersion:'0.8.0',gameVersion:v
  }))
  // The last listing is intentionally not yet in the local library.
  db.packages = db.community.slice(0,-1).map(m=>({
    id:m.id, mod:{...m,client:true,server:m.sides.length>1,dependencies:m.id==='note0'?['note1']:[],capabilities:[],entryFiles:[],settings:{}},
    kind:'mod',digest:'sample',bytes:160000,version:m.version,gameVersion:v
  }))
  db.packages.push(
    {id:'stock',kind:'server',version:'v0.1.13',gameVersion:v,bytes:120795955},
    {id:'plus',kind:'enhanced',version:'v0.1.13+demo',gameVersion:v,bytes:121634816},
    {id:'client',kind:'framework',version:'0.8.0',gameVersion:v,bytes:81516000}
  )
  for(const [i,name] of ['我的湖畔','松林水库','星辰大海','落日渔场','小河弯'].entries()){
    const id='world-'+i
    const setup={baseId:'b',serverId:i===0?'plus':'stock',frameworkId:i%2?'':'client',region:'CN',logLevel:'Info',
      mods:(i%2?[]:i===0?[0,1,2]:[2]).map(n=>({packageId:'note'+n,enabled:true,settings:{}}))}
    populated.push({id,name,created:'2026-06-01',setup,cover:[3,1,5,4,6][i],
      lastRun:'2026-06-1'+(7-i)+'T09:40:00'})
    model.controls[id]={status:'idle',primary:'resume'}
    model.saveIds.push(id)
  }
  db.events=['backup','apply','create'].map((task,i)=>({
    state:'ok',task,worldId:populated[i].id,when:populated[i].lastRun,detail:['25.8 MiB','Weather Glass','RF4 4.0.25034'][i]
  }))
  db.backups=[1,2,0,1,0,0].map((n,i)=>({
    worldId:populated[n].id,name:populated[n].name,id:'b'+i,count:3,digest:'backup-'+i,setup:populated[n].setup,
    bytes:21000000+1200000*i,created:'2026-06-1'+(i+2)+'T18:05:10'
  }))
  return model
}

// Project a small public view, never the native model or its file/URL/diagnostic fields.
function themeState(page,selected,preview=false) {
  const data=preview ? themeFixture(null,[]) : model
  const source=data.db
  const pack=new Map(source.packages.map(p=>[p.id,p]))
  const games=new Map(source.bases.map(b=>[b.id,b]))
  const saves=new Set(data.saveIds)
  const text=(v,n=120)=>typeof v==='string'?v.slice(0,n):''
  const mod=m=>({
    id:m.id, name:text(m.name), version:text(m.version), author:text(m.author),
    description:text(m.description,500), game:text(m.gameVersion),
    client:!!(m.client||m.required||m.sides?.includes('client')),
    server:!!(m.server||m.sides?.some(x=>x.startsWith('server'))),
    dependencies:(m.dependencies||[]).map(x=>text(x,128)),loadAfter:(m.loadAfter||[]).map(x=>text(x,128)),
    api:text(m.apiVersion),required:!!m.required,nativePatch:!!m.nativePatch
  })
  const revision = p => /^[a-f0-9]{40}$/.test(p?.source) ? p.source : p?.id
  const worlds=source.worlds.map(w=>{
    const c=data.controls[w.id] || {}, s=w.setup, srv=pack.get(s.serverId)
    return {
      id:w.id,name:text(w.name),game:text(games.get(s.baseId)?.version),service:text(srv?.version),
      clientRevision:revision(pack.get(s.frameworkId)) || s.clientRevision || '',
      serverRevision:(srv?.kind==='enhanced'?revision(srv):s.serverRevision) || '',
      server:srv?.kind==='enhanced',client:!!s.frameworkId,created:w.created,lastRun:w.lastRun||'',
      archived:!!w.archived,pinned:!!w.pinned,hasSave:saves.has(w.id),current:!!c.current,panel:!!c.panel,locked:!!s.keepPureServer,
      status:c.status||'fault',primary:c.primary||'diagnose',
      modDrift:!!data.modDrift?.includes(w.id),
      mods:s.mods.map(slot=>({id:slot.packageId,enabled:!!slot.enabled,automatic:!!slot.automatic})),
      issues:(data.diagnostics?.[w.id]||[]).length
    }
  }).sort((a,b)=>Number(b.pinned)-Number(a.pinned)||(b.lastRun||b.created||'').localeCompare(a.lastRun||a.created||''))
  const recent=preview ? worlds[0]?.id : latest()?.id
  return {
    look:displayThemeName(), design:selectedDesign()?.source.id,
    themes:[...freeCatalog().values()].filter(d=>!preview || bundledThemes().includes(d.files)).map(d=>({
      id:d.source.id,name:text(d.source.name),version:text(d.source.version),author:text(d.author)
    })),
    page,preview,version:model.version,language:language(),locale:locale(),reducedMotion:!!db.preferences.reducedMotion,
    available:data.available,selected:worlds.some(x=>x.id===selected) ? selected : (recent||''),
    worlds,recent:recent||'',
    community:source.community.map(m=>({...mod(m),key:'@mod:'+m.id})),
    mods:source.packages.filter(p=>p.kind==='mod' && p.mod).map(p=>({...mod(p.mod),key:p.id,bytes:p.bytes})),
    games:source.bases.map(b=>({version:text(b.version),ready:!!usableBase(b),bytes:b.bytes,shared:b.sharedBytes})),
    modApi:text(data.ofcm?.api),
    builds:(data.ofcm?.builds||[]).map(r=>({commit:r.commit,stock:r.stock,date:r.date.slice(0,10),game:r.game,
      channel:!r.release?'source':r.release.preview?'preview':'stable',tag:text(r.release?.tag),api:text(r.api),
      clientBytes:r.release?.client.bytes||0,overlayBytes:r.release?.overlay.bytes||0,archived:!!r.release?.archived,
      serverBytes:r.release?.server?.bytes||0,resourceTags:(r.resourceTags||[r.stock]).map(tag=>text(tag)),
      clientAvailable:r.clientAvailable!==false,serverAvailable:r.serverAvailable!==false})),
    services:[...new Set([...source.packages.filter(x=>x.kind==='server').map(x=>x.version),...source.releases.map(x=>x.tag)])],
    components:source.packages.filter(p=>['server','enhanced','framework'].includes(p.kind))
      .map(p=>({kind:p.kind,revision:revision(p),version:text(p.version),game:text(p.gameVersion),bytes:p.bytes})),
    backups:source.backups.map(b=>({id:b.id,worldId:b.worldId,name:text(b.name),bytes:b.bytes,created:b.created,count:b.count})),
    externalCount:source.externals.length,snapshotCount:source.snapshots.length,pending:source.pending.length,
    events:source.events.slice(0,120).map(e=>({worldId:e.worldId,when:e.when,task:text(e.task),state:text(e.state)}))
  }
}
