'use strict'

const daylight = labels([
  ['morning', '湖畔晨光', '清透青绿'],
  ['cabin', '暖纸山居', '温暖米杏'],
  ['bay', '晴空蓝湾', '明亮海蓝'],
  ['blossom', '花汀春晓', '樱粉雾紫'],
])
const nightfall = labels([
  ['lake', '深湖蓝'],
  ['pine', '松林绿'],
  ['dusk', '暮色紫'],
])
const palettes = [...daylight, ...nightfall]
const coverNames = () => labels(['晨曦', '冰湖', '春雾', ...daylight.map(t => t[1])])
const palette = () => palettes.find(([key]) => db.preferences.theme === key) || daylight[0]

function applyAppearance() {
  const p = db.preferences
  const [key, name] = palette()
  document.body.className = [
    key,
    daylight.includes(palette()) ? 'light' : '',
    p.reducedMotion ? 'reduced' : '',
    p.compact ? 'compact' : '',
  ].join(' ')
  if ($('paletteName')) $('paletteName').textContent = name
  main
    .querySelectorAll('[data-action="palette"]')
    .forEach(el => el.setAttribute('aria-pressed', el.dataset.value === key))
  main
    .querySelectorAll('[data-action="preference"]')
    .forEach(el => el.setAttribute('aria-checked', !!p[el.dataset.value]))
}

function colorButton([key, name], css, content = '') {
  return `<button type="button" data-action="palette" data-value="${key}" class="${css} sw-${key}"
    title="${name}" aria-label="${name}" aria-pressed="${key === palette()[0]}">${content}</button>`
}
function paletteBar() {
  return (
    '<div class="paletteBar" role="group" aria-label="' +
    tr('快速换色') +
    '">' +
    ('<button data-action="nav" data-value="prefs" class="paletteName" aria-label="' +
      tr('主题与外观') +
      '" title="' +
      tr('主题与外观') +
      '">') +
    icon('palette') +
    '<span id="paletteName">' +
    palette()[1] +
    '</span></button>' +
    daylight.map(t => colorButton(t, 'dot')).join('') +
    '</div>'
  )
}

// Preview immediately; keep the bridge single-flight and roll back a failed save.
let savingPreferences = null
async function savePreference(key, value) {
  if (job || db.preferences[key] === value) return
  const before = db.preferences
  db.preferences = { ...before, [key]: value }
  applyAppearance()
  try {
    savingPreferences = post('settings', { prefs: db.preferences })
    await savingPreferences
  } catch (err) {
    db.preferences = before
    applyAppearance()
    if (key === 'keepBackups' && $('keep')) $('keep').value = String(before.keepBackups || 10)
    errorBox(err)
  } finally {
    savingPreferences = null
  }
}
actions.palette = key => savePreference('theme', key)
actions.preference = key => savePreference(key, !db.preferences[key])
actions.prefsTab = key => go('prefs', ui.id, key)
document.addEventListener('change', async e => {
  if (ui.page !== 'prefs' || e.target.id !== 'keep' || !main.contains(e.target)) return
  const limit = Number(e.target.value)
  while (savingPreferences) await savingPreferences.catch(() => {})
  await savePreference('keepBackups', limit)
})

function appearancePage() {
  const cards = daylight
    .map((t, i) =>
      colorButton(
        t,
        'themeCard',
        `<span class="themeArt lake${i + 3}"><span class="selectedMark">${icon('check')}</span></span>
    <span class="themeCaption"><span><strong>${t[1]}</strong><small>${t[2]}</small></span>
    <span class="chips"><i></i><i></i><i></i></span></span>`
      )
    )
    .join('')
  const switches = [
    ['compact', 'layout', tr('紧凑侧栏'), tr('仅显示图标，为内容留出更多空间')],
    ['reducedMotion', 'spark', tr('减少动效'), tr('关闭切换和悬停动画')],
    ['advanced', 'code', tr('显示技术信息'), tr('在 MOD 详情中显示标识和版本信息')],
  ]
    .map(
      ([key, ic, title, desc]) =>
        `<button class="switchRow" role="switch" data-action="preference" data-value="${key}"
       aria-checked="${!!db.preferences[key]}"><span class="glyph">${icon(ic)}</span>
       <span><strong>${title}</strong><small>${desc}</small></span><i></i></button>`
    )
    .join('')
  return (
    '<section class="group themeBox"><div class="row"><h2>' +
    tr('界面主题') +
    '</h2><small>' +
    tr('点击切换，自动保存') +
    '</small></div>' +
    '<div class="themeGrid">' +
    cards +
    ('</div><div class="nightRow"><small>' + tr('经典深色') + '</small>') +
    nightfall.map(t => colorButton(t, 'nightChoice', '<i></i>' + t[1])).join('') +
    ('</div></section><section class="group themeBox"><h2>' + tr('显示偏好') + '</h2>') +
    switches +
    '</section>'
  )
}

pages.prefs = () => {
  const pane = ['storage', 'help'].includes(ui.tab) ? ui.tab : 'appearance'
  const menu = [
    ['appearance', 'palette', tr('主题与外观')],
    ['storage', 'disk', tr('存储与备份')],
    ['help', 'info', tr('帮助与关于')],
  ]
  const nav =
    '<div class="prefsNav">' +
    menu
      .map(([key, ic, label]) => button(label, 'prefsTab', key, key === pane ? 'active' : 'plain', ic))
      .join('') +
    '</div>'
  if (pane === 'appearance') return nav + appearancePage()
  if (pane === 'storage')
    return (
      nav +
      bar(tr('资料位置')) +
      locationPanel() +
      bar(tr('备份提醒')) +
      group(backupPreference() + button(tr('查看存储空间'), 'lib', 'space', '', 'disk'))
    )
  return (
    nav +
    bar(tr('社区项目'), plain(tr('使用帮助'), 'welcome', '', 'info')) +
    panel(
      'RF4 Hub　·　v' + esc(model.version),
      tr('仅用于本地单机和离线环境。游戏客户端由玩家自行提供。'),
      link(tr('模拟器'), 'ss') + link('OFCL', 'ofcl') + link('OFCM', 'ofcm'),
      'boat'
    ) +
    note(
      tr(
        '登录与服务监督由 OFCL 负责。登录时 OFCL 可能请求配置本机证书和 Hosts。切换环境前，请先在游戏内保存并退出，再点击「关闭环境」。'
      )
    )
  )
}
