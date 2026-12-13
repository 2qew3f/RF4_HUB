'use strict'

// API 1/2 use the component language. API 3 also accepts scoped HTML templates.
const FreeTheme = (() => {
  const api = typeof module !== 'undefined' && module.exports ? require('./composition.js') : HubComposition
  const html = typeof module !== 'undefined' && module.exports ? require('./html-theme.js') : HtmlTheme
  const fail = message => { throw Error(message) }
  const isKey = v => typeof v === 'string' && /^[a-z][a-z0-9-]{0,39}$/.test(v)
  const color = v => typeof v === 'string' && /^#[a-f0-9]{6}$/i.test(v)
  const object = v => v && typeof v === 'object' && !Array.isArray(v)
  const keys = (v, allowed, file) => {
    if (!object(v)) fail(file)
    for (const k of Object.keys(v)) if (!allowed.includes(k)) fail(file + ': ' + k)
  }
  const fixed = (scope, slots) => Object.fromEntries(slots.map(key => [scope + '.' + key, { required:true, variants:['standard'] }]))
  const routes = {
    home: { ...api.slots, 'home.shortcuts': { required:true, variants:['auto','list','tiles','strip','tools'] } },
    ...api.pages,
    header: fixed('header',['title','status','action','appearance','language']),
    launch: { ...fixed('launch',['status','title','description','pager']),
      'launch.actions':{ required:true, variants:['standard','wide','stack'] } },
    'mod-card': fixed('mod',['name','author','summary','meta','compatibility','actions']),
    'world-card': fixed('world',['name','summary','cover','actions']),
    world: fixed('world',['status','tabs','content']),
    overview: fixed('overview',['client','server','mods','save','usage']),
    archive: fixed('archive',['current','heading','items']),
    diagnose: fixed('diagnose',['checks','snapshots','events']),
    editor: fixed('editor',['identity','editions','setup','cover','options']),
    review: fixed('review',['client','server','summary']),
    appearance: fixed('appearance',['stock','gallery','personal','options']),
    gallery: fixed('gallery',['tools','filters','results']),
    help: fixed('help',['project','notice']),
    saves: fixed('saves',['scope','content']),
    transfer: fixed('transfer',['source','target']),
    history: fixed('history',['queue','events']),
    servers: fixed('servers',['header','versions']),
    framework: fixed('framework',['header','client','server','advanced']),
    external: fixed('external',['header','items']),
    space: fixed('space',['location','history','usage','cleanup']),
    storage: fixed('storage',['location','backups']),
    config: fixed('config', ['basics','mods','info','more']),
    chooser: fixed('chooser', ['tools','items','report']),
    detail: fixed('detail', ['intro','facts']),
  }
  for (const [page,key] of [['mods','mods.results'],['worlds','worlds.items']]) {
    const original = routes[page][key]
    routes[page] = { ...routes[page], [key]:{ ...original, variants:[...original.variants, 'rail'] } }
  }
  // Templates select the display density; records and their operations stay native.
  for (const [page,key] of [['archive','archive.items'],['history','history.events']]) {
    routes[page][key].variants.push('ledger','timeline','tiles')
  }
  const fields = {
    accent: color,
    artwork: x => typeof x === 'boolean',
    motion: x => typeof x === 'boolean',
    navigation: x => ['top','side','dock','rail'].includes(x),
    catalog: x => ['grid','list','compact','auto','rail'].includes(x),
    worlds: x => ['grid','list','compact','rail'].includes(x),
    ...Object.fromEntries(Object.entries(api.flowOptions).filter(([k]) => k !== 'config')
      .map(([k, choices]) => [k, v => choices.includes(v)])),
  }
  function settings(input, saved) {
    keys(input, Object.keys(fields), 'settings.json')
    const values = {}
    for (const [k, spec] of Object.entries(input)) {
      keys(spec, ['default','options'], k)
      const valid = value => fields[k](value) && (!spec.options || spec.options.includes(value))
      if (spec.options !== undefined && (!Array.isArray(spec.options) || spec.options.length > 12 ||
          !spec.options.every(fields[k]) || new Set(spec.options).size !== spec.options.length)) fail(k)
      if (!valid(spec.default) || (typeof spec.default === 'string' && !spec.options && k !== 'accent')) fail(k)
      values[k] = valid(saved?.[k]) ? saved[k] : spec.default
    }
    return values
  }

  function parseStyles(source) {
    const result = Object.create(null)
    const rest = source.replace(/\.([a-z][a-z0-9-]*)\s*\{([^{}]*)\}/g, (_, name, props) => {
      const pairs = props.split(';').map(x => x.trim()).filter(Boolean)
      result[name] = pairs.map(pair => {
        const [key, value, extra] = pair.split(':').map(s => s.trim())
        if (extra !== undefined || !value) fail(pair)
        if (/^(padding|gap|border-radius)$/.test(key) && /^(?:\d|[12]\d|3[0-2])px$/.test(value)) return pair
        if (key === 'text-align' && ['center','left','right'].includes(value)) return pair
        if (key === 'font-family' && ['monospace','serif','sans-serif'].includes(value)) return pair
        if (key === 'font-size' && /^(?:1[4-9]|[2-4]\d|5[0-6])px$/.test(value)) return pair
        if (key === 'letter-spacing' && /^[0-4]px$/.test(value)) return pair
        if (key === 'align-items' && ['start','center','end','stretch'].includes(value)) return pair
        if (key === 'color' && (color(value) || /^var\(--(?:ink|soft|accent)\)$/.test(value))) return pair
        if (/^border(?:-left|-top|-bottom|-right)?$/.test(key) && /^[1-4]px (solid|dashed|double) (#[a-f0-9]{6}|var\(--(?:line|accent)\))$/i.test(value)) return pair
        if (key === 'background' && (color(value) || /^linear-gradient\(\d{1,3}deg, *#[a-f0-9]{6}, *#[a-f0-9]{6}\)$/i.test(value))) return pair
        fail('styles/theme.css: ' + key)
      }).join(';')
      return ''
    })
    if (rest.trim()) fail('styles/theme.css')
    return result
  }

  function parse(text, node) {
    const stack = [], roots = []
    let pos = 0, count = 0
    const tag = /<(\/?)([a-z]+)((?:\s+[a-zA-Z-]+="[^"<>]*")*)\s*(\/?)>/gy
    const src = text.trim()
    while (pos < src.length) {
      tag.lastIndex = pos
      const match = tag.exec(src)
      if (!match || ++count > 320 || stack.length > 9) fail('template @' + pos)
      pos = tag.lastIndex
      while (pos < src.length && /\s/.test(src[pos])) pos++
      const [,close,kind,attrs,end] = match
      if (close) {
        if (end || attrs || stack.pop()?.kind !== kind) fail('/' + kind)
        continue
      }
      const args = Object.create(null)
      for (const [,key,value] of attrs.matchAll(/([a-zA-Z-]+)="([^"]*)"/g)) {
        if (key in args) fail(key)
        args[key] = value
      }
      const item = { kind, children: [], ...node(kind,args,!!end,stack.length) }
      const siblings = stack.at(-1)?.children || roots
      siblings.push(item)
      if (!end) stack.push(item)
    }
    if (stack.length || roots.length !== 1) fail('template root')
    return roots[0]
  }
  function photo(value) {
    if (typeof value !== 'string' || value.length > 262144 || !/^[A-Za-z0-9+/]+=*$/u.test(value))
      fail('cover.webp: 192 KiB')
    const bytes = atob(value)
    const u16 = pos => bytes.charCodeAt(pos) + bytes.charCodeAt(pos+1)*256
    const u32 = pos => u16(pos) + u16(pos+2)*65536
    if (bytes.length < 30 || bytes.slice(0,4) !== 'RIFF' || bytes.slice(8,15) !== 'WEBPVP8' ||
        u32(4) !== bytes.length-8 || (bytes[15]!=='X' && Math.ceil(u32(16)/2)*2 !== bytes.length-20)) fail('cover.webp: WebP')
    let width, height
    if (bytes[15] === ' ' && bytes.slice(23,26) === '\x9d\x01\x2a') {
      width = u16(26) & 16383
      height = u16(28) & 16383
    } else if (bytes[15] === 'L' && bytes.charCodeAt(20) === 47) {
      width = (u32(21) & 16383) + 1
      height = (u32(21) >>> 14 & 16383) + 1
    } else if(bytes[15]==='X' && bytes.length>=58 && u32(16)===10 && u32(20)===16 &&
              bytes.slice(30,34)==='ALPH' && u32(34)>0) {
      const frame=38+Math.ceil(u32(34)/2)*2
      if(frame+18>bytes.length || bytes.slice(frame,frame+4)!=='VP8 ' ||
        Math.ceil(u32(frame+4)/2)*2!==bytes.length-frame-8 || bytes.slice(frame+11,frame+14)!=='\x9d\x01\x2a')
        fail('WebP: alpha')
      width=u16(frame+14)&16383
      height=u16(frame+16)&16383
      if(width!==1+(u32(24)&0xffffff) || height!==1+(u32(26)>>>8)) fail('WebP: alpha')
    } else fail('cover.webp: static WebP')
    if (!width || !height || width>2560 || height>1600) fail('cover.webp: 2560 × 1600')
    return '<img class="ffArt" alt="" decoding="async" src="data:image/webp;base64,' + value + '">'
  }

  function drawing(source) {
    const root = parse(source, (kind, a, end, depth) => {
      if (!depth) {
        keys(a, ['viewBox'], 'svg')
        if (kind !== 'svg' || end || a.viewBox !== '0 0 960 360') fail('viewBox')
        return {}
      }
      const props = { path:['d'], circle:['cx','cy','r'], rect:['x','y','width','height','rx'] }
      if (!end || !Object.hasOwn(props, kind)) fail(kind)
      keys(a, [...props[kind], 'fill','stroke','stroke-width','opacity'], kind)
      for (const [k,v] of Object.entries(a)) {
        if (k === 'd' ? !/^[Mm][MmLlHhVvZzQqTtSsCcAa0-9, .-]+$/.test(v)
          : ['fill','stroke'].includes(k) ? !color(v) && !['currentColor','none'].includes(v)
          : !/^-?\d{1,4}(?:\.\d{1,3})?$/.test(v)) fail('svg: ' + k)
      }
      return { html:'<' + kind + Object.entries(a).map(([k,v]) => ' ' + k + '="' + v + '"').join('') + '/>' }
    })
    return '<svg class="ffArt" viewBox="0 0 960 360" preserveAspectRatio="xMaxYMid slice" aria-hidden="true">' +
      root.children.map(c => c.html).join('') + '</svg>'
  }
  function layout(source, page, styles, assets) {
    const registry = routes[page], used = new Set()
    let pictures = 0
    const tree = parse(source, (kind,a,end) => {
      keys(a, ['art','slot'].includes(kind) ? ['name','variant','class'] : kind === 'row' ? ['columns','class','collapse'] : ['class'], kind)
      if (a.class && !Object.hasOwn(styles, a.class)) fail(a.class)
      const style = a.class && styles[a.class] || ''
      if (kind === 'art') {
        if (++pictures > 4 || !end || !isKey(a.name) || !Object.hasOwn(assets,a.name) || !['wide','banner','square'].includes(a.variant || 'wide')) fail('art: ' + a.name)
        return { name:a.name, variant:a.variant || 'wide', style }
      }
      if (kind === 'slot') {
        const spec = registry[a.name]
        if (!end || !Object.hasOwn(registry,a.name) || used.has(a.name)) fail('slot: ' + a.name)
        used.add(a.name)
        const variant = a.variant || spec.variants[0]
        if (!spec.variants.includes(variant)) fail(a.name + ': ' + variant)
        return { name:a.name, variant, style }
      }
      if (end || !['stack','row','bar'].includes(kind)) fail(kind)
      if (kind === 'row' && !/^[1-9]( [1-9]){1,2}$/.test(a.columns)) fail('columns')
      if (a.collapse && !['360','480','560','640','760','960'].includes(a.collapse)) fail('collapse')
      return { style, columns:a.columns?.split(' '), collapse:a.collapse || '760' }
    })
    function check(item) {
      if (!['slot','art'].includes(item.kind) && (!item.children.length || item.columns && item.columns.length !== item.children.length))
        fail('columns: ' + page)
      item.children.forEach(check)
    }
    check(tree)
    for (const [key, spec] of Object.entries(registry)) if (spec.required && !used.has(key)) fail(key)
    return tree
  }
  // A short list of bounded controls is shared by native dialogs and the shell.
  function surface(spec) {
    if (spec === undefined) return null
    const choices = {
      texture:['flat','grid','linen','dots','lines','stars','glow'],
      type:['sans','book','mono'],
      edge:['plain','line','dashed','raised','inset'],
      density:['regular','compact','roomy']
    }
    keys(spec,[...Object.keys(choices),'radius','button'],'surface')
    for (const [k,v] of Object.entries(spec)) {
      if (Object.hasOwn(choices,k) ? !choices[k].includes(v) : !Number.isInteger(v) || v < 0 || v > 26)
        fail('surface.' + k)
    }
    return {texture:'flat',type:'sans',edge:'plain',density:'regular',radius:12,button:9,...spec}
  }
  const maxFiles = 48
  const screens = Object.keys(routes).filter(k=>!['header','launch','world-card','mod-card'].includes(k))
  const appFile = /^(?:index\.html|(?:base|theme)\.css|(?:theme|vendor)\.js)$/
  function application(files,m,catalog) {
    keys(m,['api','id','name','version','extends','colors','author','description','screens'],'theme.json')
    const {api:version,author,description='',screens:pages=['home'],...base}=m
    if (!files['index.html']?.trim() || !Array.isArray(pages) || !pages.includes('home') ||
        pages.some(k=>!screens.includes(k)) || new Set(pages).size!==pages.length ||
        typeof author!=='string'||!author.trim()||author.length>60||typeof description!=='string'||description.length>300)
      fail('API 4: index.html / screens / author')
    let artBytes=0
    for (const path of Object.keys(files)) {
      if(/^assets\/[a-z][a-z0-9-]{0,39}\.webp$/.test(path)) {
        photo(files[path])
        artBytes+=atob(files[path]).length
        if(artBytes>786432) fail('WebP: 768 KiB')
      } else if (!appFile.test(path) && !['theme.json','README.md','assets/cover.svg'].includes(path)) fail(path)
    }
    base.extends ??= 'morning'
    const {theme}=api.compile({...base,format:1},catalog)
    const art=files['assets/cover.webp'] ? photo(files['assets/cover.webp']) :
      files['assets/cover.svg'] ? drawing(files['assets/cover.svg']) : ''
    return {api:version,source:base,author,description,theme,files,art,screens:pages,values:{},
      controls:{},trees:{},skipped:[],navigation:'side',free:true}
  }
  function compile(files, catalog, saved = {}) {
    if (!object(files) || !files['theme.json']) fail('theme.json')
    if (Object.keys(files).length > maxFiles) fail('Max ' + maxFiles + ' files')
    const manifest = JSON.parse(files['theme.json'])
    const limit=manifest.api===4 ? 524288 : 65536
    let total=0
    for(const [key,value] of Object.entries(files)) {
      if(typeof value!=='string') fail(key)
      if(key!=='assets/cover.webp' && !(manifest.api===4 && key.endsWith('.webp'))) total+=new TextEncoder().encode(value).length
      if(total>limit) fail('Theme size: '+limit/1024+' KiB')
    }
    if(manifest.api===4) return application(files,manifest,catalog)
    if(Object.keys(files).some(k=>appFile.test(k))) fail('API 4 required')
    keys(manifest,['api','id','name','version','author','extends','colors','style','effect','navigation','flow','description','surface'],'theme.json')
    const { api:version, author, surface:look, description = '', effect = 'none', navigation = 'side', ...base } = manifest
    if (![1,2,3].includes(version)) fail('Theme API 1 / 2 / 3')
    if (typeof author !== 'string' || !author.trim() || author.length > 60 ||
        typeof description !== 'string' || description.length > 300 || !fields.navigation(navigation) ||
        !['none','scan','sparkles'].includes(effect)) fail('theme.json')
    const standard = api.compile({ ...base,format:1 }, catalog)
    const controls = JSON.parse(files['settings.json'] || '{}')
    const values = settings(controls,saved)
    const sheet = files['styles/theme.css'] || ''
    const styles = version === 3 ? html.css(sheet) : parseStyles(sheet)
    const trees = {}, skipped = []
    let parts = ''
    if (version === 3 && look && files['styles/controls.css']) {
      try { parts = html.controls(files['styles/controls.css']) }
      catch (e) { skipped.push(e.message) }
    }
    const assets = Object.create(null)
    for (const [path,text] of Object.entries(files)) {
      const name = /^assets\/([a-z][a-z0-9-]{0,39})\.svg$/.exec(path)?.[1]
      if (!name) continue
      try { assets[name] = drawing(text) }
      catch (e) { skipped.push(path + ': ' + e.message) }
    }
    if (version === 3 && files['assets/cover.webp'] !== undefined) {
      try { assets.cover = photo(files['assets/cover.webp']) }
      catch (e) { skipped.push(e.message) }
    }
    for (const page of Object.keys(routes)) {
      const text = files[(['chooser','detail','review','editor'].includes(page) ? 'dialogs/' : 'pages/') + page + '.html']
      if (text === undefined) continue
      try {
        trees[page] = version === 3 && !/^\s*<(stack|row|slot|bar)\b/.test(text)
          ? html.parse(text,page,routes[page],assets,styles) : layout(text,page,version === 3 ? {} : styles,assets)
      }
      catch (e) { skipped.push(page + ': ' + e.message) }
    }
    if (!Object.keys(trees).length) fail(skipped.join(' / ') || 'pages/*.html')
    const art = assets.cover || ''
    const theme = standard.theme
    if (values.accent) theme.colors.accent = values.accent
    theme.flow = api.flow(theme.flow,values)
    return { source:base, assets, api:version, surface:surface(look), parts, theme, files, controls, values, trees, skipped, art, author, description,
      effect:values.motion === false ? 'none' : effect, navigation:values.navigation || navigation, free:true }
  }
  return { compile, routes, maxFiles, screens }
})()
if (typeof module !== 'undefined') module.exports = FreeTheme
