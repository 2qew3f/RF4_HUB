'use strict'
const brand =
  '<div class="brand"><svg viewBox="0 0 40 40" fill="none" stroke="currentColor" stroke-width="2.5" stroke-linecap="round"><path d="M3 23 16 7l7 9 5-6 9 13M6 27q6-4 14 0t14 0M10 33q5-3 10 0t10 0"/><circle cx="28" cy="5" r="2" fill="currentColor"/></svg><span>RF4 <em>Hub</em></span></div>'
function draw() {
  if (!db) return
  const p = ui.page === 'world' ? 'worlds' : ui.page
  const nav = keys =>
    '<nav>' +
    keys
      .map(
        k =>
          '<button type="button" data-action="nav" data-value="' +
          k +
          '" title="' +
          titles[k] +
          '" aria-label="' +
          titles[k] +
          '" ' +
          (k === p ? 'class="active" aria-current="page"' : '') +
          '>' +
          icon(k) +
          '<span>' +
          titles[k] +
          '</span>' +
          (k === 'history' && db.pending.length ? '<b class="badge">' + db.pending.length + '</b>' : '') +
          '</button>'
      )
      .join('') +
    '</nav>'
  document.documentElement.lang = locale()
  $('sidebar').setAttribute('aria-label', tr('主菜单'))
  applyAppearance()
  $('sidebar').innerHTML =
    brand +
    nav(['home', 'worlds', 'mods', 'saves', 'library']) +
    '<footer>' +
    nav(['history', 'prefs']) +
    '<div class="capacity" title="' +
    esc(model.root) +
    '"><div class="line">' +
    icon('disk') +
    tr('可用 ') +
    bytes(model.available) +
    ('</div><small>' + tr('本地单机 · v')) +
    esc(model.version) +
    '</small></div></footer>'
  if (ui.page === 'world' && !world()) ui.page = 'worlds'
  const title =
    ui.page === 'world'
      ? plain(tr('我的环境'), 'nav', 'worlds', 'back') + ' / ' + esc(world().name)
      : titles[ui.page]
  const above =
    ui.page === 'home'
      ? plain(tr('使用帮助'), 'welcome', '', 'info')
      : ui.page === 'world'
        ? plain(tr('打开目录'), 'folder', ui.id, 'folder')
        : ui.page === 'mods'
          ? button(tr('导入本地包'), 'pickMod', '', '', 'plus')
          : plain(tr('新建环境'), 'new', '', 'plus')
  main.innerHTML =
    '<header><h2>' +
    title +
    '</h2><div class="actions">' +
    tag(
      live.status === 'occupied'
        ? tr('本机服务占用')
        : live.status === 'game'
          ? live.launching
            ? tr('游戏启动中')
            : tr('游戏运行中')
          : live.busy
            ? live.ready
              ? tr('服务运行中')
              : tr('服务未就绪')
            : tr('本地单机'),
      live.busy && !live.ready ? 'warm' : 'good'
    ) +
    (ui.page === 'prefs' ? '' : above) +
    paletteBar() +
    languagePicker() +
    '</div></header>' +
    pages[ui.page]()
}
function status(w) {
  if (w.archived) return tag(tr('已归档'), 'neutral')
  if (w.id === live.worldId)
    return tag(
      live.status === 'game'
        ? live.launching
          ? tr('游戏启动中')
          : tr('游戏运行中')
        : live.status === 'joining'
          ? tr('等待登录')
          : live.ready
            ? tr('服务已就绪')
            : live.status === 'service'
              ? tr('部分服务运行中')
              : tr('等待服务就绪')
    )
  if (w.problem || !base(w.setup.baseId)?.healthy) return tag(tr('需要检查'), 'bad')
  if (!canPlayLocal(w)) return tag(tr('Steam · 仅保留'), 'neutral')
  if (live.busy) return tag(tr('等待切换'), 'warm')
  return tag(tr('可以启动'))
}
function play(w) {
  if (w.archived) return button(tr('取消归档'), 'archive', w.id)
  if (w.id === live.worldId && live.status === 'game')
    return live.launching
      ? button(tr('正在进入游戏'), 'diagnose', w.id, '', 'info')
      : hot(tr('返回游戏'), 'returnGame', w.id, 'play')
  if (w.id === live.worldId && live.status === 'joining')
    return hot(tr('返回登录器'), 'focusLogin', w.id, 'external')
  if (!base(w.setup.baseId)?.healthy && w.id !== live.worldId)
    return hot(tr('检查游戏文件'), 'lib', 'base', 'refresh')
  if (!canPlayLocal(w))
    return hot(
      localBase(base(w.setup.baseId)?.version) ? tr('创建本地副本') : tr('添加游戏文件'),
      'standaloneCopy',
      w.id,
      'copy'
    )
  if (w.id === live.worldId && live.ready) return hot(tr('打开登录器'), 'login', w.id, 'play')
  if (w.id === live.worldId && !live.panel) return hot(tr('查看运行状态'), 'diagnose', w.id, 'info')
  if (w.id === live.worldId) return hot(tr('启动服务'), 'start', w.id, 'play')
  if (w.problem || !base(w.setup.baseId)?.healthy) return hot(tr('检查环境'), 'diagnose', w.id, 'refresh')
  if (live.busy) return hot(tr('查看启动条件'), 'blocked', w.id, 'info')
  return hot(w.lastRun ? tr('继续游戏') : tr('启动游戏'), 'start', w.id, 'play')
}
const cover = n => 'lake' + (coverNames()[n] ? n : 0)
function stopButton(w) {
  return live.worldId === w.id ? button(tr('关闭环境'), 'stop', w.id, 'stopEnv', 'power') : ''
}
function runningActions(w) {
  return live.worldId === w.id
    ? (live.panel ? button(tr('服务状态'), 'controller', w.id, '', 'server') : '') + stopButton(w)
    : ''
}
function card(w) {
  const cardBody =
    '<button class="card" data-action="world" data-value="' +
    esc(w.id) +
    '"><div class="cover ' +
    cover(w.cover) +
    '">' +
    status(w) +
    (w.pinned ? icon('pin') : '') +
    '</div>' +
    '<div class="info art ' +
    sketches[mode(w.setup)] +
    '"><div class="row"><h3 title="' +
    esc(w.name) +
    '">' +
    esc(w.name) +
    '</h3>' +
    icon('arrow') +
    '</div><p>' +
    kinds[mode(w.setup)] +
    '　·　' +
    counts(w.setup) +
    (tr(' 个 MOD') + '</p></div></button>')
  const controls = w.archived
    ? play(w)
    : button(tr('配置'), 'worldConfig', w.id, '', 'prefs') + runningActions(w) + play(w)
  return '<div class="runningCard">' + cardBody + '<div class="runStrip">' + controls + '</div></div>'
}
const addCard = () =>
  '<button class="blank art boat" data-action="new">' +
  icon('plus') +
  (tr('创建环境') + '<small>' + tr('选择游戏文件、导入或复制') + '</small></button>')
function welcomeTiles() {
  return (
    '<div class="grid">' +
    [
      ['scan', 'folder', tr('添加游戏文件'), tr('选择包含 rf4_x64.exe 的目录。'), 'camp'],
      ['existing', 'library', tr('导入已有环境'), tr('先登记目录，再选择是否迁移进度。'), 'journal'],
      ['readPlan', 'copy', tr('从方案创建'), tr('查看搭配并补齐所需版本。'), 'bridge'],
    ]
      .map(
        ([a, i, h, p, s]) =>
          '<button class="tile art ' +
          s +
          '" data-action="' +
          a +
          '">' +
          icon(i) +
          '<h3>' +
          h +
          '</h3><small>' +
          p +
          '</small></button>'
      )
      .join('') +
    '</div>'
  )
}
function preparationCards(game) {
  const version = game?.version
  const installed = game ? servers(version) : []
  const client = game && findPack('framework', version).length > 0
  const server = installed.some(p => p.kind === 'enhanced')
  const fault = db.bases.some(b => standalone(b) && !b.healthy)
  function tile(lib, symbol, art, name, state, tone, description, action) {
    return (
      '<button class="tile prep art ' +
      art +
      '" data-action="' +
      (lib === 'framework' ? 'browseMods' : 'lib') +
      '" data-value="' +
      lib +
      '">' +
      '<span class="row">' +
      icon(symbol) +
      tag(state, tone) +
      '</span><h3>' +
      name +
      '</h3><small>' +
      esc(description) +
      '</small><span class="line">' +
      action +
      icon('arrow') +
      '</span></button>'
    )
  }
  return (
    bar(tr('游玩准备'), plain(tr('管理资料库'), 'lib', 'base', 'library')) +
    '<div class="grid prepGrid">' +
    tile(
      'base',
      'folder',
      'camp',
      tr('游戏文件'),
      game ? tr('已就绪') : fault ? tr('检查未通过') : db.bases.length ? tr('仅供复用') : tr('待选择'),
      game ? 'good' : fault ? 'bad' : 'warm',
      game ? 'RF4 · ' + version : tr('选择你的游戏文件夹'),
      game ? tr('查看版本') : tr('查看要求')
    ) +
    tile(
      'servers',
      'server',
      'beacon',
      tr('本地服务'),
      installed.length
        ? tr('已安装')
        : matchingRelease(version)
          ? tr('创建时安装')
          : game
            ? tr('待匹配')
            : tr('等待游戏版本'),
      installed.length ? 'good' : game ? 'warm' : 'neutral',
      installed.length
        ? serverTitle(installed[0]) +
            (installed.length > 1 ? tr(' 等 ') + installed.length + tr(' 个版本') : '')
        : matchingRelease(version)
          ? tr('已匹配纯净版 ') + matchingRelease(version).tag
          : tr('负责运行游戏世界和保存进度'),
      installed.length ? tr('管理版本') : tr('查看版本')
    ) +
    tile(
      'framework',
      'mods',
      'lantern',
      tr('MOD 中心'),
      client || server ? tr('已准备') : tr('可选'),
      'neutral',
      client && server
        ? tr('客户端和服务端扩展均可用')
        : client
          ? tr('客户端扩展可用')
          : server
            ? tr('服务端扩展可用')
            : tr('标准游玩可以跳过这一步'),
      tr('探索社区 · ') + db.community.length
    ) +
    '</div>'
  )
}
function recentBackup() {
  if (!db.backups.length) return ''
  const b = db.backups.reduce((a, b) => (a.created > b.created ? a : b))
  return (
    bar(tr('最近备份'), plain(tr('全部 ') + db.backups.length + tr(' 份'), 'allSaves', '', 'arrow')) +
    panel(
      esc(b.name),
      time(b.created) + '　·　' + backupRoute(b),
      button(tr('查看并恢复'), 'saveInfo', b.id, '', 'history'),
      'journal'
    )
  )
}
function gettingStarted(game) {
  const backups = db.backups.length
  const restore = backups ? button(tr('从备份恢复 · ') + backups, 'allSaves', '', '', 'history') : ''
  const create = hot(tr('开始新存档'), 'new', '', 'plus')
  if (db.worlds.length)
    return [
      tr('已归档　·　') + db.worlds.length + tr(' 个环境'),
      tr('上次的湖畔还在'),
      tr('取消归档即可找回原来的存档和设置，也可以另开新档。'),
      hot(tr('查看归档'), 'viewArchive', '', 'saves') + button(tr('开始新存档'), 'new', '', '', 'plus'),
    ]
  if (!game) {
    const bad = db.bases.find(standalone)
    if (bad)
      return [
        tr('需要处理　/　游戏文件'),
        tr('游戏文件有变化'),
        tr('游戏文件检查未通过。请重新核验，或导入同版本的原始文件。'),
        hot(tr('重新校验'), 'verifyBase', bad.id, 'refresh') + button(tr('重新选择目录'), 'scan'),
      ]
    if (db.bases.length)
      return [
        tr('需要重新识别'),
        tr('已找到旧版游戏记录'),
        tr('请重新选择原游戏目录。Hub 将核对本地游玩需要的文件。'),
        hot(tr('重新选择游戏目录'), 'scan', '', 'folder'),
      ]
    return [
      tr('首次准备　·　1 / 3'),
      tr('先找到你的游戏'),
      tr('选择包含 rf4_x64.exe 的文件夹。检查后可链接原目录节省空间，或复制到资料库。'),
      hot(tr('选择游戏目录'), 'scan', '', 'folder') + (restore || button(tr('我有旧存档'), 'existing')),
    ]
  }
  if (!serverChoices(game.version).length) {
    const r = matchingRelease(game.version)
    return [
      tr('首次准备　·　2 / 3'),
      tr('再准备一个本地服务'),
      tr('单机游玩也需要它来运行游戏世界和保存进度。') +
        (r ? tr('已匹配纯净版 ') + r.tag + '。' : tr('请检查社区版本，或导入匹配的完整包。')),
      (r
        ? hot(tr('下载并安装 · ') + bytes(r.bytes), 'downloadAsk', r.tag, 'download')
        : hot(tr('查看版本'), 'lib', 'servers')) + button(tr('使用本地 ZIP'), 'importServer'),
    ]
  }
  if (backups)
    return [
      tr('游玩准备完毕'),
      tr('准备好，去湖边吧'),
      tr('已匹配游戏和本地服务。可以从头开始，也可以找回之前的进度。'),
      create + restore,
    ]
  return [
    tr('首次准备　·　3 / 3'),
    tr('给你的湖畔起个名字'),
    tr('已匹配') +
      serverTitle(serverChoices(game.version)[0]) +
      tr('。存档和设置各自保存，想用 MOD 时再选。'),
    hot(tr('创建游戏环境'), 'new', '', 'plus'),
  ]
}
function homeWorld() {
  return (live.worldId && world(live.worldId)) || active().find(w => w.id === ui.homeId) || latest()
}

function carousel(w) {
  const items = active()
  if (items.length < 2 || live.worldId) return ''
  const index = items.findIndex(x => x.id === w.id)
  const step = (n, label, ic) =>
    '<button data-action="showWorld" aria-label="' +
    label +
    '" title="' +
    label +
    '" data-value="' +
    esc(items[(index + n + items.length) % items.length].id) +
    '">' +
    icon(ic) +
    '</button>'
  return (
    '<div class="carousel">' +
    step(-1, tr('上一个环境'), 'back') +
    '<span>' +
    (index + 1) +
    ' / ' +
    items.length +
    '</span>' +
    step(1, tr('下一个环境'), 'arrow') +
    '</div>'
  )
}
actions.showWorld = (id, el) => {
  if (live.worldId || !world(id) || world(id).archived) return
  ui.homeId = id
  draw()
  main
    .querySelector('.carousel [aria-label="' + el.getAttribute('aria-label') + '"]')
    ?.focus({ preventScroll: true })
}
actions.worldConfig = id => go('world', id, 'config')

function frequentActions() {
  const rows = [
    ['new', 'pack', tr('新建环境'), tr('从纯净版或增强版开始')],
    ['browseMods', 'case', tr('探索 MOD'), tr('浏览社区与本地储备')],
    [
      'allSaves',
      'book',
      tr('存档与备份'),
      db.backups.length ? tr('查看 ') + db.backups.length + tr(' 份历史备份') : tr('管理独立存档'),
    ],
  ]
  return (
    bar(tr('常用操作')) +
    '<div class="shortcuts">' +
    rows
      .map(
        ([action, img, title, desc]) =>
          `<button data-action="${action}"><img alt="" src="scenes/${img}.svg" />
      <span><strong>${title}</strong><small>${desc}</small></span>${icon('arrow')}</button>`
      )
      .join('') +
    '</div>'
  )
}

function recentActivity() {
  const events = db.events.slice(0, 2)
  if (!events.length) return recentBackup()
  return (
    bar(tr('最近动态'), plain(tr('全部记录'), 'nav', 'history', 'arrow')) +
    '<div class="group activity">' +
    events
      .map(e => {
        const detail = [world(e.worldId)?.name, e.detail].filter(Boolean).join(' · ')
        const state =
          e.state === 'ok' ? '' : tag(e.state === 'cancelled' ? tr('已停止') : tr('未完成'), 'warm')
        return (
          '<div><span class="glyph">' +
          icon(e.task === 'backup' || nativeText(e.task).includes('备份') ? 'saves' : 'history') +
          '</span><strong>' +
          esc(tasks[e.task] || nativeText(e.task)) +
          '</strong>' +
          state +
          '<small title="' +
          esc(detail) +
          '">' +
          esc(detail) +
          '</small><small>' +
          time(e.when) +
          '</small></div>'
        )
      })
      .join('') +
    '</div>'
  )
}
pages.home = () => {
  const w = homeWorld()
  if (!w) {
    const game = preferredBase()
    const [state, title, sub, action] = gettingStarted(game)
    return (
      '<section class="hero intro lake0"><div class="eyebrow line">' +
      icon(game && serverChoices(game.version).length ? 'check' : 'info') +
      esc(state) +
      '</div><h1>' +
      esc(title) +
      '</h1><p>' +
      esc(sub) +
      '</p><div class="actions">' +
      action +
      '</div></section>' +
      preparationCards(game) +
      (recentBackup() ||
        '<div class="note importHint">' +
          icon('info') +
          ('<span>' + tr('已有游戏环境或好友分享的搭配方案？') + '</span>') +
          plain(tr('更多导入方式'), 'welcome', '', 'arrow') +
          '</div>')
    )
  }
  const s = w.setup
  const current = live.worldId === w.id
  const fault = !current && (w.problem || !base(s.baseId)?.healthy)
  const retained = !current && !canPlayLocal(w)
  return (
    '<section class="hero ' +
    cover(w.cover) +
    '"><div class="eyebrow line">' +
    icon(fault || retained ? 'info' : current ? 'power' : w.pinned ? 'pin' : 'history') +
    (fault
      ? tr('需要检查　/　游戏文件')
      : retained
        ? tr('Steam 旧环境　/　仅保留')
        : current
          ? tr('当前运行')
          : w.pinned
            ? tr('已固定')
            : w.lastRun
              ? tr('最近游玩　 /　') + time(w.lastRun)
              : tr('最近创建')) +
    '</div>' +
    '<h1 aria-live="polite">' +
    esc(w.name) +
    '</h1><p>' +
    (fault
      ? esc(w.problem || tr('游戏文件校验未通过，请先检查资料库中的文件。'))
      : retained
        ? tr('原进度已保留。请创建本地副本，再从 Hub 启动。')
        : kinds[mode(s)] +
          '　·　' +
          counts(s) +
          tr(' 个 MOD　·　') +
          (model.saveIds.includes(w.id) ? tr('独立存档') : tr('独立新档'))) +
    '</p>' +
    '<div class="actions">' +
    play(w) +
    runningActions(w) +
    (fault || retained ? openWorld(w.id) : button(tr('环境配置'), 'worldConfig', w.id, '', 'prefs')) +
    '</div>' +
    carousel(w) +
    '</section>' +
    frequentActions() +
    recentActivity()
  )
}
Object.assign(actions, {
  allSaves: () => {
    ui.saveScope = 'all'
    go('saves')
  },
  welcome: () =>
    popup(
      tr('使用帮助'),
      welcomeTiles() + note(tr('本地资料库：') + esc(model.root)),
      plain(tr('选择资料库'), 'switchRoot'),
      true
    ),
  returnGame: id => post('returnGame', { id }),
  stop: id => {
    const w = world(id)
    if (live.worldId !== id) return toast(tr('此环境已关闭'))
    const game = live.active.includes('rf4_x64')
    ask(
      tr('关闭环境 · ') + w.name,
      (game
        ? note(tr('请先在游戏内保存进度。Hub 会请求游戏正常退出，等待退出确认后才会停止服务。'), 'warning')
        : '') + hint(tr('关闭此环境的登录器、控制中心和本地服务，释放共享资源。Hub 将保持打开。')),
      tr('关闭环境'),
      () => run('stop', { id }, () => toast(w.name + tr(' 已关闭'))),
      true
    )
  },
  admin: id => post('admin', { id }),
  focus: id => post('focus', { id }),
  controller: id =>
    run('controller', { id }, info => {
      const w = world(id)
      const labels = { gameserver: tr('游戏服务'), gateway: tr('登录网关'), admin: tr('管理后台') }
      const states = {
        running: tr('运行中'),
        starting: tr('启动中'),
        failed: tr('启动失败'),
        backoff: tr('等待重启'),
        stopped: tr('已停止'),
        unknown: tr('待确认'),
      }
      const details = info.services
        .map(p =>
          panel(
            labels[p.name] +
              '　' +
              tag(states[p.state], p.state === 'running' ? 'good' : p.state === 'failed' ? 'bad' : 'warm'),
            (p.pid > 0 ? 'PID ' + p.pid + '　·　' : '') +
              tr('运行 ') +
              (p.seconds >= 60 ? Math.floor(p.seconds / 60) + tr(' 分钟') : p.seconds + tr(' 秒')) +
              tr('　·　重启 ') +
              p.restarts +
              tr(' 次'),
            '',
            p.name === 'gateway' ? 'bridge' : p.name === 'admin' ? 'journal' : 'beacon'
          )
        )
        .join('')
      popup(
        tr('服务状态 · ') + w.name,
        '<div class="row"><strong>' +
          tr('本机服务 · ') +
          info.services.filter(p => p.state === 'running').length +
          '/3</strong>' +
          plain(tr('刷新状态'), 'controller', id, 'refresh') +
          '</div>' +
          (details || hint(tr('控制中心正在读取服务列表。'))) +
          detailBox(
            tr('连接信息'),
            group(
              line(
                tr('客户端'),
                channelName(base(w.setup.baseId)) + ' · ' + esc(base(w.setup.baseId).version)
              ) +
                line(
                  tr('启动路径'),
                  info.pathMatches ? tag(tr('与当前环境一致')) : tag(tr('指向其他目录'), 'bad')
                ) +
                line(tr('区域'), info.regionMatches ? esc(w.setup.region) : tag(tr('区域不符'), 'bad'))
            )
          ) +
          (info.hasError ? note(tr('控制中心报告了异常，请查看服务端日志。'), 'warning') : ''),
        stopButton(w) +
          button(tr('控制中心'), 'focus', id, '', 'external') +
          (info.adminReady && info.pathMatches && info.regionMatches
            ? hot(tr('打开管理后台'), 'admin', id, 'server')
            : info.pathMatches && info.regionMatches
              ? hot(tr('启动服务'), 'start', id, 'play')
              : '')
      )
    }),
  focusLogin: id => post('focusLogin', { id }),
  login: id => run('login', { id }, () => go('home', id)),
  start: id =>
    run('start', { id }, state => {
      go('home', id)
      if (state.status !== 'joining' && state.status !== 'game')
        popup(
          tr('服务仍在准备中'),
          hint(tr('可以打开 OFCL 控制中心检查进度。就绪后，首页会显示打开登录器的按钮。')),
          cancel() + button(tr('打开控制中心'), 'focus', id)
        )
      else toast(tr('已打开 OFCL，请在登录器中继续。'))
    }),
  blocked: id =>
    popup(
      tr('请先释放当前服务'),
      (live.worldId
        ? hint('“' + world(live.worldId)?.name + tr('”仍在运行。请先关闭该环境再切换。'))
        : hint(tr('其他游戏或本机服务仍在运行。请先保存并退出原环境，Hub 会自动重新检查。'))) +
        (live.conflicts.length ? detailBox(tr('查看占用的本机端口'), esc(live.conflicts.join(' · '))) : ''),
      cancel() + (live.worldId ? stopButton(world(live.worldId)) : '') + hot(tr('重新检查'), 'recheck', id)
    ),
  recheck: async id => {
    await reload()
    dlg.close()
    draw()
    if (live.busy) actions.blocked(id)
    else toast(tr('占用已解除，可以启动。'))
  },
  switchRoot: async mode => {
    const beside = mode === 'beside'
    const path = beside ? model.beside : await pick('folder')
    if (!path) return
    ask(
      tr('切换资料库'),
      hint(path) +
        note(
          (beside
            ? tr('打开或创建 Hub 旁的 Library。')
            : tr('选择已有资料库，或在此位置新建 RF4 Hub Library。')) +
            tr('切换只改变当前 Hub 的位置设置，原文件和存档留在原处。')
        ),
      tr('切换'),
      async () => {
        await post('switchRoot', { path, beside })
        await reload()
        draft = null
        ui.pick = null
        ui.plan = null
        retry = null
        go('home', latest()?.id || '')
      }
    )
  },
})
