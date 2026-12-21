'use strict'

function playerResult(state, id = '', notice = '') {
  if (id) go('home', id)
  const prompt = state.signIn
  if (!prompt) {
    if (state.rememberFailed) return toast(tr('游戏已启动，但未能保存密码。'))
    return toast(tr('正在启动游戏'))
  }
  const message = prompt.reason === 'denied' ? tr('账号或密码不正确。') :
    prompt.reason === 'expired' ? tr('登录会话已过期。') : ''
  const title = id ? world(id)?.name : prompt.server
  const solo = !!(id && state.worldId === id && world(id) && !state.lan && prompt.canRemember)
  soloDialog = solo ? { id, prompt, token: prompt.token } : null
  popup(tr('玩家登录') + (title ? ' · ' + title : ''),
    (notice ? note(esc(notice)) : message ? note(esc(message), 'warning') : '') +
    (solo ? soloLoginTools(prompt) : '') +
    input('playerAccount', tr('玩家账号'), prompt.account, '', 128) +
    '<label class="field">' + tr('玩家密码') +
    '<input type="password" id="playerPassword" autocomplete="new-password" maxlength="256"></label>' +
    (prompt.canRemember ? tick('rememberPlayer', tr('记住这个存档的账号和密码')) +
      hint(tr('仅在自己的电脑上保存。使用同一 Windows 账号的人也能快速登录。')) : ''),
    cancel() + hot(tr('启动游戏'), 'playerLogin', prompt.token, 'play'))
  const field = $('playerPassword')
  if (prompt.account) field.focus()
  field.onkeydown = e => {
    if (e.key === 'Enter' && !e.isComposing) {
      e.preventDefault()
      dlg.querySelector('[data-action=playerLogin]').click()
    }
  }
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
  stop: async id => {
    const w = world(id)
    if (live.worldId !== id) return toast(tr('此环境已关闭'))
    const game = live.active.includes('rf4_x64')
    let impact = ''
    if (live.lan) {
      let state
      try { state = await post('roomStatus', {id}) } catch {}
      impact = note((state?.known ? state.online + tr(' 人在线。') : tr('在线人数暂时未知。')) +
        tr('停服会断开所有玩家。只想自己离开，请直接退出游戏。'), 'warning')
    }
    ask(
      tr(live.lan ? '停止开服 · ' : '关闭环境 · ') + w.name,
      impact + (game
        ? note(tr('请先在游戏内保存进度。Hub 会请求游戏正常退出，等待退出确认后才会停止服务。'), 'warning')
        : '') + hint(tr('关闭此环境的连接组件、Hub 服务和本地资源，释放共享资源。Hub 将保持打开。')),
      tr(live.lan ? '停止开服' : '关闭环境'),
      () => run('stop', { id }, () => toast(w.name + tr(' 已关闭'))),
      true
    )
  },
  admin: id => post('admin', { id }),
  modAdmin: id => post('modAdmin', { id }),
  focus: id => post('focus', { id }),
  retryAdmin: id => run('retryAdmin', {id}, () => actions.controller(id)),
  controller: id =>
    run('controller', { id }, info => {
      const w = world(id)
      const labels = { gameserver: tr('游戏服务'), gateway: tr('登录网关'), admin: tr('管理后台') }
      const revision = value => value ? esc(value.slice(0, 8)) : ''
      const serverBuild = p => p ? esc(p.version || tr('版本未识别')) + (p.commit ? ' · ' + revision(p.commit) : '') : tr('版本未识别')
      const overlayBuild = (commit, api) => [api && 'API ' + esc(api), revision(commit)].filter(Boolean).join(' · ')
      const room = live.lan && live.worldId === id && info.pathMatches && info.regionMatches
      const adminRunning = info.services.some(p => p.name === 'admin' && ['starting','running','backoff'].includes(p.state))
      const states = {
        running: tr('等待服务就绪'),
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
              tag(p.ready ? tr('已就绪') : states[p.state], p.ready ? 'good' : p.state === 'failed' ? 'bad' : 'warm'),
            (p.state === 'running' && !info.running ? 'RF4SS ' + serverBuild(p) +
              (p.overlayCommit ? ' · OFCM ' + overlayBuild(p.overlayCommit, p.overlayApi) : '') + '　' : '') +
              (p.changed ? tr('已安装新文件，重启后生效') + '　' : '') +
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
          info.services.filter(p => p.ready).length +
          '/3 ' + tr('已就绪') + '</strong>' +
          plain(tr('刷新状态'), 'controller', id, 'refresh') +
          '</div>' +
          group(line(tr('已安装服务端'), 'RF4SS ' + esc(info.installed || tr('版本未识别'))) +
            line(tr('运行中的服务端'), info.mixed ? tag(tr('组件版本不一致'), 'bad') : 'RF4SS ' + serverBuild(info.running)) +
            (info.installedOverlay || info.installedApi ? line(tr('已安装的 OFCM'), overlayBuild(info.installedOverlay, info.installedApi)) : '') +
            (info.running?.overlayCommit ? line(tr('运行中的 OFCM'), overlayBuild(info.running.overlayCommit, info.running.overlayApi)) : '')) +
          (info.mixed ? note(tr('运行组件版本不一致。请保存后停服并修复。'), 'warning') : '') +
          (details || hint(tr('控制中心正在读取服务列表。'))) +
          (info.mods ? panel(tr('服务端 MOD') + '　' + tag(info.mods.enabled + ' / ' + info.mods.total,'neutral'),
            (info.mods.restartRequired ? tr('重启服务后生效') : tr('已启用') + ' ' + info.mods.enabled) +
            (info.mods.warnings ? ' · ' + tr('警告') + ' ' + info.mods.warnings : ''),
            button(tr('MOD 后台'),'modAdmin',id,'','external')) : '') +
          detailBox(
            tr('连接与构建信息'),
            group(
              line(
                tr('客户端'),
                channelName(base(w.setup.baseId)) + ' · ' + esc(base(w.setup.baseId).version)
              ) +
                line(
                  tr('启动路径'),
                  info.pathMatches ? tag(tr('与当前环境一致')) : tag(tr('指向其他目录'), 'bad')
                ) +
                line(tr('区域'), info.regionMatches ? esc(w.setup.region) : tag(tr('区域不符'), 'bad')) +
                line('RF4 Hub', esc(model.version || tr('版本未识别'))) +
                line(tr('监督助手构建'), [esc(info.assistantVersion || ''), revision(info.assistant)].filter(Boolean).join(' · ') || tr('版本未识别'))
            )
          ) +
          (info.hasError ? note(tr('控制中心报告了异常，请查看服务端日志。'), 'warning') : ''),
        stopButton(w) +
          (db.preferences.advanced ? button(tr('控制中心'), 'focus', id, '', 'external') : '') +
          (info.adminReady && info.pathMatches && info.regionMatches
            ? hot(tr('打开管理后台'), 'admin', id, 'server')
            : !adminRunning && info.pathMatches && info.regionMatches
              ? hot(tr('重连管理后台'), 'retryAdmin', id, 'refresh')
              : '') +
          (room && info.ready ? hot(tr('管理房间'), 'invitations', id, 'play') : '')
      )
    }),
  login: id => run('login', { id }, state => playerResult(state, id)),
  start: id => run('start', { id }, state => playerResult(state, id)),
  playerLogin: token => {
    if (job || !dlg.open || !$('playerPassword')) return
    const account = $('playerAccount').value.trim()
    const password = $('playerPassword').value
    if (!account || !password) return toast(tr('请填写账号和密码'))
    const remember = !!$('rememberPlayer')?.checked
    $('playerPassword').value = ''
    dlg.close()
    return run('playerLogin', { token, account, password, remember }, state => playerResult(state, state.worldId))
  },
  restoreConnection: () => ask(tr('还原连接设置'),
    hint(tr('请先退出游戏。只清理 Hub 添加的 Hosts 记录和证书。')),
    tr('还原连接设置'), () => run('restoreConnection')),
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
    const existingOnly = mode === 'existing'
    const path = beside ? model.beside : await pick('folder')
    if (!path) return
    ask(
      existingOnly ? tr('打开已有资料库') : tr('切换资料库'),
      hint(path) +
        note(
          (beside
            ? tr('打开或创建 Hub 旁的 Library。')
            : existingOnly ? tr('请选择包含 .hub 和 library.json 的原资料库文件夹。')
            : tr('选择已有资料库，或在此位置新建 RF4 Hub Library。')) +
            tr('切换只改变当前 Hub 的位置设置，原文件和存档留在原处。')
        ),
      tr('切换'),
      async () => {
        const next = await post('switchRoot', { path, beside, existingOnly })
        model = next
        db = model.db
        live = model.current
        draft = null
        ui.pick = null
        ui.quick = null
        ui.plan = null
        ui.transfer = null
        ui.filter = 'all'
        chosenBackup = null
        spaceSnapshot = null
        retry = null
        ThemeHost.resetLibrary()
        go('home', latest()?.id || '')
      }
    )
  },
})
