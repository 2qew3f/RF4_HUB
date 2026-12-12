'use strict'
function sides(m) {
  return m.client && m.server ? tr('双端') : m.client ? tr('客户端') : tr('服务端')
}
function modRow(p, slot) {
  const m = p.mod
  const summary = slot
    ? '　' + tag(slot.enabled ? tr('已启用') : tr('已停用'), slot.enabled ? 'good' : 'neutral')
    : ''
  const extra = db.preferences.advanced ? '<br>' + esc(m.id) + ' · ' + esc(p.digest.slice(0, 12)) : ''
  return panel(
    esc(m.name) + '　' + tag(sides(m), 'neutral') + summary,
    esc(m.version) + ' · ' + bytes(p.bytes) + extra,
    plain(tr('详情'), 'modInfo', p.id) +
      (slot
        ? button(slot.enabled ? tr('停用') : tr('启用'), 'toggle', p.id) +
          plain(tr('移除'), 'removeMod', p.id)
        : button(referenceList(p.id).length ? tr('查看引用') : tr('清理'), 'modRefs', p.id)),
    'tackle'
  )
}
function installed(w) {
  return (
    bar(
      tr('环境 MOD · ') + counts(w.setup) + tr(' 个已启用'),
      hot(w.setup.mods.length ? tr('调整 MOD') : tr('添加 MOD'), 'selectMods', w.id, 'plus')
    ) +
    (w.setup.mods.map(s => modRow(pkg(s.packageId), s)).join('') ||
      empty(
        tr('还没有添加 MOD'),
        tr('可以直接从社区或本地储备中选择。确认搭配后，Hub 会准备所需组件。'),
        '',
        'tackle'
      ))
  )
}
const catalogSide = m => {
  const client = m.sides.includes('client'),
    server = m.sides.some(x => x.startsWith('server'))
  return client && server ? tr('双端') : server ? tr('服务端') : tr('客户端')
}
const edition = enhanced => (enhanced ? tr('MOD 增强版') : tr('纯净版'))
const clientTitle = s => edition(!!s.frameworkId)
const dualTitle = s => tr('客户端 · ') + clientTitle(s) + tr('　 /　 服务端 · ') + edition(mode(s) >= 2)
const catalogPacks = m => findPack('mod').filter(p => p.mod.id === m.id)
const getListing = id => db.community.find(m => m.id === id)
const sampleFor = id => model.bundledMods?.[id]
function reserveSample(id) {
  const asset = sampleFor(id)
  if (!asset) return toast(tr('名录已变化，请刷新页面。'))
  return run('acquireMod', { id, asset }, p => toast(tr('已加入本地储备 · ') + p.mod.name))
}
function catalogCard(m, w, choosing = false) {
  const sample = sampleFor(m.id)
  const infoAction = choosing ? 'draftListing' : 'catalogInfo'
  const local = catalogPacks(m)
  const exact = local.find(p => p.version === m.version)
  const slot = w?.setup.mods.find(x => pkg(x.packageId).mod.id === m.id)
  const activePack = slot && pkg(slot.packageId)
  const side = catalogSide(m),
    locked = w?.setup.keepPureServer && side !== tr('客户端')
  const state = slot
    ? tag(
        (slot.enabled ? tr('已启用 ') : tr('已停用 ')) + activePack.version,
        slot.enabled ? 'good' : 'neutral'
      )
    : exact
      ? tag(tr('已获取'))
      : local.length
        ? tag(tr('本地 ') + local[0].version, 'neutral')
        : ''
  const caption = locked
    ? tr('服务端已锁定 · 可建副本')
    : side === tr('客户端')
      ? tr('可配纯净版服务端')
      : tr('需要服务端 MOD 增强版')
  const art =
    side === tr('双端')
      ? 'bridge'
      : side === tr('服务端')
        ? 'beacon'
        : m.categories?.includes('ui')
          ? 'lantern'
          : 'journal'
  const cta = choosing
    ? hot(tr('加入搭配'), 'draftPick', m.id, 'plus')
    : exact
      ? button(tr('本地详情'), 'modInfo', exact.id)
      : sample
        ? hot(tr('加入储备'), 'reserveSample', m.id, 'plus')
        : hot(local.length ? tr('下载此版本') : tr('下载'), infoAction, m.id, 'download')
  return (
    '<article class="modCard art ' +
    art +
    '"><div class="row"><span class="line">' +
    tag(side, 'neutral') +
    (sample ? tag(tr('随附示例'), 'neutral') : '') +
    '<small>' +
    esc(m.version) +
    '</small></span>' +
    state +
    '</div><h3>' +
    esc(m.name) +
    '</h3><small>' +
    esc(m.author) +
    '</small><p>' +
    esc(m.description) +
    '</p><div class="catalogFoot"><small>' +
    esc(caption) +
    '</small><div class="actions">' +
    plain(tr('详情'), infoAction, m.id) +
    cta +
    '</div></div></article>'
  )
}
function modRows() {
  const q = ui.search.trim().toLowerCase()
  const filter = (m, side) =>
    [m.name, m.id, m.author, m.description, ...(m.categories || [])].join(' ').toLowerCase().includes(q) &&
    (ui.side === 'all' || tr(ui.side) === side)
  if (ui.mods === 'community') {
    const rows = db.community.filter(m => filter(m, catalogSide(m)))
    return rows.length
      ? '<div class="catalogGrid">' + rows.map(m => catalogCard(m, null)).join('') + '</div>'
      : empty(
          tr('没有匹配的社区条目'),
          tr('试试其他关键词，或刷新社区名录。'),
          button(tr('刷新名录'), 'refreshCommunity')
        )
  }
  const local = findPack('mod').filter(p => filter(p.mod, sides(p.mod)))
  return (
    local.map(p => modRow(p)).join('') ||
    empty(
      tr('没有匹配的本地资源'),
      tr('在社区获取 MOD，或导入作者发布的 ZIP 和目录。'),
      button(tr('探索社区'), 'modTab', 'community'),
      'tackle'
    )
  )
}
pages.mods = () => {
  const key = ui.mods
  const header = tabs(
    'modTab',
    [
      ['community', tr('探索社区 · ') + db.community.length],
      ['local', tr('本地储备 · ') + findPack('mod').length],
    ],
    key
  )
  const community = key === 'community'
  return (
    header +
    '<div class="catalogTools">' +
    input('search', tr('搜索 MOD'), ui.search, tr('名称、作者或功能')) +
    select(
      'side',
      tr('运行位置'),
      [['all', tr('全部')], ...['客户端', '服务端', '双端'].map(x => [x, tr(x)])],
      ui.side
    ) +
    '<div class="actions">' +
    (community ? button(tr('刷新名录'), 'refreshCommunity', '', 'refresh') : '') +
    '</div></div>' +
    (community
      ? '<p class="hint">' +
        (db.catalogTime ? tr('更新于 ') + time(db.catalogTime) : tr('随附社区名录')) +
        (tr('　·　随附示例可离线加入储备，在「我的环境 → 环境配置」中启用。') + '</p>')
      : hint(tr('本地包可供多个环境复用，在「我的环境 → 环境配置」中选择和启用。'))) +
    '<section id="modList">' +
    modRows() +
    '</section>'
  )
}
function showListing(id, after, back) {
  const m = getListing(id)
  const sample = sampleFor(id)
  const exact = catalogPacks(m).find(p => p.version === m.version)
  const detail =
    hint(m.description) +
    group(
      line(tr('作者'), esc(m.author)) +
        line(tr('版本'), esc(m.version)) +
        line(tr('运行位置'), catalogSide(m)) +
        line(tr('接口版本'), esc(m.apiVersion)) +
        line(
          tr('本地版本'),
          esc(
            catalogPacks(m)
              .map(x => x.version)
              .join('、') || tr('尚未获取')
          )
        )
    )
  const done = p => {
    if (after) return after(p)
    ui.search = ''
    actions.modTab('local')
    toast(tr('已存入本地储备 · ') + p.mod.name)
  }
  actions.backListing = back || actions.close
  actions.importListing = () => importModPrompt(done, () => showListing(id, after, back))
  const footer =
    plain(tr('返回'), 'backListing') +
    link(tr('作者仓库'), 'community', id) +
    button(tr('导入本地包'), 'importListing')
  actions.findAssets = () =>
    run('modAssets', { id }, list => {
      actions.confirmAsset = index => {
        const asset = list[Number(index)]
        ask(
          tr('获取 ') + m.name,
          hint(m.repo) +
            group(
              line(tr('发布标签'), esc(asset.tag)) +
                line(tr('压缩包'), esc(asset.name)) +
                line(tr('下载大小'), bytes(asset.bytes))
            ) +
            detailBox(tr('校验信息'), hint('SHA-256: ' + asset.sha256)) +
            note(tr('MOD 可能包含本地程序。确认发布者和版本后，Hub 将下载并校验，不会立即启用。')),
          tr('下载并校验'),
          () => run('acquireMod', { id, asset }, done)
        )
      }
      popup(
        m.name,
        detail +
          (list.length
            ? list
                .map((a, i) =>
                  panel(esc(a.name), esc(a.tag) + ' · ' + bytes(a.bytes), hot(tr('获取'), 'confirmAsset', i))
                )
                .join('')
            : note(tr('没有找到对应版本且提供校验值的 ZIP。可查看作者仓库，获取后从本地导入。'))),
        footer,
        true
      )
    })
  popup(
    m.name,
    detail +
      hint(m.repo) +
      (sample
        ? note(
            tr('Hub 随附的社区示例，按 OFCM 源码 ') +
              sample.bundledCommit.slice(0, 7) +
              tr(' 编译。加入本地储备后，可在环境配置中启用。')
          ) +
          detailBox(
            tr('来源与校验'),
            line(tr('随附包'), esc(sample.name)) +
              line(tr('大小'), bytes(sample.bytes)) +
              line(tr('提交'), esc(sample.bundledCommit)) +
              line('SHA-256', esc(sample.sha256))
          )
        : ''),
    footer +
      (after
        ? hot(tr('加入搭配'), 'draftPick', id, 'plus')
        : sample
          ? exact
            ? button(tr('本地详情'), 'modInfo', exact.id)
            : hot(tr('加入储备'), 'reserveSample', id, 'plus')
          : hot(tr('查找发布包'), 'findAssets', '', 'download')),
    true
  )
}
// Preserve dependent slots and their settings. The preview lists each deactivation.
function disableDependents(slots, ids) {
  const off = new Set(ids.map(x => x.toLowerCase()))
  let changed = true
  while (changed) {
    changed = false
    for (const slot of slots) {
      const mod = pkg(slot.packageId).mod
      if (slot.enabled && mod.dependencies.some(dep => off.has(dep.toLowerCase()))) {
        slot.enabled = false
        off.add(mod.id.toLowerCase())
        changed = true
      }
    }
  }
}
async function modChange(p, method, settings) {
  const w = world()
  const s = structuredClone(w.setup)
  const current = s.mods.find(x => x.packageId === p.id)
  if (method === 'remove') s.mods = s.mods.filter(x => x !== current)
  else if (method === 'toggle') current.enabled = !current.enabled
  else if (method === 'settings') current.settings = settings
  if (method === 'remove' || (method === 'toggle' && !current.enabled)) disableDependents(s.mods, [p.mod.id])
  if (method === 'toggle' && current.enabled && missingSupport(s)) {
    if (!canPlayLocal(w)) return actions.standaloneCopy(w.id)
    draft = { id: w.id, setup: structuredClone(w.setup), name: w.name }
    return chooseDraftMods(s.mods)
  }
  draft = { id: w.id, setup: s, name: w.name, modAction: true }
  await previewSetup()
}
function supportNeeds(s) {
  const enabled = s.mods.filter(x => x.enabled).map(x => pkg(x.packageId).mod)
  return { enabled, client: enabled.some(m => m.client || m.required), server: enabled.some(m => m.server) }
}
function missingSupport(s) {
  const { client, server } = supportNeeds(s)
  return (client && !s.frameworkId) || (server && pkg(s.serverId).kind !== 'enhanced')
}
function matchMods(s) {
  const version = base(s.baseId).version
  const { client, server, enabled } = supportNeeds(s)
  const issues = []
  const ids = new Set(enabled.map(m => m.id.toLowerCase()))
  if (ids.size !== enabled.length) issues.push(tr('同一个 MOD 只能选一个版本。'))
  for (const m of enabled) {
    if (m.nativePatch) issues.push(m.name + tr(' 需要修改原始场景，不能在共享环境使用。'))
    if (m.apiVersion !== model.ofcm.api)
      issues.push(m.name + tr(' 需要 MOD 接口 ') + m.apiVersion + tr('，当前支持 ') + model.ofcm.api + '。')
    if (!['*', version].includes(m.gameVersion))
      issues.push(m.name + tr(' 适配游戏 ') + m.gameVersion + tr('，当前为 ') + version + '。')
    for (const id of m.dependencies)
      if (!ids.has(id.toLowerCase())) issues.push(m.name + tr(' 还需要选中 ') + id + '。')
  }
  if (client && !s.frameworkId) s.frameworkId = findPack('framework', version)[0]?.id || '@client'
  if (server && pkg(s.serverId).kind !== 'enhanced') {
    const tag = pkg(s.serverId).version
    s.serverId = findPack('enhanced', version).find(p => p.version.split('+')[0] === tag)?.id || '@enhanced'
  }
  const needsServer = s.serverId === '@enhanced'
  const needsClient = s.frameworkId === '@client'
  const badge = (needed, missing) =>
    !needed ? tag(tr('无需准备'), 'neutral') : missing ? tag(tr('待准备'), 'warm') : tag(tr('已就绪'))
  const report =
    group(
      line(
        tr('客户端'),
        needsClient ? badge(true, true) : tag(clientTitle(s), s.frameworkId ? 'good' : 'neutral')
      ) +
        line(
          tr('服务端'),
          needsServer ? badge(true, true) : tag(edition(mode(s) >= 2), mode(s) >= 2 ? 'good' : 'neutral')
        )
    ) +
    (issues.length
      ? note(issues.map(esc).join('<br>'), 'warning')
      : needsClient || needsServer
        ? hint(tr('确认创建或应用时，Hub 会自动准备所需组件。'))
        : '')
  return { report, issues }
}
function chooseDraftMods(preselected = draft.setup.mods, view = 'local') {
  const d = draft,
    items = [
      ...findPack('mod'),
      ...preselected.filter(x => x.packageId.startsWith('@mod:')).map(x => pkg(x.packageId)),
    ],
    defaults = d.components || { serverId: d.setup.serverId, frameworkId: d.setup.frameworkId }
  const s = structuredClone(d.setup)
  s.mods = structuredClone(preselected)
  const previous = id => preselected.find(x => x.packageId === id)
  const back = () => chooseDraftMods(s.mods, view)
  const add = p => {
    const rest = s.mods.filter(x => pkg(x.packageId).mod.id !== p.mod.id)
    chooseDraftMods([...rest, { packageId: p.id, enabled: true }])
  }
  actions.draftPick = id => {
    const m = getListing(id)
    add(catalogPacks(m).find(p => p.version === m.version) || pkg('@mod:' + id))
  }
  actions.chooserTab = key => chooseDraftMods(s.mods, key)
  actions.draftListing = id => showListing(id, add, back)
  actions.addDraftMod = () => importModPrompt(add, back)
  const options = items
    .map((p, i) =>
      tick(
        'chooseMod' + i,
        p.mod.name +
          ' ' +
          p.version +
          '　·　' +
          sides(p.mod) +
          (p.id.startsWith('@') ? (sampleFor(p.mod.id) ? tr(' · 随附示例') : tr(' · 确认后下载')) : '') +
          (previous(p.id)?.enabled === false ? tr('（保留停用）') : ''),
        !!previous(p.id)
      )
    )
    .join('')
  const listing = db.community.map(m => catalogCard(m, d.id ? world(d.id) : null, true)).join('')

  if (!items.length) view = 'community'
  popup(
    tr('选择 MOD · ') + d.name,
    '<div class="row">' +
      tabs(
        'chooserTab',
        [
          ['community', tr('探索社区 · ') + db.community.length],
          ['local', tr('本地储备 · ') + items.length],
        ],
        view
      ) +
      button(tr('导入本地包'), 'addDraftMod', '', '', 'plus') +
      '</div>' +
      '<div id="choices">' +
      (view === 'local' ? group(options) : '<div class="catalogGrid compactCards">' + listing + '</div>') +
      '</div><div id="supportReport" aria-live="polite"></div>',
    plain(d.id ? tr('取消') : tr('返回修改'), d.id ? 'close' : 'draftBack') +
      '<div class="actions" id="matchActions"></div>',
    true
  )
  function update() {
    if (view === 'local')
      s.mods = items.flatMap((p, i) =>
        $('chooseMod' + i).checked ? [previous(p.id) || { packageId: p.id, enabled: true }] : []
      )
    if (d.id) {
      const removed = world(d.id)
        .setup.mods.filter(x => x.enabled)
        .map(x => pkg(x.packageId).mod.id)
        .filter(id => !s.mods.some(x => pkg(x.packageId).mod.id === id))
      if (removed.length) {
        s.mods = structuredClone(s.mods)
        disableDependents(s.mods, removed)
        s.mods = s.mods.filter(x => x.enabled || !x.packageId.startsWith('@'))
      }
    }
    Object.assign(s, defaults)
    const { report, issues } = matchMods(s)
    const disabled = s.mods.filter(x => !x.enabled && previous(x.packageId)?.enabled !== false)
    const changed = d.id && (s.serverId !== d.setup.serverId || s.frameworkId !== d.setup.frameworkId)
    const protectedServer = s.keepPureServer && supportNeeds(s).server
    const forceCopy =
      protectedServer ||
      (d.id && pkg(s.serverId).version.split('+')[0] !== pkg(d.setup.serverId).version.split('+')[0])
    const copyChoice = changed && !forceCopy
    $('supportReport').innerHTML =
      (s.mods.length ? report : hint(tr('选择需要的 MOD，Hub 会匹配客户端和服务端版本。'))) +
      (disabled.length
        ? note(tr('同时停用：') + disabled.map(x => esc(pkg(x.packageId).mod.name)).join('、'), 'warning')
        : '') +
      (forceCopy
        ? note(
            protectedServer
              ? tr('已锁定纯净版服务端。请创建增强副本，或返回设置解除锁定。')
              : tr('服务端版本不同，需要创建独立副本。'),
            'warning'
          )
        : copyChoice
          ? tick('copyTarget', tr('另建副本，保留原环境'), false)
          : '')
    $('matchActions').innerHTML =
      protectedServer && !d.id
        ? tag(tr('请先解除锁定'), 'warm')
        : issues.length
          ? tag(tr('请调整选择'), 'warm')
          : hot(
              forceCopy ? tr('创建增强副本') : d.id ? tr('下一步') : tr('确认选择'),
              'useMatch',
              '',
              'check'
            )
    actions.useMatch = () => {
      if (issues.length || (protectedServer && !d.id)) return
      if (forceCopy || $('copyTarget')?.checked)
        return compose({
          source: d.id,
          components: defaults,
          name: newName(d.name.slice(0, 28) + tr(' · 增强副本')),
          cover: world(d.id).cover,
          setup: { ...s, keepPureServer: false },
        })
      d.components = defaults
      d.setup = s
      if (d.id) return previewSetup()
      editDraft()
    }
  }
  $('choices').onchange = event => {
    const clicked = event.target
    if (clicked.checked && clicked.id.startsWith('chooseMod')) {
      const selected = items[Number(clicked.id.slice(9))]
      items.forEach((p, i) => {
        if (p.id !== selected.id && p.mod.id === selected.mod.id) $('chooseMod' + i).checked = false
      })
      const seen = new Set()
      function include(m) {
        if (seen.has(m.id)) return
        seen.add(m.id)
        for (const dep of m.dependencies) {
          const matches = items.map((p, i) => (p.mod.id === dep ? i : -1)).filter(i => i >= 0)
          if (matches.length !== 1) continue
          const i = matches[0]
          $('chooseMod' + i).checked = true
          if (previous(items[i].id)?.enabled === false)
            preselected = preselected.map(x => (x.packageId === items[i].id ? { ...x, enabled: true } : x))
          include(items[i].mod)
        }
      }
      include(selected.mod)
    }
    update()
  }
  update()
}
function importModPrompt(after, back) {
  actions.importBack = back || actions.close
  actions.importMod = async kind => {
    const path = await pick(kind)
    if (path) await run('mod', { path }, after)
  }
  popup(
    tr('导入本地 MOD'),
    hint(tr('收录后可以选择要启用的 MOD。')) +
      note(tr('MOD 可以在本机运行代码。请核对作者和文件来源。'), 'warning'),
    plain(tr('返回'), 'importBack') +
      button(tr('选择目录'), 'importMod', 'folder') +
      hot(tr('选择 ZIP 或 mod.json'), 'importMod', 'mod')
  )
}
function modInfo(id) {
  const p = pkg(id),
    m = p.mod
  const slot = ui.page === 'world' && world()?.setup.mods.find(x => x.packageId === id)
  const fields = Object.keys(m.settings || {})
  const settings =
    slot && fields.length
      ? bar(tr('作者公开设置')) +
        fields.map((key, i) => input('setting' + i, key, slot.settings?.[key] ?? m.settings[key])).join('')
      : ''
  popup(
    m.name,
    group(
      line(tr('版本'), esc(m.version)) +
        line(tr('运行端'), sides(m)) +
        line(tr('依赖'), esc(m.dependencies.join('、') || tr('无'))) +
        line(tr('游戏'), esc(m.gameVersion)) +
        line(tr('MOD 接口'), esc(m.apiVersion)) +
        (m.clientBundle ? line(tr('配套内容'), tr('客户端插件与工具')) : '')
    ) +
      detailBox(
        tr('清单与来源'),
        line(tr('标识'), esc(m.id)) +
          line(tr('来源'), p.source?.startsWith('https:') ? esc(p.source) : tr('本地导入')) +
          line(tr('目录摘要'), esc(p.digest)) +
          line(tr('文件'), esc(m.entryFiles.join('、'))) +
          line(tr('声明能力'), esc(m.capabilities.join('、') || tr('无')))
      ) +
      settings,
    (slot ? '' : plain(tr('引用与清理'), 'modRefs', id)) +
      (settings ? hot(tr('预览设置'), 'modSettings', id) : button(tr('关闭'), 'close'))
  )
}
function planResult(result) {
  const p = result.plan
  ui.plan = p
  if (result.missing.length) {
    popup(
      tr('方案还缺少组件'),
      group(result.missing.map(hint).join('')) +
        note(tr('按名称、版本和内容摘要匹配。导入缺少的包后可从「我的环境」重新检查。')),
      button(tr('打开资料库'), 'lib', 'base') + hot(tr('导入本地包'), 'pickMod')
    )
    return
  }
  ui.plan = null
  compose({ setup: result.setup, plan: true, name: newName(tr('导入的搭配')) })
}
Object.assign(actions, {
  draftMods: () => {
    readDraft(false)
    chooseDraftMods()
  },
  selectMods: id => {
    const w = world(id)
    draft = { id, setup: structuredClone(w.setup), name: w.name }
    chooseDraftMods()
  },
  browseMods: () => {
    ui.mods = 'community'
    ui.side = 'all'
    ui.search = ''
    go('mods')
  },
  reserveSample,
  catalogInfo: id => showListing(id),
  pickMod: () =>
    importModPrompt(() => {
      ui.mods = 'local'
      ui.side = 'all'
      go('mods')
    }),
  modTab: key => {
    ui.mods = key
    ui.side = 'all'
    ui.search = ''
    draw()
  },
  modInfo,
  modRefs: id => (referenceList(id).length ? actions.refs(id) : actions.release(id)),

  toggle: id => modChange(pkg(id), 'toggle'),
  removeMod: id => modChange(pkg(id), 'remove'),
  modSettings: id =>
    modChange(
      pkg(id),
      'settings',
      Object.fromEntries(Object.keys(pkg(id).mod.settings).map((k, i) => [k, $('setting' + i).value]))
    ),
  refreshCommunity: () => run('community'),
  readPlan: async () => {
    const path = await pick('plan')
    if (path) planResult(await post('readPlan', { path }))
  },
  retryPlan: async () => planResult(await post('resolve', { profile: ui.plan })),
})
