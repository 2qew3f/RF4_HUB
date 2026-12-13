const fs = require('node:fs')
const path = require('node:path')
const root = fs.existsSync(path.join(__dirname,'frontend/freedom.js')) ? __dirname : path.dirname(__dirname)
const api = require(path.join(root,'frontend/freedom.js'))
const catalog = require(path.join(root,'catalog/appearance.json'))

function check(dir) {
  const files = {}
  const allowed = new Set(['theme.json','index.html','theme.js','theme.css','vendor.js','base.css','README.md','settings.json','assets/cover.svg','assets/cover.webp','styles/theme.css','styles/controls.css',
    ...Object.keys(api.routes).map(page => (['chooser','detail','review','editor'].includes(page) ? 'dialogs/' : 'pages/') + page + '.html')])
  let total = 0
  function visit(prefix) {
    for (const entry of fs.readdirSync(path.join(dir,prefix),{withFileTypes:true})) {
      const key = prefix + entry.name
      if (entry.isDirectory() && ['pages','dialogs','styles','assets'].includes(key)) visit(key + '/')
      else {
        if (!entry.isFile() || (!allowed.has(key) && !/^assets\/[a-z][a-z0-9-]{0,39}\.(?:svg|webp)$/.test(key))) throw Error(key)
        const p = path.join(dir,key)
        if (key.endsWith('.webp')) {
          if (fs.statSync(p).size > 196608) throw Error('192 KiB')
          files[key] = fs.readFileSync(p,'base64')
          continue
        }
        total += fs.statSync(p).size
        if (total > 524288) throw Error('512 KiB')
        files[key] = new TextDecoder('utf-8',{fatal:true}).decode(fs.readFileSync(p))
      }
    }
  }
  visit('')
  const reference = path.join(__dirname,'reference')
  if(path.dirname(path.resolve(dir)) === path.join(root,'themes') && fs.existsSync(reference)) {
    for(const key of ['base.css','vendor.js']) files[key] ??= fs.readFileSync(path.join(reference,key),'utf8')
  }
  const d = api.compile(files,catalog)
  if (d.skipped.length) throw Error(d.skipped.join('\n'))
  return d
}
module.exports = check
if (require.main === module) {
  try { console.log(JSON.stringify(Object.keys(check(process.argv[2]).files))) }
  catch(e) { console.error(e.message); process.exitCode = 1 }
}
