'use strict'
const ui = {
  page: 'home',
  id: '',
  tab: 'overview',
  filter: 'all',
  mods: 'community',
  search: '',
  side: 'all',
  lib: 'base',
  pick: null,
  quick: null,
}
let model,
  db,
  live,
  job,
  seq = 0,
  retry,
  draft,
  chosenBackup,
  lastFocus,
  messageTimer
const $ = id => document.getElementById(id)
const dlg = $('dialog'),
  wait = $('working'),
  main = $('main')
const actions = {},
  pending = new Map(),
  pages = {}
const esc = value =>
  String(value ?? '').replace(
    /[&<>"']/g,
    c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' })[c]
  )
const pkg = id => db.packages.find(p => p.id === id) || plannedPack(id),
  base = id => db.bases.find(b => b.id === id)
const world = (id = ui.id) => db.worlds.find(w => w.id === id)
const active = () =>
  db.worlds
    .filter(x => !x.archived)
    .sort(
      (a, b) =>
        Number(b.pinned) - Number(a.pinned) || (b.lastRun || b.created).localeCompare(a.lastRun || a.created)
    )
const standalone = b => b?.channel === 'standalone-win64' && b.proof === 'package'
const channelName = b => (standalone(b) ? tr('本地游戏') : tr('旧版资源'))
const usableBase = b => b?.healthy && standalone(b)
const localBase = version => db.bases.find(b => usableBase(b) && (!version || b.version === version))
const supportedOfcmApis = () => model.ofcm.supportedApis || [model.ofcm.api]
const findPack = (kind, version) =>
  db.packages.filter(p => p.kind === kind && (!version || p.gameVersion === version))
function clientComponent(version) {
  return findPack('framework', version).filter(p => supportedOfcmApis().includes(p.version))
    .sort((a, b) => b.version.localeCompare(a.version, 'en', { numeric:true }))[0]?.id || '@client'
}
const previewServer = tag => tag?.startsWith('preview-')
const servers = version =>
  [...findPack('server', version), ...findPack('enhanced', version)].sort(
    (a, b) =>
      Number(previewServer(a.version)) - Number(previewServer(b.version)) ||
      Number(a.kind === 'enhanced') - Number(b.kind === 'enhanced') ||
      b.version.localeCompare(a.version, 'en', { numeric: true })
  )
const preferredBase = () =>
  db.bases.find(b => usableBase(b) && findPack('server', b.version).length) ||
  db.bases.find(b => usableBase(b) && servers(b.version).length) ||
  localBase()
function serviceVersion(p) {
  if (!p?.pair?.resourceTag) return p?.version || ''
  const release = model.ofcm.builds?.find(r => r.commit === p.pair.overlay)?.release?.tag
  const ofcm = release ? 'OFCM ' + release : p.serverApi ? 'OFCM API ' + p.serverApi : 'OFCM'
  return ofcm + ' · ' + tr('服务端资源') + ' ' + p.pair.resourceTag
}
const serverTitle = p => (p.kind === 'server' ? tr('纯净版 ') : tr('MOD 增强版 ')) +
  (p.pair ? serviceVersion(p) : p.version.split('+')[0])
const serverHint = r => model.serverSources?.find(p => p.tag === r?.tag)
const orderedReleases = version => db.releases.filter(r => !version || r.gameVersion === version)
  .sort((a,b) => Number(serverHint(b)?.kind === 'candidate') - Number(serverHint(a)?.kind === 'candidate') ||
    b.tag.localeCompare(a.tag, 'en', { numeric: true }))
const matchingRelease = version => orderedReleases(version).find(r => !previewServer(r.tag))
const canPlayLocal = w => standalone(base(w.setup.baseId))
const latest = () => {
  // Pins order the list. They must not hijack a deliberate selection or hide a fault.
  const rows = db.worlds.filter(w => !w.archived).sort((a,b) =>
    (b.lastRun || '').localeCompare(a.lastRun || '') || b.created.localeCompare(a.created))
  return (
    (live.worldId && world(live.worldId)) ||
    rows.find(w => w.id === db.selectedWorldId) ||
    rows.find(w => !w.problem && usableBase(base(w.setup.baseId))) ||
    rows.find(canPlayLocal) ||
    rows[0]
  )
}
const mode = s => (s.frameworkId ? 1 : 0) + (pkg(s.serverId)?.kind === 'enhanced' ? 2 : 0)
const kinds = labels(['双端纯净版', '客户端 MOD 增强版', '服务端 MOD 增强版', '双端 MOD 增强版'])
const sketches = ['camp', 'lantern', 'beacon', 'bridge']
const titles = labels({
  home: '首页',
  worlds: '我的环境',
  mods: 'MOD 中心',
  saves: '存档与备份',
  library: '资料库',
  history: '任务与记录',
  prefs: '设置与帮助',
  world: '环境详情',
})
const counts = s => s.mods.filter(m => m.enabled).length
const time = (value, seconds = false) =>
  value
    ? new Date(value).toLocaleString(locale(), {
        month: 'short',
        day: 'numeric',
        hour: '2-digit',
        minute: '2-digit',
        second: seconds ? '2-digit' : undefined,
        hourCycle: 'h23',
      })
    : tr('暂无记录')
function bytes(n) {
  if (!Number.isFinite(n)) return tr('待估算')
  if (!n) return '0 B'
  let units = ['B', 'KiB', 'MiB', 'GiB', 'TiB'],
    k = Math.max(0, Math.min(4, Math.floor(Math.log(Math.abs(n)) / Math.log(1024))))
  return (n / 1024 ** k).toLocaleString(locale(), { maximumFractionDigits: k > 2 ? 2 : 1 }) + ' ' + units[k]
}

const icons = {
  search: 'M17 10a7 7 0 1 1-14 0 7 7 0 1 1 14 0M15 15l6 6',
  palette: 'M12 3a9 9 0 0 0 0 18c3 0 1-4 4-4h1a5 5 0 0 0 5-5c0-5-5-9-10-9M7 12v.5M10 8v.5M15 8v.5M18 12v.5',
  layout: 'M3 4h18v16H3zM10 4v16',
  spark: 'M10 3Q10 12 2 12 10 12 10 21 10 12 18 12 10 12 10 3M19 2v6M16 5h6',
  code: 'M7 7l-5 5 5 5m10-10 5 5-5 5M14 3l-4 18',
  power: 'M12 2v10M7 5a9 9 0 1 0 10 0',
  home: 'M3 10 12 3l9 7v11h-7v-7h-4v7H3Z',
  worlds: 'M3 4h7v7H3zM14 4h7v7h-7zM3 15h7v6H3zM14 15h7v6h-7z',
  mods: 'M12 2 2 7l10 5 10-5zM2 12l10 5 10-5M2 17l10 5 10-5',
  saves: 'M3 4h18v5H3zM5 9v12h14V9M10 13h4',
  library: 'M3 4v16M8 4v16M13 4v16M17 5l4 14',
  history: 'M4 12a8 8 0 1 0 2-5L3 10m0-6v6h6m3-3v5l3 2',
  download: 'M12 3v12m-5-5 5 5 5-5M4 16v5h16v-5',
  prefs:
    'M10 2h4l.7 3 2 .9 3-1 2 3.4-2.3 2V14l2.3 2-2 3.2-3-.9-2 .9L14 22h-4l-.7-2.8-2-.9-3 .9-2-3.2 2.3-2v-3.7l-2.3-2 2-3.4 3 1 2-.9zM15.5 12a3.5 3.5 0 1 1-7 0 3.5 3.5 0 1 1 7 0',
  plus: 'M5 12h14M12 5v14',
  arrow: 'M5 12h14m-6-6 6 6-6 6',
  play: 'M6 4 20 12 6 20Z',
  close: 'M6 6l12 12M6 18 18 6',
  back: 'M5 12h14m-8-6-6 6 6 6',
  folder: 'M3 6h7l2 3h9v11H3ZM4 13h16',
  check: 'M4 13l5 5L20 6',
  refresh: 'M4 11a8 8 0 0 1 14-5l2 3M20 4v5h-5M20 13a8 8 0 0 1-14 5l-2-3M4 20v-5h5',
  more: 'M5 12h.5M12 12h.5M19 12h.5',
  pin: 'm6 4 13 0-3 4v5l3 3H5l3-3V8ZM12 16v6',
  copy: 'M9 8h12v13H9zM15 5V3H3v13h3',
  export: 'M12 3v12M7 8l5-5 5 5M4 14v7h16v-7',
  external: 'M10 4H4v16h16v-6M12 12l8-8M14 4h6v6',
  server: 'M3 4h18v6H3zM3 14h18v6H3zM6 7h2M6 17h2',
  disk: 'M3 13l3-9h12l3 9v7H3zM3 13h18M16 16h2',
  info: 'M12 21a9 9 0 1 0 0-18 9 9 0 0 0 0 18ZM12 11v5M12 7v.5',
}
const icon = k =>
  '<svg class="icon" aria-hidden="true" viewBox="0 0 24 24" fill="' +
  (k === 'play' ? 'currentColor' : 'none') +
  '" stroke="currentColor" stroke-width="' +
  (k === 'more' ? 3.5 : 1.75) +
  '" stroke-linecap="round" stroke-linejoin="round"><path d="' +
  icons[k] +
  '"/></svg>'
const button = (text, action, value = '', style = '', ic = '', disabled = false) =>
  '<button type="button" ' + (disabled ? 'disabled ' : '') + 'class="' +
  style +
  '" data-action="' +
  action +
  '" data-value="' +
  esc(value) +
  '">' +
  (ic ? icon(ic) : '') +
  esc(text) +
  '</button>'
const hot = (t, a, v, i) => button(t, a, v, 'hot', i)
const plain = (t, a, v, i) => button(t, a, v, 'plain', i)
const link = (t, kind, id) => plain(t, 'open', kind + '|' + (id || ''), 'external')
const tag = (label, tone = 'good') => '<span class="tag ' + tone + '">' + esc(label) + '</span>'
const bar = (title, content = '') =>
  '<div class="row bar"><h2>' + esc(title) + '</h2><div class="actions">' + content + '</div></div>'
const panel = (title, sub = '', actions = '', art = '', extra = '') =>
  '<section class="panel row ' +
  (art ? 'art ' + art : '') +
  '"><div class="body"><h3>' +
  title +
  '</h3>' +
  (sub ? '<p>' + sub + '</p>' : '') +
  extra +
  '</div><div class="actions">' +
  actions +
  '</div></section>'
const note = (s, tone = '') => '<div class="note ' + tone + '">' + icon('info') + '<div>' + s + '</div></div>'
const hint = t => '<p class="hint">' + esc(t) + '</p>'
const line = (label, v) => '<div class="pair"><span>' + esc(label) + '</span><span>' + v + '</span></div>'
const group = html => '<div class="group">' + html + '</div>'
const empty = (title, sub, extra = '', art = 'boat') =>
  '<div class="empty art ' +
  art +
  '"><h3>' +
  esc(title) +
  '</h3>' +
  hint(sub) +
  '<div class="actions">' +
  extra +
  '</div></div>'
const input = (id, title, value = '', placeholder = '', maxLength = 80) =>
  '<label class="field">' +
  esc(title) +
  '<input id="' +
  id +
  '" maxlength="' +
  maxLength +
  '" placeholder="' +
  esc(placeholder) +
  '" value="' +
  esc(value) +
  '"></label>'
const select = (id, title, list, selected) =>
  '<label class="field">' +
  esc(title) +
  '<select id="' +
  id +
  '">' +
  list
    .map(
      ([k, x]) =>
        '<option value="' + esc(k) + '" ' + (k === selected ? 'selected' : '') + '>' + esc(x) + '</option>'
    )
    .join('') +
  '</select></label>'
const tick = (id, title, checked = false) =>
  '<label class="check"><input id="' +
  id +
  '" type="checkbox" ' +
  (checked ? 'checked' : '') +
  '>' +
  esc(title) +
  '</label>'
const tabs = (action, items, key) =>
  '<div class="tabs">' +
  items.map(([id, label]) => button(label, action, id, id === key ? 'active' : 'plain')).join('') +
  '</div>'
const detailBox = (label, html) => '<details><summary>' + esc(label) + '</summary>' + html + '</details>'
const cancel = () => plain(tr('取消'), 'close')
const openWorld = id => button(tr('管理环境'), 'world', id)
const removeBtn = (t, a, v) => button(t, a, v, 'danger')

function dialogMarkup(title, body, buttons, closeAction = 'close') {
  return (
    '<header><h2 id="dialog-title">' +
    esc(title) +
    ('</h2><button type="button" class="plain" aria-label="' + tr('关闭') + '" data-action="' + closeAction + '">') +
    icon('close') +
    '</button></header><div class="dialogBody">' +
    body +
    '</div>' +
    (buttons ? '<footer class="actions">' + buttons + '</footer>' : '')
  )
}
function popup(title, body, buttons = '', wide = false, scene = '', back = null) {
  if (!dlg.open) lastFocus = document.activeElement
  dlg.className = wide ? 'wide' : ''
  dlg.dataset.scene = scene
  dlg.oncancel = back ? event => { event.preventDefault(); back() } : null
  actions.dialogBack = back || actions.close
  dlg.innerHTML = dialogMarkup(title, body, buttons, back ? 'dialogBack' : 'close')
  if (scene) dlg.querySelector('header h2').insertAdjacentHTML('afterend', flowPalette())
  if (!dlg.open) dlg.showModal()
  dlg.querySelector('.dialogBody').scrollTop = 0
  ;(dlg.querySelector('.dialogBody input:not([type="checkbox"]),.dialogBody select') || dlg.querySelector('button')).focus()
}
function toast(text) {
  clearTimeout(messageTimer)
  $('toast').textContent = text
  messageTimer = setTimeout(() => ($('toast').textContent = ''), 3300)
}
function progress({ stage, done, total, item }) {
  if (job?.cancelRequested) return
  $('phase').textContent = nativeText(stage)
  const meter = $('meter')
  if (total) {
    meter.max = total
    meter.value = done
  } else meter.removeAttribute('value')
  $('meterLabel').textContent = total
    ? bytes(done) + ' / ' + bytes(total) + '　' + Math.floor((100 * done) / total) + '%'
    : ''
  $('item').textContent = item || ''
}
function go(page, id = ui.id, tab = 'overview') {
  dlg.close()
  if (page !== 'saves') ui.transfer = null
  Object.assign(ui, { page, id, tab, search: '' })
  ThemeHost.follow(page,id,tab)
  draw()
  window.scrollTo(0, 0)
  main.focus({ preventScroll: true })
}

function spaceWarning(required) {
  const missing = required + model.reserve - model.available + 1
  return missing > 0
    ? note(
        tr('还需释放 ') +
          bytes(missing) +
          tr('，已计入 ') +
          bytes(model.reserve) +
          tr(' 预留空间。') +
          plain(tr('存储空间'), 'lib', 'space', 'arrow'),
        'warning'
      )
    : ''
}
const tasks = labels({
  controller: '核对本机服务状态',
  compactAssets: '整理共享资源',
  measure: '核算资料库空间',
  plan: '正在匹配组件与发布包',
  enqueue: '加入等待队列',
  dequeue: '取消等待',
  scan: '检查游戏文件',
  moveExtras: '移动客户端附加项',
  firstPlayPlan: '检查单机所需文件',
  firstPlay: '准备单机游戏',
  relinkScan: '重新定位原游戏',
  inspectServer: '检查本地服务包',
  rescan: '重新检查目录',
  base: '导入游戏文件',
  relink: '验证原游戏目录',
  register: '登记外部目录',
  verifyBase: '校验游戏文件',
  changeStorage: '更改存放方式',
  optimize: '优化资源复用',
  refresh: '检查服务端更新',
  community: '更新社区名录',
  modAssets: '查找发布包',
  acquireMod: '下载并校验 MOD',
  server: '导入社区完整包',
  framework: '准备客户端 MOD 增强版',
  mod: '导入 MOD',
  build: '准备服务端 MOD 增强版',
  download: '下载并核对完整包',
  create: '准备游戏环境',
  edit: '保存环境资料',
  apply: '应用搭配',
  undo: '恢复历史搭配',
  start: '准备启动',
  stop: '关闭环境',
  login: '启动游戏',
  playerLogin: '玩家登录',
  restoreConnection: '还原连接设置',
  favoriteUse: '正在连接收藏的服务器',
  verify: '完整检查环境',
  backup: '备份进度',
  transferPlayers: '读取角色',
  previewTransfer: '检查迁移兼容性',
  applyTransfer: '迁移存档',
  checkBackup: '校验存档',
  removeWorld: '保留备份并移除环境',
  removeBackup: '移除备份',
  release: '移除闲置组件',
  forget: '移除外部登记',
  settings: '保存偏好',
  installHub: '更新 Hub',
  revisions: '检查增强版本',
  reviewClient: '正在匹配组件与发布包',
  buildClient: '准备客户端 MOD 增强版',
  buildServer: '构建服务端',
  clear: '清理下载缓存',
  removeSnapshot: '移除配置快照',
  repair: '修复受管文件',
})
async function run(action, args = {}, after = null, onFailure = null) {
  if (job) return
  const start = performance.now()
  const title =
    action === 'acquireMod' && args.asset?.bundledCommit
      ? tr('提取并校验随附示例')
      : tasks[action] || tr('正在处理')
  const id = String(seq + 1)
  job = { action, id, cancelRequested: false }
  wait.innerHTML =
    '<h2 id="job-title">' +
    esc(title) +
    ('</h2><p id="phase" aria-live="polite">' +
      tr('准备中…') +
      '</p><progress id="meter"></progress><div class="row"><small id="meterLabel"></small><small id="elapsed"></small></div><p id="item"></p><footer class="actions">') +
    plain(
      action === 'build' ? tr('本步骤后停止') : action === 'download' ? tr('暂停下载') : tr('取消任务'),
      'cancel'
    ) +
    '</footer>'
  wait.showModal()
  const timer = setInterval(
    () => ($('elapsed').textContent = Math.floor((performance.now() - start) / 1000) + tr(' 秒')),
    1000
  )
  try {
    const response = post(action, args)
    if (action === 'playerLogin' || action === 'joinLan') args = {}
    const result = await response
    await reload()
    dlg.close()
    wait.close()
    // A completed import can immediately start the next local check. Do not
    // leave its predecessor holding the job slot or writing to the new timer.
    clearInterval(timer)
    job = null
    draw()
    if (after) await after(result)
    else toast(title + tr(' · 已完成'))
  } catch (error) {
    wait.close()
    try {
      await reload()
      draw()
    } catch {}
    if (action === 'playerLogin') return errorBox(error)
    if (action === 'joinLan') {
      return popup(tr('加入朋友'), note(esc(nativeText(error.message)), 'warning'),
        cancel() + hot(tr('检查邀请'), 'joinLan'))
    }
    if (action === 'firstPlay' || action === 'firstPlayPlan' ||
        (action === 'server' && after === actions.quickRetry) || (action === 'scan' && args.quick)) {
      return quickFailure(action, args, error)
    }
    if (action === 'download' && error.message.includes('任务已停止')) {
      go('history')
      toast(tr('已停止下载。再次安装同一版本时会优先续传。'))
      return
    }
    if (job?.id === id && onFailure && !job.cancelRequested && !error.message.includes('任务已停止')) {
      clearInterval(timer)
      job = null
      return onFailure(error)
    }
    if (draft && ['plan', 'create', 'apply', 'enqueue'].includes(action)) {
      retry = previewSetup
      popup(
        title + tr('未完成'),
        note(esc(nativeText(error.message)), 'warning') +
          hint(tr('已保留本次选择。重试时会重新检查已准备好的组件。')) + draftRemedies(draft),
        plain(tr('关闭'), 'close') + button(tr('返回修改'), 'draftBack') + hot(tr('重新检查'), 'retry')
      )
      return
    }
    retry = () => run(action, args, after, onFailure)
    popup(
      title + tr('未完成'),
      note(esc(nativeText(error.message)), 'warning') +
        hint(
          action === 'download'
            ? tr('重新下载会优先接着上次的进度。也可以在资料库选择原始 ZIP。')
            : tr('你可以返回检查选择的环境和来源。')
        ),
      plain(tr('关闭'), 'close') +
        (error.message.includes('存储空间不足') ? button(tr('存储空间'), 'lib', 'space') : '') +
        (action === 'download' ? button(tr('使用本地 ZIP'), 'offerLocalZip') + button(tr('自定义更新源'), 'serverSource') : '') +
        (action === 'refresh' ? button(tr('导入服务或离线资源 ZIP'), 'importServer') + button(tr('自定义更新源'), 'librarySource') : '') +
        (action === 'buildClient' && actions.reviewClientAsset ? button(tr('导入本地组件 ZIP'), 'reviewClientAsset') : '') +
        (!args.asset?.bundledCommit && ['modAssets', 'acquireMod'].includes(action)
          ? link(tr('作者仓库'), 'community', args.id) + button(tr('导入本地包'), 'importListing')
          : '') +
        (['build','buildClient','buildServer'].includes(action) ? link(tr('查看构建日志'), 'reports') : '') +
        ([
          'download',
          'installHub',
          'refresh',
          'community',
          'modAssets',
          'acquireMod',
          'verify',
          'checkBackup',
          'verifyBase',
          'changeStorage',
          'base',
          'build', 'buildClient', 'buildServer', 'revisions',
          'scan',
        ].includes(action)
          ? hot(tr('重试'), 'retry')
          : '')
    )
  } finally {
    clearInterval(timer)
    if (job?.id === id) {
      wait.close()
      job = null
    }
  }
}
function ask(title, body, yes, callback, destructive = false, back) {
  actions.askBack = back || actions.close
  actions.accept = callback
  popup(
    title,
    body,
    (typeof back === 'function' ? plain(tr('返回'), 'askBack') : cancel()) +
      (destructive ? removeBtn(yes, 'accept') : hot(yes, 'accept'))
  )
}
function errorBox(error) {
  if (wait.open) wait.close()
  popup(tr('需要处理'), note(esc(nativeText(error.message)), 'warning'), button(tr('知道了'), 'close'))
}
function lanGames(preferred = homeWorld()?.id) {
  if (live.busy) return []
  return db.worlds.filter(w => !w.archived && !w.problem && usableBase(base(w.setup.baseId)) &&
    controlsFor(w)?.status === 'idle' && !needsModReview(w) && !w.setup.frameworkId &&
    pkg(w.setup.serverId)?.kind === 'server' && !w.setup.mods.some(m => m.enabled))
    .sort((a,b) => Number(b.id === preferred) - Number(a.id === preferred) ||
      (b.lastRun || '').localeCompare(a.lastRun || '') || b.created.localeCompare(a.created))
}

function confirmLan(preferred) {
  if (live.busy) return popup(tr('作为房主'), hint(tr('请先关闭当前环境或游戏。')), cancel())
  const games = lanGames(preferred || homeWorld()?.id)
  if (!games.length) return popup(tr('作为房主'),
    hint(tr('没有可开房的纯净档。可以另建纯净档，现有存档和 MOD 会保留。')) +
    hint(tr('建好后回到首页，再确认开启局域网。')),
    cancel() + hot(tr('准备纯净版'), 'prepareLan', '', 'plus'))
  const selected = games[0]
  popup(tr('作为房主'),
    select('lanGame', tr('本次共享的存档'), games.map(w => [w.id, w.name + ' · ' + pkg(w.setup.serverId).version]), selected.id) +
    hint(tr('仅在可信局域网使用。本次将监听所有 IPv4 网卡的 443 和 9341 端口，停用默认玩家密码和自助注册。关闭环境即可停止共享。')) +
    hint(tr('开服后可在房间里邀请朋友，自己可以不进入游戏。')),
    cancel() + hot(tr('开启局域网服务'), 'hostLan', selected.id, 'server'))
  $('lanGame').onchange = () => { dlg.querySelector('[data-action=hostLan]').dataset.value = $('lanGame').value }
}

Object.assign(actions, {
  guide: id => go('prefs', id || homeWorld()?.id || '', 'help'),
  joinLan: () => live.busy ? popup(tr('加入朋友'), hint(tr('请先关闭当前环境或游戏。')), cancel()) : popup(tr('加入朋友'),
    hint(tr('粘贴邀请即可加入。无需在本机开服或新建存档。')) +
    hint(tr('只接受可信房主的邀请。选择纯净的 Game 文件夹后，Hub 会在本界面完成登录。')) +
    input('lanInvite', tr('局域网邀请'), '', tr('粘贴朋友发来的完整邀请')).replace('maxlength="80"','maxlength="512"'),
    button(tr('联机收藏夹'), 'favorites', '', '', 'pin') +
    plain(tr('收藏这个房间'), 'addFavorite') + hot(tr('下一步'), 'openGuest', '', 'play')),
  openGuest: () => {
    const invitation = $('lanInvite').value.trim()
    const parts = invitation.split('|')
    const join = async () => {
      const path = await pick('game')
      if (!path) return
      dlg.close()
      return run('joinLan', { invitation, path }, state => playerResult(state))
    }
    if (parts.length !== 6) return join()
    ask(tr('加入朋友'), group(line(tr('玩家账号'), esc(parts[2])) + line(tr('游戏版本'), esc(parts[5])) +
      line(tr('房主地址'), esc(parts[0])) + line(tr('房间公钥'), esc(parts[1]))) + hint(tr('只接受可信房主的邀请。加入会检查连接设置，可能需要 Windows 授权。')),
      tr('加入游戏'), join, false, () => { actions.joinLan(); $('lanInvite').value = invitation })
  },
  invitations: async id => roomPanel(id),
  roomSignIn: id => roomPanel(id, 'roomLogin', {user: $('roomUser').value.trim(), password: $('roomPassword').value}),
  roomCreate: id => roomPanel(id, 'roomCreate', {user: $('newGuest').value.trim(), password: $('guestPassword').value}),
  roomInvite: id => roomPanel(id, 'roomInvite', {user: $('roomPlayer').value, endpoint: $('roomRoute').value}),
  roomRevoke: id => roomPanel(id, 'roomRevoke', {user: $('roomPlayer').value}),
  roomPlay: id => {
    const user = $('roomPlayer').value
    ask(tr('我也进入'), hint(esc(user) + tr(' · 请确认这是自己的玩家账号。该账号之前发出的邀请会失效。')),
      tr('进入游戏'), () => run('roomPlay',{id,user}, state => state.login ? roomPanel(id) : go('home',id)))
  },
  legacyInvites: async id => {
    const invites = await post('lanInvitations', { id })
    popup(tr('局域网邀请'),
      hint(tr('在管理后台为每位玩家建号。点击与朋友同一网络的地址复制邀请，房主也用玩家账号登录。')) +
      (invites.length ? invites.map(value => button(value.split('|')[0], 'copyInvite', value, '', 'copy')).join('') :
        note(tr('未找到局域网地址，请检查网络连接。'), 'warning')),
      plain(tr('返回首页'), 'close') + button(tr('玩家账号登录'), 'login', id, '', 'play') + hot(tr('服务状态'), 'controller', id, 'server'))
  },
  copyInvite: async value => {
    await post('copyFeedback', { feedback: value })
    toast(tr('已复制局域网邀请'))
  },
  recoverProgress: () => popup(tr('找回以前的进度'),
    hint(tr('用过 Hub，请打开原来的资料库。以前用独立服务包，请选择旧服目录，核对角色后复制进度。')),
    plain(tr('查看备份'), 'allSaves') + button(tr('选择旧服目录'), 'existing') +
    hot(tr('打开原来的资料库'), 'switchRoot', 'existing', 'library')),
  confirmHost: confirmLan,
  prepareLan: () => {
    if (live.busy || lanGames().length) return confirmLan()
    const game = preferredBase()
    if (!game) return actions.scan()
    const stock = serverChoices(game.version).find(p => p.kind === 'server' && !previewServer(p.version))
    return compose({ setup: { ...suggest(game), serverId: stock?.id || '' } })
  },
  hostLan: id => {
    if ($('lanGame')?.value !== id || !lanGames().some(w => w.id === id)) return confirmLan()
    return run('hostLan', { id }, () => {
      go('home', id)
      return actions.invitations(id)
    })
  },
  close: () => dlg.close(),
  nav: p => {
    ui.tab = 'overview'
    if (p === 'mods') return actions.browseMods()
    if (p === 'library' && ui.lib === 'space') return library('space')
    if (p === 'worlds') ui.filter = 'all'
    go(p)
  },
  world: id => go('world', id),
  retry: () => retry?.(),
  cancel: () => {
    if (!job || job.cancelRequested) return
    const current = job
    current.cancelRequested = true
    const button = wait.querySelector('[data-action="cancel"]')
    if (button) button.disabled = true
    $('phase').textContent = tr('正在等待安全停止…')
    return post('cancel').catch(error => {
      if (job !== current || !wait.open) return
      current.cancelRequested = false
      if (button) button.disabled = false
      $('phase').textContent = nativeText(error.message)
    })
  },
  open: v => {
    const [kind, id] = v.split('|')
    return post('open', { kind, id })
  },
  folder: id => post('open', { kind: 'world', id }),
})
const pick = kind => post('pick', { kind })
// A close event can arrive after a new dialog has already opened.
dlg.addEventListener('close', () => {
  if (dlg.open) return
  delete actions.copyRoom
  delete actions.accept
  delete actions.askBack
  soloDialog = null
  for (const input of dlg.querySelectorAll('#playerPassword, #soloPassword, #soloRepeat, #lanInvite, #roomPassword, #guestPassword, #favoritePassword, #favoriteInvite')) input.value = ''
})
wait.addEventListener('cancel', e => {
  e.preventDefault()
  actions.cancel()
})
document.addEventListener('click', async event => {
  const el = event.target.closest('button[data-action]')
  if (!el || el.disabled) return
  const fn = actions[el.dataset.action]
  if (!fn) {
    errorBox(new Error(tr('未找到操作入口。')))
    return
  }
  try {
    // A task can sit above its still-open confirmation dialog.
    if (wait.open) {
      if (wait.contains(el) && el.dataset.action === 'cancel') await fn()
      return
    }
    while (savingPreferences) await savingPreferences.catch(() => {})
    if (wait.open || !el.isConnected || (dlg.open && !dlg.contains(el))) return
    await fn(el.dataset.value || '', el)
  } catch (e) {
    errorBox(e)
  }
})

async function roomPanel(id, action = 'roomStatus', fields = {}) {
  if (ui.roomBusy) return
  delete actions.copyRoom
  ui.roomBusy = true
  try {
    let state = await post(action, { id, ...fields })
    if (state.invitation) {
      const invitation = state.invitation
      actions.copyRoom = async () => {
        await post('copyFeedback', {feedback: invitation})
        toast(tr('邀请已复制，请私发给这位朋友'))
      }
      popup(tr('邀请已生成'), hint(tr('仅限本人使用一次，十分钟后失效。重新邀请会替换旧邀请。')) +
        group(line(tr('玩家账号'),esc(fields.user))), plain(tr('返回房间'),'invitations',id) + hot(tr('复制邀请'),'copyRoom','','copy'))
      return
    }
    if (state.revoked) {
      toast(tr('已撤销尚未使用的邀请'))
      state = await post('roomStatus', {id})
    }
    const other = plain(tr('服务状态'), 'controller', id) + plain(tr('兼容邀请'), 'legacyInvites', id) + plain(tr('高级管理'), 'admin', id)
    if (state.login) {
      popup(tr('房间已开放，等待朋友加入'), hint(tr('只开服可以直接关闭此窗口。邀请朋友前，请验证本机管理账号。首次使用可在「高级管理」设置密码。')) +
        input('roomUser', tr('管理账号'), 'admin') + '<label class="field">' + tr('管理密码') +
        '<input type="password" id="roomPassword" autocomplete="off" maxlength="256"></label>',
        other + hot(tr('管理房间'), 'roomSignIn', id))
      return
    }
    const routes = state.routes.map((value,i) => [value, (i ? '' : tr('推荐') + ' · ') + value.split('|')[0]])
    const player = state.accounts.length
      ? select('roomPlayer',tr('选择玩家账号'),state.accounts.map(x => [x,x]),fields.user || state.accounts[0]) +
        (!routes.length ? '' : routes.length > 1 ? select('roomRoute',tr('朋友所在的网络'),routes,routes[0][0]) :
          '<input type="hidden" id="roomRoute" value="' + esc(routes[0][0]) + '">') +
        '<div class="actions">' + (routes.length ? hot(tr('生成一次性邀请'),'roomInvite',id,'copy') : '') + plain(tr('撤销邀请'),'roomRevoke',id) + '</div>' : ''
    popup(tr('我的房间') + ' · ' + (state.known ? state.online + tr(' 人在线') : tr('人数暂时未知')),
      hint(tr('把邀请私发给朋友。对方打开 Hub，点「加入朋友」粘贴即可。')) +
      (!routes.length ? note(tr('请先连接可信的家庭网络。'),'warning') : '') + player +
      input('newGuest',tr('新玩家账号'),'',tr('3 至 20 位英文字母、数字或下划线')) +
      '<label class="field">' + tr('固定玩家密码（可选）') +
      '<input type="password" id="guestPassword" autocomplete="new-password" maxlength="64" placeholder="' +
      esc(tr('留空使用一次性邀请，常用账号可设置独立密码')) + '"></label>' +
      button(tr('创建玩家'),'roomCreate',id),
      other + plain(tr('刷新状态'),'invitations',id) + (player ? hot(tr('我也进入'),'roomPlay',id,'play') : ''))
  } catch (error) {
    popup(tr('暂时无法管理房间'),note(esc(nativeText(error.message)),'warning'),
      plain(tr('兼容邀请'),'legacyInvites',id) + hot(tr('返回房间'),'invitations',id))
  } finally { ui.roomBusy = false }
}

// Only display non-secret metadata. The password is submitted once and is
// never kept in model, dialog markup, retry closures or theme messages.
async function loginProfiles() {
  try { return await post('favoriteList') }
  catch (e) {
    popup(tr('无法打开登录收藏'), note(esc(nativeText(e.message)), 'warning'),
      cancel() + removeBtn(tr('重置登录收藏'), 'resetLogins'))
    return null
  }
}

function editLogin(item, worldId = '', invite = '') {
  const local = !!worldId
  const w = local && world(worldId)
  if (local && !w) return
  const f = item || {}
  const [host = '', port = '443'] = (f.server || '').split(':')
  const back = local ? cancel() : plain(tr('返回收藏夹'), 'favorites')
  popup(local ? tr('单机账号') + ' · ' + w.name : tr(item ? '编辑收藏' : '收藏房间'),
    (local ? (live.busy && (live.worldId !== worldId || live.lan || live.status !== 'launcher') ? '' :
      '<div class="soloTools">' + button(tr('账号管理'), 'soloPrompt', worldId, '', 'prefs') +
      hint(live.busy ? tr('管理此存档的玩家和管理员。') : tr('只启动本地服务，不启动游戏。')) + '</div>') +
      hint(tr('保存后，启动这个存档会自动登录。每个存档单独设置。')) :
     input('favoriteName', tr('房间名称'), f.name, tr('例如，老张的钓鱼房')) +
     input('favoriteInvite', tr('粘贴房主邀请，自动填写地址和公钥')).replace('maxlength="80"', 'maxlength="512"') +
     '<div class="row">' + input('favoriteHost', tr('局域网 IP'), host, '192.168.1.10') +
     input('favoritePort', tr('端口'), port) + '</div>' +
     detailBox(tr('房间公钥'), input('favoriteKey', tr('房间公钥'), f.key)) +
     hint(tr('只收藏地址可以不填密码。自动登录需要房主邀请中的公钥和固定玩家密码，一次性邀请不能重复使用。'))) +
    input('favoriteAccount', tr('玩家账号'), f.account).replace('maxlength="80"', 'maxlength="128"') +
    '<label class="field">' + tr('玩家密码') +
    '<input type="password" id="favoritePassword" autocomplete="new-password" maxlength="256" placeholder="' +
    esc(f.hasPassword ? tr('已保存，留空保持不变') : '') + '"></label>' +
    (!local && f.hasPassword ? tick('favoriteClear', tr('忘记已保存的密码')) : '') +
    hint(tr('仅在自己的电脑上保存。使用同一 Windows 账号的人也能快速登录。')) +
    '<div id="favoriteError" role="alert"></div>',
    back + (item ? removeBtn(tr('移除'), 'forgetLogin', f.id) : '') +
    hot(tr('保存'), 'saveLogin', f.id || ''))
  const form = $('favoritePassword')
  form.dataset.world = worldId
  if (!local) {
    const field = $('favoriteInvite')
    field.oninput = () => {
      const parts = field.value.trim().split('|')
      if (![2, 6].includes(parts.length)) return
      const [ip, p] = parts[0].split(':')
      $('favoriteHost').value = ip
      $('favoritePort').value = p || ''
      $('favoriteKey').value = parts[1]
      if (!$('favoriteName').value.trim()) $('favoriteName').value = ip
      if (parts.length === 6) $('favoriteAccount').value = parts[2]
      field.value = ''
      field.placeholder = tr('已填写房间信息，不保存一次性邀请')
    }
    if (invite) { field.value = invite; field.oninput() }
  }
}

Object.assign(actions, {
  favorites: async () => {
    const profiles = await loginProfiles()
    if (!profiles) return
    const rooms = profiles.filter(f => !f.world)
    popup(tr('联机收藏夹'), rooms.map(f => panel(esc(f.name),
      esc([f.server, f.account, f.hasPassword ? tr('快速登录') : tr('手动登录')].filter(Boolean).join(' · ')),
      plain(tr('编辑'), 'editFavorite', f.id) + hot(tr('加入'), 'useFavorite', f.id, 'play'))).join('') ||
      hint(tr('收藏常去的房间，下次点「加入」即可。')),
      plain(tr('返回'), 'joinLan') + hot(tr('收藏房间'), 'addFavorite', '', 'plus'))
  },
  addFavorite: () => editLogin(null, '', $('lanInvite')?.value.trim() || ''),
  editFavorite: async id => {
    const list = await loginProfiles()
    if (list) editLogin(list.find(f => f.id === id && !f.world))
  },
  soloAccount: async id => {
    const list = await loginProfiles()
    if (list) editLogin(list.find(f => f.world === id), id)
  },
  saveLogin: async (favoriteId, el) => {
    const field = $('favoritePassword')
    const world = field.dataset.world
    if (el) el.disabled = true
    try {
      if ($('favoriteInvite')?.value.trim()) throw Error(tr('请粘贴完整邀请，或清空邀请后手动填写地址。'))
      await post('favoriteSave', {favoriteId, world, name: $('favoriteName')?.value.trim() || '',
        server: world ? '' : $('favoriteHost').value.trim() + ':' + $('favoritePort').value.trim(),
        key: $('favoriteKey')?.value.trim() || '', account: $('favoriteAccount').value.trim(),
        password: field.value, clear: !!$('favoriteClear')?.checked})
      field.value = ''
      if (!dlg.open || !field.isConnected) return
      if (!world) return actions.favorites()
      dlg.close()
      toast(tr('已保存，下次启动这个存档会自动登录'))
    } catch (e) {
      if (field.isConnected) $('favoriteError').innerHTML = note(esc(nativeText(e.message)), 'warning')
    } finally { if (el) el.disabled = false }
  },
  useFavorite: async favoriteId => {
    const path = await pick('game')
    if (!path) return
    dlg.close()
    return run('favoriteUse', {favoriteId, path}, state => playerResult(state))
  },
  forgetLogin: favoriteId => {
    const id = $('favoritePassword').dataset.world
    ask(tr('移除登录收藏'), hint(tr('只移除本机保存的登录信息，玩家账号和游戏进度会保留。')), tr('移除'),
      async () => {
        await post('favoriteDelete', {favoriteId})
        if (id) dlg.close()
        else await actions.favorites()
      }, true, () => id ? actions.soloAccount(id) : actions.editFavorite(favoriteId))
  },
  resetLogins: () => ask(tr('重置登录收藏'),
    hint(tr('这会移除本资料库的所有单机账号和联机收藏，游戏进度会保留。')), tr('确认重置'),
    async () => { await post('favoriteReset'); dlg.close() }, true)
})
