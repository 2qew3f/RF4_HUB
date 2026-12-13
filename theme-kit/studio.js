'use strict'
const get = id => document.getElementById(id)
const frame = document.querySelector('iframe'), dialog = document.querySelector('dialog')
const editor = document.querySelector('textarea')
const api = HubComposition, undo = []
const labels = {
  default: '简洁', paper: '暖纸', pill: '胶囊', rounded: '圆润', auto: '自动', list: '列表',
  landscape: '湖景', compact: '紧凑', standard: '标准',
}
let design = structuredClone(sample), ready = false
function options(values, selected, label = key => labels[key] || key) {
  return values.map(key => `<option value="${key}" ${key === selected ? 'selected' : ''}>${label(key)}</option>`).join('')
}
function status(text, bad = false) {
  get('status').textContent = text
  get('status').classList.toggle('bad', bad)
}
function fit() {
  const w = Number(get('width').value), stage = get('stage')
  const scale = Math.min(1, stage.clientWidth / w, stage.clientHeight / 660)
  const h = Math.min(1040, Math.floor(stage.clientHeight / scale))
  Object.assign(frame.style, { width: w + 'px', height: h + 'px', transform: 'scale(' + scale + ')' })
  Object.assign(get('frame').style, { width: w * scale + 'px', height: h * scale + 'px' })
}
function render() {
  if (ready) frame.contentWindow.postMessage({ design, state: get('state').value, lang: get('lang').value }, '*')
}
function form() {
  const { theme, layout } = api.compile(design, catalog)
  const page = layout || catalog.layouts[0]
  get('undo').disabled = !undo.length
  get('title').value = design.name
  get('slug').value = design.id
  get('ver').value = design.version
  get('mode').textContent = layout ? '仅导出外观，沿用玩家布局' : '添加自定义布局'
  get('nav').hidden = get('slots').hidden = get('extra').hidden = !layout
  get('tip').textContent = layout ? '拖动调整顺序。每行 12 列，放不下就换行。' : '仅包含外观。预览采用默认侧栏布局。'
  get('base').innerHTML = options(catalog.themes.map(t => t.id), theme.id, id => catalog.themes.find(t => t.id === id).name)
  get('style').innerHTML = options(api.styles, theme.style)
  get('scene').disabled = theme.mode === 'dark'
  get('scene').innerHTML = theme.mode === 'dark' ? '<option>环境封面</option>' :
    options(api.scenes(catalog), theme.landscape, id => catalog.themes.find(t => t.landscape === id).name)
  get('accent').value = theme.colors.accent
  get('nav').value = page.navigation
  get('slots').innerHTML = page.home.map(({ component, span, variant }, i) => {
    const spec = api.slots[component]
    const widths = Array.from({ length: 13 - spec.min }, (_, j) => j + spec.min)
    return `<div class="slot" draggable="true" data-index="${i}">
      <div><span class="grip">⠿</span><strong>${spec.name}</strong>
      <button data-dir="-1" aria-label="上移${spec.name}" ${i ? '' : 'disabled'}>↑</button>
      <button data-dir="1" aria-label="下移${spec.name}" ${i < page.home.length - 1 ? '' : 'disabled'}>↓</button>
      ${spec.required ? '' : '<button data-dir="0" aria-label="隐藏' + spec.name + '">×</button>'}</div>
      <div><select aria-label="${spec.name}宽度" data-field="span">${options(widths, span, n => n + ' / 12 列')}</select>
      <select aria-label="${spec.name}样式" data-field="variant">${options(spec.variants, variant)}</select></div>
    </div>`
  }).join('')
  get('extra').innerHTML = Object.entries(api.slots)
    .filter(([id]) => !page.home.some(s => s.component === id))
    .map(([id, spec]) => `<button data-add="${id}">＋ ${spec.name}</button>`).join('')
  render()
}
function update(mutate, layout = false) {
  const next = structuredClone(design)
  if (layout && !next.layout) {
    const { navigation, home } = catalog.layouts[0]
    next.layout = { navigation, home: structuredClone(home) }
  }
  mutate(next)
  try { commit(next) } catch (e) { form(); status(e.message, true) }
}
function commit(next) {
  api.compile(next, catalog)
  undo.push(design)
  if (undo.length > 50) undo.shift()
  design = next
  form()
}
get('undo').onclick = () => { design = undo.pop(); form() }
get('base').onchange = e => update(d => {
  d.extends = e.target.value
  delete d.colors
  delete d.scene
  delete d.style
})
get('slug').onchange = e => update(d => { d.id = e.target.value.trim() })
get('ver').onchange = e => update(d => { d.version = e.target.value.trim() })
get('mode').onclick = () => update(d => { if (design.layout) delete d.layout }, true)
get('title').onchange = e => update(d => { d.name = e.target.value.trim() })
get('accent').onchange = e => update(d => { d.colors = { ...d.colors, accent: e.target.value } })
for (const key of ['scene', 'style']) get(key).onchange = e => update(d => { d[key] = e.target.value })
get('nav').onchange = e => update(d => { d.layout.navigation = e.target.value }, true)
get('state').onchange = get('lang').onchange = render
get('width').onchange = fit
const slotList = get('slots')
function move(from, to) {
  if (from === to) return
  update(d => {
    const items = d.layout.home
    const [item] = items.splice(from, 1)
    if (to !== null) items.splice(to, 0, item)
  }, true)
}
slotList.onclick = e => {
  const btn = e.target.closest('[data-dir]')
  if (!btn) return
  const i = Number(btn.closest('.slot').dataset.index), delta = Number(btn.dataset.dir)
  move(i, delta ? i + delta : null)
}
slotList.onchange = e => {
  const i = Number(e.target.closest('.slot').dataset.index), field = e.target.dataset.field
  update(d => { d.layout.home[i][field] = field === 'span' ? Number(e.target.value) : e.target.value }, true)
}
get('extra').onclick = e => {
  const component = e.target.dataset.add
  if (component) update(d => d.layout.home.push({ component, span: 12 }), true)
}
let drag = null
slotList.ondragstart = e => {
  drag = Number(e.target.closest('.slot').dataset.index)
  e.dataTransfer.setData('text/plain', String(drag))
  e.dataTransfer.effectAllowed = 'move'
}
function clearHighlight() {
  slotList.querySelector('.over')?.classList.remove('over')
}
slotList.ondragover = e => {
  if (drag === null) return
  e.preventDefault()
  clearHighlight()
  e.target.closest('.slot')?.classList.add('over')
}
slotList.ondragend = () => { clearHighlight(); drag = null }
slotList.ondrop = e => {
  e.preventDefault()
  const dest = e.target.closest('.slot')
  if (dest && drag !== null) move(drag, Number(dest.dataset.index))
  slotList.ondragend()
}
function show(text) {
  editor.value = text
  get('error').textContent = ''
  dialog.showModal()
}
get('source').onclick = () => show(JSON.stringify(design, null, 2))
get('cancel').onclick = () => dialog.close()
get('apply').onclick = () => {
  try {
    commit(JSON.parse(editor.value))
    dialog.close()
  } catch (e) { get('error').textContent = e.message }
}
get('open').onclick = () => get('file').click()
get('file').onchange = async e => {
  const file = e.target.files[0]
  if (!file) return
  e.target.value = ''
  if (file.size > 65536) return status('主题文件不能超过 64 KiB', true)
  try { show(await file.text()) } catch (err) { status(err.message, true) }
}
get('save').onclick = () => {
  const link = document.createElement('a')
  link.href = URL.createObjectURL(new Blob([JSON.stringify(design, null, 2) + '\n'], { type: 'application/json' }))
  link.download = 'theme.json'
  link.click()
  setTimeout(() => URL.revokeObjectURL(link.href), 1000)
}
window.addEventListener('message', e => {
  if (e.source !== frame.contentWindow) return
  if (e.data.status === 'ready') { ready = true; render() }
  if (e.data.status === 'rendered') status('✓ 预览就绪 · ' + design.name)
  if (e.data.status === 'error') status(e.data.detail, true)
})
form()
new ResizeObserver(fit).observe(get('stage'))
frame.srcdoc = preview
