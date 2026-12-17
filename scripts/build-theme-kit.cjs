// Offline SDK: bundle the real front end against a synthetic read model, without the native bridge.
const fs = require('node:fs')
const path = require('node:path')
const root = path.resolve(__dirname, '..')
const read = file => fs.readFileSync(path.join(root, file), 'utf8')
const out = process.argv[2] || path.join(root, 'artifacts', 'theme-kit')
const catalog = JSON.parse(read('catalog/appearance.json'))
const sample = JSON.parse(read('theme-kit/example/theme.json'))
const api = require('../frontend/composition.js')
api.compile(sample, catalog)
const images = {}
function asset(name) {
  if (!Object.hasOwn(images, name)) {
    const file = name.startsWith('art/') ? 'docs/design/' + name.slice(4) : 'frontend/' + name
    const mime = name.endsWith('.svg') ? 'svg+xml' : 'webp'
    images[name] = 'data:image/' + mime + ';base64,' + fs.readFileSync(path.join(root, file)).toString('base64')
  }
  return images[name]
}
for (const name of ['book', 'case', 'pack']) asset('scenes/' + name + '.svg')
const css = ['app', 'themes', 'layout', 'flow'].map(f => read('frontend/' + f + '.css')).join('\n')
  .replace(/url\(['"]?([^'")]+)['"]?\)/g, (_, name) => 'url("' + asset(name) + '")')
const json = value => JSON.stringify(value).replaceAll('<', '\\u003c')
const scripts = ['translations', 'i18n', 'base', 'composition', 'themes', 'layout', 'shell',
  'components/environment', 'components/home'].map(f => read('frontend/' + f + '.js')).join('\n;\n')
const preview = `<!doctype html><meta charset="utf-8">
<meta http-equiv="Content-Security-Policy" content="default-src 'none'; style-src 'unsafe-inline'; script-src 'unsafe-inline'; img-src data:">
<style>${css}</style><aside id="sidebar"></aside><main id="main"></main>
<dialog id="dialog"></dialog><dialog id="working"></dialog><div id="toast"></div>
<script>const images = ${json(images)}, catalog = ${json(catalog)};</script>
<script>${scripts}</script><script>${read('theme-kit/preview.js')}</script>`
const html = read('theme-kit/studio.html')
  .replace('/* styles */', () => read('theme-kit/studio.css'))
  .replace('/* scripts */', () => [read('frontend/composition.js'),
    `const catalog = ${json(catalog)}, sample = ${json(sample)}, preview = ${json(preview)}`,
    read('theme-kit/studio.js')].join('\n;\n'))
fs.mkdirSync(out, { recursive: true })
fs.writeFileSync(path.join(out, 'RF4-Theme-Studio.html'), html)
const record = (properties, required = []) => ({ type: 'object', additionalProperties: false, properties, required })
function slotSchema(registry) {
  const components = Object.entries(registry)
  const slots = components.map(([key, spec]) => record({
    component: { const: key, description: spec.name },
    span: { type: 'integer', minimum: spec.min, maximum: 12 },
    variant: { enum: spec.variants },
  }, ['component', 'span']))
  return { type: 'array', items: { oneOf: slots }, maxItems: slots.length,
        allOf: components.map(([key, spec]) => ({ contains: { properties: { component: { const: key } } },
          minContains: spec.required ? 1 : 0, maxContains: 1 })) }
}
const schema = record({
  format: { const: 1 },
  id: { type: 'string', pattern: '^[a-z][a-z0-9-]{0,47}$' },
  name: { type: 'string', minLength: 1, maxLength: 48, pattern: '\\S' },
  version: { type: 'string', pattern: '^[0-9]{1,6}[.][0-9]{1,6}[.][0-9]{1,6}$' },
  extends: { enum: catalog.themes.map(t => t.id) },
  style: { enum: api.styles },
  scene: { enum: api.scenes(catalog) },
  colors: record(Object.fromEntries(api.colors.map(key => [key, { type: 'string', pattern: '^#[0-9a-fA-F]{6}$' }]))),
  flow: record(Object.fromEntries(Object.entries(api.flowOptions).map(([key, values]) => [key, { enum: values }]))),
  pages: record(Object.fromEntries(Object.entries(api.pages).map(([page, specs]) => [page, slotSchema(specs)]))),
  layout: record({
    navigation: { enum: ['top', 'side'] },
    home: slotSchema(api.slots),
  }, ['navigation', 'home']),
}, ['format', 'id', 'name', 'version', 'extends'])
schema.$schema = 'https://json-schema.org/draft/2020-12/schema'
schema.if = { properties: { extends: { enum: catalog.themes.filter(t => t.mode === 'dark').map(t => t.id) } } }
schema.then = { not: { required: ['scene'] } }
fs.writeFileSync(path.join(out, 'theme.schema.json'), JSON.stringify(schema, null, 2) + '\n')
fs.copyFileSync(path.join(root, 'theme-kit/example/theme.json'), path.join(out, 'theme.json'))
fs.writeFileSync(path.join(out, 'README.md'),read('theme-kit/README.md').replace('../docs/free-themes.md','free-themes.md'))
const checker = `${read('frontend/composition.js')}
const fs = require('node:fs')
try {
  const file = process.argv[2] || 'theme.json'
  if (fs.statSync(file).size > 65536) throw Error('最大 64 KiB')
  const design = JSON.parse(fs.readFileSync(file, 'utf8').replace(/^\\uFEFF/, ''))
  HubComposition.compile(design, ${json(catalog)})
  console.log('OK', design.id, design.version)
} catch (e) {
  console.error(e.message)
  process.exitCode = 1
}
`
fs.writeFileSync(path.join(out, 'validate.cjs'), checker)
fs.copyFileSync(path.join(root, 'LICENSE'), path.join(out, 'LICENSE'))
const checkFree = require('../theme-kit/check-free.cjs')
checkFree(path.join(root,'theme-kit/starter'))
fs.cpSync(path.join(root,'theme-kit/starter'), path.join(out,'starter'),{recursive:true})
const supplied = ["neon-tide","lantern-festival","lake-express","mist-scroll","summer-cove","pixel-pier","wild-north","moonwake","clear-sail","contour"]
for (const key of supplied) {
  const dir = path.join(root,'themes',key)
  const design = checkFree(dir)
  for (const name of Object.keys(design.files)) {
    const file = path.join(out,'themes',key,name)
    fs.mkdirSync(path.dirname(file), { recursive:true })
    fs.writeFileSync(file,design.files[name], name.endsWith('.webp')?'base64':'utf8')
  }
}
for (const name of ['frontend/composition.js','frontend/html-theme.js','frontend/freedom.js','catalog/appearance.json',
    'theme-kit/check-free.cjs','theme-kit/pack.ps1','docs/free-themes.md']) {
  const file = path.join(out,name.replace(/^(theme-kit|docs)\//,''))
  fs.mkdirSync(path.dirname(file), { recursive:true })
  fs.copyFileSync(path.join(root,name),file)
}
// Standalone preview: reuse the actual renderer, omit both the bridge and the application bootstrap.
const sandbox = read('frontend/index.html')
  .replace(/<script src="bridge.js" defer><\/script>/, '')
  .replace('src="start.js"', 'src="sample-data.js"')
  .replace("frame-src https://rf4-theme.invalid","frame-src 'self' about:")
  .replace("script-src 'self'","script-src 'self' 'unsafe-inline'")
  .replace('<head>', '<head><base href="frontend/">')
  .replace('base-uri \'none\'; ', '')
  .replace('<body>', '<body><div id="previewTools"></div>')
for (const [,name] of sandbox.matchAll(/(?:src|href)="([^"]+\.(?:css|js))"/g)) {
  if (name === 'sample-data.js') continue
  const output = path.join(out,'frontend',name)
  fs.mkdirSync(path.dirname(output),{recursive:true})
  if (name.endsWith('.css')) {
    const style = read('frontend/' + name).replace(/url\(['"]?([^'")]+)['"]?\)/g, (_, file) =>
      'url("' + asset(file) + '")')
    fs.writeFileSync(output,style)
  } else fs.copyFileSync(path.join(root,'frontend',name),output)
}
for (const [source,folder] of [['frontend/scenes','scenes'],['docs/design','art']]) {
  fs.mkdirSync(path.join(out,'frontend',folder),{recursive:true})
  for (const file of fs.readdirSync(path.join(root,source)).filter(f => /\.svg$/.test(f)))
    fs.copyFileSync(path.join(root,source,file),path.join(out,'frontend',folder,file))
}
for (const file of ['lake0.webp','lake1.webp','lake2.webp'])
  fs.copyFileSync(path.join(root,'frontend',file),path.join(out,'frontend',file))
const examples = supplied.map(id => checkFree(path.join(root,'themes',id)).files)
const fixture = 'const RF4_OFFLINE_GUEST='+json(read('frontend/guest.js'))+';\nconst examples=' + json(examples) + ', catalog=' + json(catalog) + ';\n' +
  read('theme-kit/sample-data.js') + '\n'
fs.writeFileSync(path.join(out,'frontend/sample-data.js'), fixture + read('theme-kit/author-preview.js'))
fs.writeFileSync(path.join(out,'RF4-Free-Preview.html'),
  sandbox.replace('</head>', () => '<style>' + read('theme-kit/author-preview.css') + '</style></head>'))
// Offline single-file tour. No bridge, game, user preferences or external requests.
const shortcuts = Object.fromEntries(['book','case','pack'].map(key=>[key,asset('scenes/'+key+'.svg')]))
const inline = ['const shortcutArt = key => ('+json(shortcuts)+')[key]']
const tour = sandbox.replace('<base href="frontend/">','')
  .replace("script-src 'self' 'unsafe-inline'", "script-src 'unsafe-inline'")
  .replace(/<link rel="stylesheet" href="([^"]+)" \/>/g, (_,file) =>
    '<style>' + fs.readFileSync(path.join(out, 'frontend', file), 'utf8') + '</style>')
  .replace(/<script src="([^"]+)" defer><\/script>/g, (_,file)=>{
    if(file === 'sample-data.js') {
      inline.push(fixture, read('frontend/start.js').split('async function openLibrary')[0], read('theme-kit/showcase.js'))
    } else inline.push(read('frontend/'+file))
    return ''
  })
  .replace('</body>',()=>inline.map(s=>'<script>'+s.replace(/<\/script/gi,'<\\/script')+'</script>').join('\n')+'</body>')
fs.writeFileSync(path.join(out,'RF4-Theme-Showcase.html'),
  read('theme-kit/showcase.html').replace('/* app */',()=>json(tour)))
const authorHtml = read('theme-kit/html-example/home.html')
fs.mkdirSync(path.join(out,'html-example'),{recursive:true})
fs.writeFileSync(path.join(out,'html-example/home.html'),authorHtml)
fs.writeFileSync(path.join(out,'RF4-HTML-Lab.html'),`<!doctype html>
<meta charset="utf-8"><title>RF4 Hub · HTML Lab</title>
<style>
body{margin:0;height:100vh;display:flex;flex-direction:column;font:14px system-ui;color:#163f40}
header{display:flex;align-items:center;gap:14px;flex-wrap:wrap;padding:12px 24px}
iframe{flex:1;border:0;width:100%}
button,label{border:1px solid #c8d7d4;background:white;font:inherit;color:inherit;cursor:pointer;padding:6px 14px;border-radius:8px}
output{margin-left:auto}
</style>
<header><b>RF4 Hub　/　HTML 实验室</b><label>打开 HTML<input hidden type="file" accept=".html"></label>
<button id="reset">恢复示例</button>仅模拟操作<output></output></header>
<iframe sandbox="allow-same-origin" title="首页预览"></iframe>
<script>const sample=${json(authorHtml)},illustration=${json(asset('scenes/cabin.svg'))};
${read('theme-kit/html-lab.js')}</script>`)
console.log('Built', out)
