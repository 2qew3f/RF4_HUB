const assert = require('node:assert/strict')
const path = require('node:path')
const catalog = require('../catalog/appearance.json')
const api = require('../frontend/freedom.js')
const check = require('../theme-kit/check-free.cjs')
const ids = require('node:fs').readdirSync(path.join(__dirname,'../themes'),{withFileTypes:true}).filter(f => f.isDirectory())
assert.equal(ids.length,10)
for (const {name:id} of ids) {
  const { files } = check(path.join(__dirname,'../themes',id))
  const compile = overrides => api.compile({ ...files, ...overrides }, catalog)
  const metadata = JSON.parse(files['theme.json'])
  const other = compile({ 'theme.json':JSON.stringify({ ...metadata,id:'third-party',author:'Other' }) })
  assert.equal(other.source.id,'third-party')
  assert.equal(other.api,4)
  assert.deepEqual(other.screens.slice().sort(),api.screens.slice().sort())
  assert.ok(files['assets/atlas.webp'])
  assert.ok(other.art)
  new Function(files['vendor.js']+'\n'+files['theme.js'])
  // Design is unrestricted, even an inline script. Compilation must not execute it.
  const subset=compile({
    'theme.json':JSON.stringify({...metadata,screens:['home']}),
    'index.html':'<div class="free">App</div><script>throw Error("not the host")</script>',
    'theme.css':'body{position:relative} .free{transform:rotate(93deg)}'
  })
  assert.deepEqual(subset.screens,['home'])
  for(const screens of [[],['home','home'],['home','constructor'],['home','launch'],['mods'],false])
    assert.throws(()=>compile({'theme.json':JSON.stringify({...metadata,screens})}))
  for (const invalid of [{'index.html':'  '},{'assets/atlas.webp':'bad'},{'../outside':'a'},
      {'styles/theme.css':'a{}'}, {'settings.json':'{}'},{'program.exe':'foo'}, {'theme.js':'a'.repeat(524288)}])
    assert.throws(()=>compile(invalid))
  assert.throws(()=>compile({'theme.json':JSON.stringify({...metadata,api:3})}))
}
assert.deepEqual(check(path.join(__dirname,'../theme-kit/starter')).screens,['home'])

// Legacy pages still use a deliberately constrained parser; a bad page must
// neither become an application nor break the other templates in its bundle.
{
  const metadata={id:'retro',api:3,name:'Retro',version:'1.0.0',author:'QA',extends:'morning',surface:{}}
  const files={
    'theme.json':JSON.stringify(metadata),
    'assets/cover.svg':'<svg viewBox="0 0 960 360"><path d="M0 0 L1 1"/></svg>',
    'styles/controls.css':'primary{border-radius:9px}'
  }
  for (const [key,slots] of Object.entries(api.routes)) {
    const dir=['editor','review','chooser','detail'].includes(key)?'dialogs':'pages'
    files[dir+'/'+key+'.html']=Object.keys(slots).map(k=>'<div data-slot="'+k+'"></div>').join('')
  }
  files['pages/launch.html']+='<img data-art="cover" alt="">'
  const compile=overrides=>api.compile({...files,...overrides},catalog)
  const other=compile()
  assert.deepEqual(other.skipped,[])
  assert.equal(Object.keys(other.trees).length,Object.keys(api.routes).length)
  for (const unsafe of ['<button data-action="delete">X</button>','<script>alert(1)</script>',
      '<div onclick="doSomething()"></div>', '<button data-action="select">X</button>',
      '<style>:host{display:none}</style>', '<style>@import "evil";</style>']) {
    const d = compile({ 'pages/home.html':files['pages/home.html'] + unsafe })
    assert.ok(!d.trees.home && d.trees.mods && d.skipped.length === 1)
  }
  for (const template of ['<script/>','<stack onclick="post()"/>','<slot name="home.storage"/>',
      '<stack><slot name="home.shortcuts"/><slot name="home.shortcuts"/></stack>']) {
    const result = compile({ 'pages/home.html':template })
    assert.equal(result.skipped.length,1)
    assert.ok(result.trees.mods && !result.trees.home)
  }
  assert.throws(() => compile({ 'styles/theme.css':'.card { background:url(remote); }' }))
  assert.throws(() => compile({ 'styles/theme.css':'.card { behavior:invalid; }' }))
  assert.ok(compile({ 'styles/theme.css':'.picker {overscroll-behavior:contain}' }).trees.home)
  const unsafeArt = compile({ 'assets/cover.webp':'broken', 'assets/cover.svg':'<svg viewBox="0 0 960 360"><path onclick="foo"/></svg>' })
  assert.ok(!unsafeArt.art && !unsafeArt.trees.launch && unsafeArt.trees.home)
  assert.match(other.parts, /body\.freeTheme\.authored/)
  for (const paint of ['body{color:red}', 'primary{position:absolute}', 'shortcut{transform:rotate(90deg)}',
      'primary{transform:translateX(9px) translateX(9px)}','ornament{background:url(other)}']) {
    const result = compile({'styles/controls.css':paint})
    assert.ok(!result.parts && result.skipped.length === 1 && result.trees.launch)
  }
  for (const markup of ['<div data-row="play"></div>', '<section data-each="worlds"><div data-row="delete"></div></section>',
      '<section data-each="worlds"><div data-row="play"></div><div data-row="play"></div></section>']) {
    const result = compile({'pages/home.html':'<div data-slot="home.currentEnvironment"></div><div data-slot="home.shortcuts"></div>'+markup})
    assert.ok(!result.trees.home && result.trees.world)
  }
  for (const surface of [{button:-1},{edge:'url(evil)'},{radius:500},{unsafe:'script'}])
    assert.throws(() => compile({ 'theme.json':JSON.stringify({ ...metadata,surface }) }))
  assert.throws(() => compile({ 'theme.json':JSON.stringify({ ...metadata,api:999 }) }))
  assert.throws(() => compile({ 'settings.json':'{"motion":{"default":"on"}}' }))
  assert.throws(() => compile({ 'theme.json':JSON.stringify({ ...metadata,api:4 }) }))
  const bad = compile({ 'pages/launch.html':'<slot name="launch.status"/>' })
  assert.ok(!bad.trees.launch && bad.trees.home)
  for (const version of [1,2]) {
    const legacy = api.compile({'theme.json':JSON.stringify({...metadata,api:version}),
      'pages/home.html':'<stack><slot name="home.currentEnvironment"/><slot name="home.shortcuts"/></stack>'},catalog)
    assert.equal(legacy.trees.home.kind,'stack')
  }
}
console.log('Free themes: ten standalone applications, starter, invalid packages and legacy page fallback passed.')
