'use strict'

// Keep the source identity separate from the destination setup, including for deleted worlds.
function transferPage() {
  const sources = new Map(db.worlds.map(w => [w.id, w.name]))
  for (const b of db.backups) if (!sources.has(b.worldId)) sources.set(b.worldId, b.name + tr(' · 仅备份'))
  const eligible = [...sources].filter(
    ([id]) => model.saveIds.includes(id) || db.backups.some(b => b.worldId === id)
  )
  const state = (ui.transfer ||= {})
  if (!eligible.length)
    return empty(
      tr('还没有可迁移的进度'),
      tr('首次游玩后，或已有存档备份时，即可迁移全部角色。'),
      button(tr('我的环境'), 'nav', 'worlds'),
      'journal'
    )
  if (!eligible.some(([id]) => id === state.source)) {
    state.source = eligible.find(([id]) => id === ui.id)?.[0] || eligible[0][0]
    state.backup = ''
  }
  const options = db.backups
    .filter(b => b.worldId === state.source)
    .reverse()
    .map(b => [b.id, backupTime(b) + ' · ' + serverTitle(pkg(b.setup.serverId)) + ' · ' + bytes(b.bytes)])
  if (model.saveIds.includes(state.source)) options.unshift(['', tr('当前存档')])
  if (!options.some(([id]) => id === state.backup)) state.backup = options[0][0]
  const src = state.backup ? db.backups.find(b => b.id === state.backup) : world(state.source)
  const targets = active().filter(w => w.id !== state.source)
  if (!targets.some(w => w.id === state.target)) {
    state.target = targets[0]?.id || ''
    state.mode = 'sql'
    state.pair = null
    state.name = null
  }
  const dst = targets.find(w => w.id === state.target)
  if (dst) state.name ??= newName(dst.name.slice(0, 26) + tr(' · 迁移副本'))
  const version = w => esc(serverTitle(pkg(w.setup.serverId)) + ' · RF4 ' + base(w.setup.baseId).version)
  const occupied = live.worldId && [state.source, state.target].includes(live.worldId)
  const choice = (key, title, desc) =>
    '<label><input type="radio" name="migrationMode" value="' +
    key +
    '" ' +
    (state.mode === key ? 'checked' : '') +
    '><span><strong>' +
    title +
    '</strong><br>' +
    desc +
    '</span></label>'
  return (
    bar(tr('存档迁移')) +
    hint(tr('选择来源进度和目标环境。迁移前请先停服，来源存档始终保留。')) +
    transferLayout('<section class="panel">' +
    '<h3>' +
    icon('saves') +
    (tr('迁移来源') + '</h3>') +
    select('transferSource', tr('来源环境'), eligible, state.source) +
    select('transferBackup', tr('迁移进度'), options, state.backup) +
    '<small>' +
    version(src) +
    '</small></section>', '<section class="panel">' +
    '<h3>' +
    icon('arrow') +
    (tr('迁移目标') + '</h3>') +
    (dst
      ? select(
          'transferTarget',
          tr('目标环境'),
          targets.map(w => [w.id, w.name]),
          dst.id
        ) +
        '<small>' +
        version(dst) +
        '</small>' +
        hint(
          (model.saveIds.includes(dst.id) ? tr('已有存档') : tr('尚无存档')) +
            ' · ' +
            kinds[mode(dst.setup)] +
            ' · ' +
            counts(dst.setup) +
            tr(' 个 MOD')
        )
      : hint(tr('需要另一个未归档的环境。')) + button(tr('新建环境'), 'new', '', '', 'plus')) +
    '</section>') +
    (!dst
      ? ''
      : '<fieldset class="storageChoices migrationModes"><legend>' +
        tr('迁移方式') +
        '</legend>' +
        choice('sql', tr('按 SQL 迁入'), tr('更新目标角色的基础进度，保留其他玩家和环境。')) +
        choice('replace', tr('整服替换'), tr('替换所有玩家、账号和服内设置，保留目标搭配。')) +
        choice('copy', tr('新建环境副本'), tr('额外占用客户端和服务端空间，保留两个原环境。')) +
        '</fieldset>' +
        (state.mode === 'sql'
          ? playerFields(state)
          : state.mode === 'replace'
            ? note(tr('将替换「') + esc(dst.name) + tr('」的整服数据，其他玩家也会受到影响。'), 'warning')
            : input('transferName', tr('新副本名称'), state.name)) +
        (occupied
          ? note(tr('请先关闭来源和目标环境。'), 'warning') + stopButton(world(live.worldId))
          : state.mode === 'sql' && !state.pair
            ? model.saveIds.includes(dst.id)
              ? hot(tr('读取并选择角色'), 'transferPlayers', '', 'arrow')
              : hint(tr('请先在目标环境创建角色，或选择整服替换。'))
            : '<div class="row"><small>' +
              tr('仅在临时副本中检查，不会启动游戏。') +
              '</small>' +
              hot(tr('检查兼容性'), 'previewTransfer', '', 'check') +
              '</div>'))
  )
}

const playerName = p => p.name + ' · UID ' + p.id + ' · Lv.' + p.level
function playerFields(s) {
  const options = a => a.map(p => [p.id, p.id ? playerName(p) : p.name])
  return (
    hint(
      tr(
        '按角色替换等级、经验、星级、技能、成就、计数、资格、地点权限与状态。保留账号、背包、装备、鱼护和 MOD 数据。'
      )
    ) +
    (s.pair
      ? '<div class="grid split">' +
        select('fromUid', tr('来源角色'), options(s.pair.sources), s.fromUid) +
        select('toUid', tr('目标角色'), options(s.pair.targets), s.toUid) +
        '</div>' +
        tick('money', tr('同时替换银币、金币和银行余额'), s.money)
      : '')
  )
}
actions.transferPlayers = () =>
  run('transferPlayers', { transfer: transferRequest() }, pair => {
    const first = rows => (rows.length === 1 ? rows[0].id : '')
    for (const rows of [pair.sources, pair.targets])
      if (rows.length > 1) rows.unshift({ id: '', name: tr('请选择角色') })
    Object.assign(ui.transfer, {
      pair,
      fromUid: first(pair.sources),
      toUid: first(pair.targets),
      money: false,
    })
    draw()
    $('fromUid').focus()
  })

function spaceLines(p) {
  return (
    (p.clientBytes ? line(tr('副本 · 客户端独立文件'), bytes(p.clientBytes)) : '') +
    (p.serverBytes ? line(tr('副本 · 服务端'), bytes(p.serverBytes)) : '') +
    (p.modBytes ? line(tr('副本 · MOD 与组件'), bytes(p.modBytes)) : '') +
    line(tr('写入存档'), bytes(p.bytes)) +
    (p.backupBytes ? line(tr('自动备份'), bytes(p.backupBytes)) : '') +
    (p.replacedBytes ? line(tr('替换旧存档'), '− ' + bytes(p.replacedBytes)) : '') +
    line(tr('预计净增空间'), '<strong>' + bytes(p.additional) + '</strong>')
  )
}
function transferRequest() {
  const s = ui.transfer
  return {
    source: s.source,
    backup: s.backup,
    target: s.target,
    mode: s.mode,
    fromUid: s.fromUid || '',
    toUid: s.toUid || '',
    money: !!s.money,
    name: s.mode === 'copy' ? s.name.trim() : '',
  }
}
document.addEventListener('input', e => {
  if (e.target.id === 'transferConfirm') e.target.setCustomValidity('')
  if (e.target.id === 'transferName') ui.transfer.name = e.target.value
})
document.addEventListener('change', e => {
  const el = e.target
  if (!ui.transfer || ui.page !== 'saves' || ui.saveScope !== 'transfer') return
  if (el.id === 'transferSource') ui.transfer = { source: el.value }
  else if (el.id === 'transferBackup')
    Object.assign(ui.transfer, { backup: el.value, pair: null, money: false })
  else if (el.id === 'transferTarget')
    Object.assign(ui.transfer, { target: el.value, name: null, mode: 'sql', pair: null, money: false })
  else if (el.name === 'migrationMode') ui.transfer.mode = el.value
  else if (['fromUid', 'toUid', 'money'].includes(el.id)) {
    ui.transfer[el.id] = el.type === 'checkbox' ? el.checked : el.value
    return
  } else return
  draw()
  const next = el.id ? $(el.id) : document.querySelector('input[name=migrationMode]:checked')
  next?.focus({ preventScroll: true })
})

actions.previewTransfer = () => {
  const transfer = transferRequest()
  const { source, backup, target, mode, name } = transfer
  const overwrite = mode !== 'copy',
    sql = mode === 'sql'
  if (sql && (!transfer.fromUid || !transfer.toUid)) return toast(tr('请选择来源角色和目标角色'))
  const dest = world(target)
  const saved = db.backups.find(b => b.id === backup)
  const origin = saved || world(source)
  return run('previewTransfer', { transfer }, p => {
    const overlay = p.removed
      ? tr('排除 ') + p.removed + tr(' 张扩展表及其私有数据')
      : p.keepOverlay
        ? tr('保留兼容的服务端 MOD 数据')
        : tr('迁移基础进度')
    popup(
      sql ? tr('角色迁入预览') : tr('整服迁移预览'),
      group(
        line(tr('来源'), esc(origin.name) + (saved ? ' · ' + backupTime(saved) : tr(' · 当前存档'))) +
          line(
            tr('迁移到'),
            esc(overwrite ? dest.name : name) +
              ' · ' +
              (sql ? tr('按 SQL 迁入') : overwrite ? tr('整服替换') : tr('新建环境'))
          ) +
          line(
            tr('服务端'),
            esc(serverTitle(pkg(origin.setup.serverId)) + ' → ' + serverTitle(pkg(dest.setup.serverId)))
          ) +
          (sql
            ? line(tr('来源角色'), esc(playerName(p.from))) +
              line(tr('目标角色'), esc(playerName(p.to))) +
              line(tr('货币'), transfer.money ? tr('替换') : tr('原样保留'))
            : line(
                tr('玩家身份'),
                p.players +
                  tr(' 个角色 · ') +
                  p.accounts +
                  tr(' 个登录账号') +
                  (p.hasMap ? tr(' · 含旧版身份映射') : '')
              ) +
              line(
                tr('目标原有角色'),
                p.targetPlayers + tr(' 个 · ') + (overwrite ? tr('将替换') : tr('原样保留'))
              ) +
              line(
                tr('目标版本试迁移'),
                tag((p.upgrade ? tr('升级通过') : tr('通过')) + ' · ' + p.tables + tr(' 张表'))
              )) +
          spaceLines(p)
      ) +
        (sql
          ? note(tr('只替换所选角色的基础进度。自动备份目标存档，保留其他角色和目标账号。'))
          : note(
              overlay +
                (p.skipped ? tr('。跳过 ') + p.skipped + tr(' 个额外文件') : '') +
                '。' +
                tr('服内管理账号、参数和玩家数据一起迁移。临时会话清除，所有玩家需重新登录。'),
              p.removed ? 'warning' : ''
            )) +
        (sql
          ? input('transferConfirm', tr('输入目标环境名称以确认迁入：') + dest.name)
          : overwrite
            ? note(
                p.hasTarget
                  ? tr('将自动备份目标存档并替换，玩家不会合并。')
                  : tr('目标尚无存档，将直接写入。'),
                'warning'
              ) + input('transferConfirm', tr('输入目标环境名称以确认覆盖：') + dest.name)
            : hint(tr('新副本使用「') + dest.name + tr('」的环境搭配，来源与目标均保留。'))),
      plain(tr('返回修改'), 'close') +
        (overwrite
          ? sql
            ? hot(tr('确认迁入'), 'applyTransfer', p.stamp, 'check')
            : removeBtn(tr('确认覆盖'), 'applyTransfer', p.stamp)
          : hot(tr('创建副本并迁移'), 'applyTransfer', p.stamp, 'copy')),
      true
    )
  })
}
actions.applyTransfer = stamp => {
  const confirmation = $('transferConfirm')?.value || ''
  if (ui.transfer.mode !== 'copy' && confirmation !== world(ui.transfer.target).name) {
    $('transferConfirm').setCustomValidity(tr('请准确输入目标环境名称'))
    return $('transferConfirm').reportValidity()
  }
  return run('applyTransfer', { stamp, confirmation }, result => {
    ui.transfer = null
    ui.saveScope = 'world'
    go('saves', result.id)
    popup(
      tr('迁移完成'),
      hint(tr('已将 ') + result.players + tr(' 个角色的进度迁入「') + result.name + '」。') +
        (result.backupId ? note(tr('迁移前的目标存档已自动备份，可从备份列表恢复为副本。')) : ''),
      button(tr('查看存档'), 'close') + hot(tr('打开环境'), 'world', result.id, 'worlds')
    )
  })
}
function transferLayout(source, target) {
  return freeLayout('transfer', { 'transfer.source':source, 'transfer.target':target }) ||
    '<div class="grid split transferGrid">' + source + target + '</div>'
}
