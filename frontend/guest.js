// This code runs only in an opaque-origin sandbox, before any author code.
// One port per document; no native WebView objects or global RPC listener.
;(() => {
  'use strict'
  function connect(event) {
    if (event.source !== parent || event.data !== 'RF4:4' || event.ports.length !== 1) return
    removeEventListener('message', connect)
    const port = event.ports[0]
    const send = port.postMessage.bind(port)
    const parse = JSON.parse.bind(JSON), encode = JSON.stringify.bind(JSON)
    const pending = new Map(), subscriptions = new Set()
    let seq=0, state, assets, loaded=false, painted=0, revision=0, check
    // The host consumes each short-lived gesture once. Synthetic events never grant one.
    addEventListener('click', e=>{ if(e.isTrusted) send('gesture') }, true)
    addEventListener('keydown', e=>{
      if (!e.isTrusted || e.repeat) return
      if (e.ctrlKey && e.shiftKey && e.code==='F12') send('restore')
      else if (e.key==='Enter'||e.key===' ') send('gesture')
    },true)
    addEventListener('error',()=>send('error'))
    addEventListener('unhandledrejection',()=>send('error'))
    // Native requests are accepted by HubForm only from the trusted top page.
    // Also hide the WebView facade when the runtime allows it.
    try {
      if (window.chrome) Object.defineProperty(window.chrome,'webview',{value:undefined,configurable:false})
    } catch {}
    // No external transports or native object forwarding.
    for (const name of ['RTCPeerConnection','webkitRTCPeerConnection','RTCDataChannel',
      'WebTransport','WebSocket','open','showOpenFilePicker','showSaveFilePicker','showDirectoryPicker']) {
      try { Object.defineProperty(window,name,{value:undefined,writable:false,configurable:false}) } catch {}
    }
    function request(method,args={}) {
      return new Promise((resolve,reject)=>{
        const id=++seq
        const json=encode({method,args,id})
        if(json.length>32768 || pending.size>=12) return reject(Error('busy'))
        pending.set(id,{resolve,reject})
        send(json)
      })
    }
    const target=method=>id=>request(method,{id})
    const hub=Object.freeze({
      api:4,
      getState:()=>state,
      subscribe(fn) { subscriptions.add(fn); return ()=>subscriptions.delete(fn) },
      asset:key=>typeof key==='string' && Object.hasOwn(assets,key) ? assets[key] : '',
      navigate:(page,id='')=>request('navigate',{page,id}),
      native:(page,id='')=>request('native',{page,id}),
      environment:Object.freeze({
        start:target('start'),stop:target('stop'),configure:target('configure'),
        edit:target('edit'),copy:target('clone'),verify:target('verify'),admin:target('admin'),checkMods:target('reviewMods'),
        remove:target('remove'),create:()=>request('new'),review:choices=>request('review',choices),refreshBuilds:()=>request('refreshBuilds')
      }),
      mods:Object.freeze({get:target('getMod'),import:()=>request('importMod'),refresh:()=>request('refreshMods')}),
      saves:Object.freeze({create:target('backup'),check:target('checkSave'),restore:target('restoreBackup'),
        remove:target('deleteSave'),transfer:(source='',target='')=>request('transfer',{source,target})}),
      library:Object.freeze({add:()=>request('add'),import:()=>request('existing'),measure:()=>request('measure'),prepare:(revision,side)=>request('prepareBuild',{revision,side})}),
      preferences:Object.freeze({preview:target('previewTheme'),language:value=>request('language',{value}),motion:value=>request('motion',{value})})
    })
    Object.defineProperty(window,'hub',{value:hub,configurable:false,writable:false})
    const reduced=document.createElement('style')
    const freeze=Object.freeze
    function readonly(value) {
      if(value && typeof value==='object') {
        for (const v of Object.values(value)) readonly(v)
        freeze(value)
      }
      return value
    }
    function update(snapshot) {
      state=readonly(snapshot)
      document.documentElement.lang=state.locale
      reduced.textContent=state.reducedMotion ?
        '*,*::before,*::after{animation:none!important;transition:none!important;scroll-behavior:auto!important}' : ''
      for(const fn of [...subscriptions]) fn(state)
    }
    function script(code) {
      if(!code) return
      const el=document.createElement('script')
      el.textContent=code
      document.body.appendChild(el)
      el.remove()
    }
    function mount(files,snapshot) {
      assets=Object.create(null)
      for(const [key,content] of Object.entries(files)) {
        if (!key.startsWith('assets/')) continue
        assets[key]=key.endsWith('.svg') ?
          'data:image/svg+xml;charset=utf-8,'+encodeURIComponent(content) : 'data:image/webp;base64,'+content
      }
      update(snapshot)
      const doc=new DOMParser().parseFromString(files['index.html'],'text/html')
      const inline=[...doc.querySelectorAll('script')].filter(s=>!s.src && (!s.type || s.type==='text/javascript')).map(s=>s.textContent)
      for(const s of doc.querySelectorAll('script,base,meta,link')) s.remove()
      for(const key of ['base.css','theme.css']) {
        if(!files[key]) continue
        const style=document.createElement('style')
        style.textContent=files[key]
        document.head.appendChild(style)
      }
      document.head.append(...doc.head.querySelectorAll('style'),reduced)
      document.body.replaceWith(document.adoptNode(doc.body))
      const visible=el=>{
        const box=el.getBoundingClientRect()
        return box.width>0 && box.height>0 && box.right>0 && box.bottom>0 &&
          box.left<innerWidth && box.top<innerHeight &&
          (!el.checkVisibility || el.checkVisibility({opacityProperty:true,visibilityProperty:true}))
      }
      check=()=>{
        const body=document.body
        if(!body || ![...body.children].some(visible) && !visible(body)) return
        if(!body.innerText.trim() && ![...body.querySelectorAll('img,canvas,svg,video,button,input,select,[role]')].some(visible)) return
        if(revision!==painted) {
          painted=revision
          send('painted:'+painted)
        }
        if(!loaded) {
          loaded=true
          send('ready')
        }
        send('pulse')
      }
      setInterval(check,1100)
      script(files['vendor.js'])
      inline.forEach(script)
      script(files['theme.js'])
      requestAnimationFrame(check)
    }
    port.onmessage=({data})=>{
      try {
        if(data.kind==='init' && !state) {
          revision=data.revision
          mount(data.files,data.state)
        } else if(data.kind==='state' && state) {
          revision=data.revision
          update(data.state)
          requestAnimationFrame(check)
        }
        else if(data.kind==='reply' && pending.has(data.id)) {
          const task=pending.get(data.id)
          pending.delete(data.id)
          task.resolve(data.value)
        }
      } catch { send('error') }
    }
    send('connected')
  }
  addEventListener('message',connect)
})()
