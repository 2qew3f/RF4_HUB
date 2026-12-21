'use strict'
const tip = '相同的大文件可以在多个环境间复用，存档和设置各自保存。请从 Hub 启动游戏，由它调配共享资源。'
const libTabs = labels([
  ['base', '游戏文件'],
  ['servers', '本地服务'],
  ['framework', '运行组件'],
  ['external', '外部目录'],
  ['space', '存储空间'],
])
let spaceSnapshot
// Resume the same review after changing the source. Never turn a settings
// change into consent to download, deploy a package or modify a save.
function downloadOptions(resume, back = resume) {
  const offline = db.preferences.localResourcesOnly
  actions.sourceBack = back
  actions.applySource = async () => {
    const field = $('sourceMirror')
    const value = field.value.trim()
    const enable = $('sourceOnline')?.checked
    const changed = value !== db.preferences.updateMirror
    try {
      if (!await changeAppearance({ updateMirror: value, ...(enable ? { localResourcesOnly: false } : {}) })) return
    } catch (e) {
      field.setCustomValidity(nativeText(e.message))
      field.oninput = () => field.setCustomValidity('')
      return field.reportValidity()
    }
    if (changed) {
      db.stableCheckedAt = null
      hubRelease = null
      stagedHub = ''
    }
    if (enable) startHubSelfCheck()
    return resume()
  }
  popup(tr('自定义更新源'),
    input('sourceMirror', tr('GitHub 镜像前缀'), db.preferences.updateMirror || '', 'https://ghproxy.net/', 200) +
    hint(tr('留空使用 GitHub；可填写 GHPROXY 等 HTTPS 前缀，或用 {url} 表示原始链接。适用于 Hub、OFCM、RF4SS 与社区 MOD；下载和 RF4SS 版本查询优先走镜像。')) +
    (offline ? tick('sourceOnline', tr('关闭仅使用本地资源，允许联网查询'), false) : ''),
    plain(tr('返回'), 'sourceBack') + hot(tr('保存更新源'), 'applySource'), false, '', back)
}
function checkBuildCatalog(resume, back) {
  const check = () => db.preferences.localResourcesOnly ? back() :
    run('revisions', { page: 1 }, resume, error => {
      actions.catalogBack = back
      actions.catalogSource = () => downloadOptions(check, back)
      actions.catalogRetry = check
      popup(tr('检查增强版本'), note(esc(nativeText(error.message)), 'warning'),
        plain(tr('返回'), 'catalogBack') + button(tr('自定义更新源'), 'catalogSource') +
        hot(tr('重试'), 'catalogRetry'), false, '', back)
    })
  return db.preferences.localResourcesOnly ? downloadOptions(check, back) : check()
}
function releaseSource() {
  const mirror = db.preferences.updateMirror
  if (mirror) {
    try { return new URL(mirror.replace('{url}', 'https://github.com')).host + ' → GitHub' } catch {}
  }
  return 'GitHub · OpenFisherCommunity'
}
function needsServerCheck() {
  const age = Date.now() - Date.parse(db.stableCheckedAt)
  return !db.preferences.localResourcesOnly && !(age >= 0 && age < 6 * 60 * 60 * 1000)
}
function checkServerCatalog(next) {
  return run('refresh', {}, next, () => {
    toast(tr('无法获取最新正式版，暂用本地版本列表。'))
    return next()
  })
}
function newSetup(game, next) {
  if (game && needsServerCheck() && !findPack('server', game.version).some(p => !previewServer(p.version)) &&
      !orderedReleases(game.version).some(r => !previewServer(r.tag) && serverHint(r)?.kind === 'candidate'))
    return checkServerCatalog(next)
  return next()
}
function library(tab) {
  ui.lib = tab
  go('library')
  if (tab === 'servers' && needsServerCheck()) return checkServerCatalog(() => {})
  if (tab === 'space')
    return run('measure', {}, r => {
      spaceSnapshot = { ...r, root: model.root }
      draw()
    })
}
const displ = p =>
  esc(
    {
      framework: tr('客户端 · MOD 增强版'),
      enhanced: tr('服务端 · MOD 增强版'),
      server: tr('服务端 · 纯净版'),
    }[p.kind] || p.label
  ) +
  ' ' +
  esc(p.version)
function usage(id) {
  const uses = s => [s.baseId, s.serverId, s.frameworkId, ...s.mods.map(x => x.packageId)].includes(id)
  const stamp = x => x.name + ' / ' + time(x.created)
  return [
    [
      tr('个环境'),
      db.worlds.filter(w => uses(w.setup)).map(w => w.name + (w.archived ? tr('（已归档）') : '')),
    ],
    [tr('份备份'), db.backups.filter(x => uses(x.setup)).map(stamp)],
    [tr('个排队任务'), db.pending.filter(x => uses(x.setup)).map(x => world(x.worldId).name)],
    [tr('份搭配快照'), db.snapshots.filter(x => uses(x.setup)).map(stamp)],
  ].filter(([, names]) => names.length)
}
const referenceList = id => usage(id).flatMap(([, names]) => names)
function refs(id) {
  const list = usage(id)
  return list.length
    ? plain(list.map(([kind, names]) => names.length + ' ' + kind).join(' · '), 'refs', id)
    : ''
}
const releaseButton = id => (referenceList(id).length ? '' : plain(tr('移除闲置版本'), 'release', id))
function banner(title, sub, art, actions = '') {
  return (
    '<section class="libraryIntro art ' +
    art +
    '"><h2>' +
    esc(title) +
    '</h2><p>' +
    esc(sub) +
    '</p>' +
    '<div class="actions">' +
    actions +
    '</div></section>'
  )
}
function gameFiles() {
  const row = b =>
    panel(
      'RF4　' +
        esc(b.version) +
        '　' +
        (!b.healthy
          ? tag(tr('需要检查'), 'bad')
          : standalone(b)
            ? tag(tr('可用于游玩'))
            : tag(tr('需重新识别'), 'warm')),
      !standalone(b)
        ? tr('旧版记录只保留了资源用途。请重新选择原游戏目录，核对可用文件。')
        : b.linked
          ? tr('链接原目录 · ') +
            bytes(b.sharedBytes) +
            (b.healthy ? tr(' 按需使用。请保留原游戏。') : tr(' 依赖原游戏，请重新定位。'))
          : tr('独立托管 · ') + (b.healthy ? tr('原游戏移走后仍可使用。') : tr('请重新校验游戏文件。')),
      refs(b.id) +
        button(tr('详情'), 'baseInfo', b.id) +
        (!standalone(b)
          ? hot(tr('重新识别'), 'scan')
          : !b.healthy
            ? b.linked
              ? hot(tr('重新定位'), 'relink', b.id)
              : hot(tr('重新校验'), 'verifyBase', b.id)
            : (b.sharedBytes ? button(tr('更改存放方式'), 'storage', b.id) : '') +
              (db.worlds.some(w => w.setup.baseId === b.id)
                ? hot(tr('查看已有游戏'), 'baseGames', b.id, 'play')
                : hot(tr('用此版本新建'), 'fromBase', b.id, 'plus'))),
      'camp'
    )
  return renderSections('library', {
    'library.files': '<section class="harbor"><div><h2>' +
    tr('游戏文件') +
    '</h2><p>' +
    tr(tip) +
    '</p><div class="actions">' +
    hot(tr('添加游戏文件'), 'scan', '', 'folder') +
    button(tr('导入已有环境'), 'existing') +
    '</div></div></section>',
    'library.versions': (db.bases.length
      ? bar(tr('已添加 · ') + db.bases.length) +
        [...db.bases]
          .sort((a, b) => Number(standalone(b)) - Number(standalone(a)))
          .map(row)
          .join('') +
        note(tr('文件总量包含共享资源。') + plain(tr('查看存储空间'), 'lib', 'space', 'arrow'))
      : note(tr('选择包含 rf4_x64.exe 的文件夹，检查后可选择链接原目录或独立托管。'))),
    'library.tips': detailBox(
      tr('多套环境怎么节省空间？'),
      hint(
        tr(
          '链接模式直接使用原目录中的大资源；独立托管把资源复制到资料库。同一套游戏的多个环境共用大资源，存档和设置分开保存。'
        )
      )
    )
  })
}
function serverPage() {
  const game = preferredBase()
  const recommended = matchingRelease(game?.version)
  const installed = servers()
  const available = db.releases.filter(r => !installed.some(p => p.kind === 'server' && p.version === r.tag))
  const offer = r =>
    panel(
      tr('纯净版　') + esc(r.tag) + (r === recommended ? '　' + tag(tr('推荐'), 'warm') : ''),
      tr('适配游戏 ') + esc(r.gameVersion) + tr('　·　下载包 ') + bytes(r.bytes) +
        (serverHint(r)?.kind === 'candidate' ? '　' + tag(tr('本地包待校验'), 'neutral') : ''),
      button(tr('检查并安装'), 'downloadAsk', r.tag, r === recommended ? 'hot' : '', 'download'),
      'camp'
    )
  const row = p =>
    panel(
      esc(serverTitle(p)) + '　' + tag(tr('已安装')),
      tr('适配 ') +
        esc(p.gameVersion) +
        '　·　' +
        (p.kind === 'server' ? tr('适合普通游玩和客户端 MOD。') : tr('支持服务端 MOD。')),
      refs(p.id) +
        button(tr('详情'), 'packageInfo', p.id) +
        (localBase(p.gameVersion)
          ? button(tr('用此版本新建'), 'fromServer', p.id)
          : button(tr('准备游戏文件'), 'lib', 'base')),
      p.kind === 'server' ? 'camp' : 'beacon'
    )
  const previews = available.filter(r => previewServer(r.tag))
  const other = available.filter(r => r !== recommended && !previewServer(r.tag))
  return freeSections('servers', {
    header: banner(
      tr('本地服务'),
      tr('单机游玩也需要它来运行游戏世界和保存进度。普通游玩选纯净版即可。'),
      'beacon',
      button(tr('导入服务或离线资源 ZIP'), 'importServer', '', 'folder') +
        button(tr('自定义更新源'), 'librarySource') +
        button(tr('检查更新'), 'refresh', '', 'refresh') +
        button(tr('检查预览版'), 'refreshPreview', '', 'refresh')
    ),
    versions: bar(tr('已安装与推荐'), link(tr('发布说明'), 'ss')) +
    (!game
      ? note(tr('添加游戏文件后，Hub 会匹配适用版本。') + plain(tr('去准备'), 'lib', 'base', 'arrow'))
      : '') +
    (available.includes(recommended) ? offer(recommended) : '') +
    installed.map(row).join('') +
    (game && !recommended && !servers(game.version).length
      ? note(tr('暂未找到匹配版本，请检查更新或导入完整 ZIP。'), 'warning')
      : '') +
    (previews.length ? detailBox(tr('预览版') + ' · ' + previews.length,
      note(tr('仅供测试，请另建存档。预览版不支持跨版本迁移。'), 'warning') + previews.map(offer).join('')) : '') +
    (other.length ? detailBox(tr('其他可下载版本 · ') + other.length, other.map(offer).join('')) : '') +
    hint(
      (db.checkedAt ? tr('上次检查：') + time(db.checkedAt) + '。' : '') +
        tr('安装其他版本会保留已有环境的搭配。')
    ) +
    (!findPack('enhanced').length
      ? plain(tr('需要服务端 MOD？查看支持情况'), 'lib', 'framework', 'arrow')
      : '')
  })
}
function buildSource(version) {
  return findPack('server', version).find(p => p.version === model.ofcm.stock)
}
let buildPage = 1, sourcePage = 0, selectedBuild = ''
function buildManager() {
  const revisions = (model.ofcm.builds || []).filter(r=>!model.ofcm.needsCatalog || !r.release || r.clientReady || r.serverReady)
  const selected = revisions.find(r=>r.commit===selectedBuild) || revisions.find(r=>r.release) || (!model.ofcm.needsCatalog || sourcePage ? revisions[0] : null)
  const local = [...findPack('framework'), ...findPack('enhanced')]
  const available = revisions.map(r => {
    const ready = local.filter(p=>matchesDistribution(p,r))
    const active = r === selected
    return '<button class="releaseChoice" aria-pressed="'+active+'" data-action="selectBuild" data-value="'+esc(r.commit)+'">'+
      '<span>'+tag(releaseKind(r),r.release?.archived?'warm':r.release?'good':'neutral') +
      '<strong>'+esc(r.release?.tag.replace(/^preview-/, '') || r.commit.slice(0,8))+'</strong></span>'+
      '<small>'+esc(r.date?.slice(0,10) || r.stock)+(ready.length?' · '+tr('已就绪')+' '+new Set(ready.map(p=>p.kind)).size+'/2':'')+'</small></button>'
  }).join('')
  const action = client => {
    const p = local.find(p=>p.kind===(client?'framework':'enhanced') && matchesDistribution(p,selected))
    if (p) return button(tr('已就绪')+' · '+tr('详情'),'packageInfo',p.id)
    if (selected[client?'clientAvailable':'serverAvailable']===false) return tag(tr('已下架'),'warm')
    return button(tr(client ? selected.release ? '安装客户端' : '构建客户端' : selected.release?.server ? '安装服务端' : '构建服务端'),
      'prepareRevision',client?'client':'server',client?'hot':'',client?'download':'server')
  }
  return bar(tr('增强版本'),plain(tr('探索社区 MOD'),'browseMods','','mods')+
    button(tr('导入本地组件 ZIP'),'importOfcmAsset','','','folder')+
    button(tr('检查增强版本'),'refreshBuilds','1','','refresh')) +
    (db.ofcmChecked ? hint(tr('上次检查：')+time(db.ofcmChecked)) : '') +
    (selected ? '<section class="releaseShelf"><div class="releaseBrowser"><div class="releaseList" id="localBuild">'+available+'</div>'+
      '<div class="versionCaption">'+(buildPage<50?plain(tr('更多历史版本'),'refreshBuilds',String(buildPage+1)):'')+
      (sourcePage<50?plain(tr(sourcePage?'更多源码版本':'查找源码版本'),'refreshBuilds','sources'):'')+'</div></div>'+
      '<div class="releaseSummary"><div class="versionCaption"><strong>'+esc(releaseName(selected))+'</strong>'+
      tag('API '+selected.api,'neutral')+'</div>'+
      hint('RF4 '+esc(selected.game)+' · '+tr('服务端')+' '+esc(selected.stock))+
      (selected.release ? '' : hint(esc(selected.title))) +
      line(tr('客户端')+(selected.release?' · '+bytes(selected.release.client.bytes+(selected.release.interop?.bytes||0)):''),action(true))+
      line(tr('服务端')+(selected.release?.server?' · '+bytes(selected.release.server.bytes):selected.release?' · '+tr('补丁')+' '+bytes(selected.release.overlay.bytes):''),action(false))+
      hint(tr(selected.release?'客户端直接安装发布包，服务端优先使用预编译增强包。缺少预编译包时才按所选版本构建。':'复用本地运行库，重新编译客户端插件。'))+
      (selected.release?.server ? hint(tr('直接安装已编译的服务端，无需构建工具。')) : hint(tr('首次构建需要几分钟，源码与构建依赖的下载量另计。')))+
      detailBox(tr('版本信息'),line('OFCM',esc(selected.commit))+line(tr('服务端'),esc(selected.simulator)))+
      '</div></section>' : hint(tr('先从 GitHub 查看可用版本。确认搭配后才会下载组件。')) + plain(tr('查找源码版本'),'refreshBuilds','sources')) +
    (local.length ? bar(tr('本地组件')) : '')
}
function localBuilds(kind) {
  const revisions=model.ofcm.builds || []
  return findPack(kind).map(p=>panel(
    (kind==='framework'?tr('客户端'):tr('服务端'))+' · '+esc(p.version)+' · '+
    esc(releaseName(revisions.find(x=>x.commit===p.source)) || (p.source==='local'?tr('本地导入'):(p.source||p.id).slice(0,8))),
    tr('游戏 ')+esc(p.gameVersion)+' · '+bytes(p.bytes),refs(p.id)+button(tr('详情'),'packageInfo',p.id))).join('')
}
actions.selectBuild=sha=>{
  selectedBuild=sha
  const scroll=$('localBuild').scrollTop
  draw()
  $('localBuild').scrollTop=scroll
  $('localBuild').querySelector('[aria-pressed=true]')?.focus({preventScroll:true})
}
actions.importOfcmAsset=()=>importOfcmAsset()
async function importOfcmAsset(after){
  const path=await pick('zip')
  if(!path) return
  return run('ofcmAsset',{path},info=>{
    toast(tr('已导入本地 OFCM 组件')+' · '+info.name)
    if (after) return after()
  })
}
actions.prepareRevision=(side,requested)=>{
  const revision=typeof requested==='string' ? requested : $('localBuild')?.querySelector('[aria-pressed=true]')?.dataset.value
  const r=model.ofcm.builds.find(x=>x.commit===revision)
  if (!r || r[side+'Available']===false) return false
  const client=side==='client'
  delete actions.reviewClientAsset
  const existing=findPack(client?'framework':'enhanced',r.game).find(p=>matchesDistribution(p,r))
  if(existing) return actions.packageInfo(existing.id)
  const install = client ? r.release : r.release?.server
  const review = path => run('reviewClient',{revision,path},step=>{
    const network=step.bytes>0
    const offline=network && db.preferences.localResourcesOnly
    actions.installReviewedClient=()=>run('buildClient',{revision,network},p=>actions.packageInfo(p.id))
    actions.reviewClientAsset = () => importOfcmAsset(() => review(path))
    actions.clientSource = () => downloadOptions(() => review(path))
    const local = step.client?.interopBytes > 0
      ? button(tr('指定本地 ZIP'),'startRevision','zip')+button(tr('指定已有目录'),'startRevision','folder')
      : ''
    popup(tr('安装客户端'),installRows([step], 'reviewClientAsset')+
      (offline ? note(tr('已启用仅使用本地资源。请导入本地包，或在设置中关闭此选项。'),'warning') : ''),
      cancel()+local+(network ? button(tr('自定义更新源'), 'clientSource') : '') +
        button(tr(network?'联网获取并确认':'安装发布包'),'installReviewedClient','','hot','',offline))
  })
  actions.startRevision=async kind=>{
    const path=kind?await pick(kind):''
    if(kind&&!path) return
    if(client && install) return review(path)
    return run(client?'buildClient':'buildServer',{revision,path},p=>actions.packageInfo(p.id))
  }
  if(client && install && (r.release.interop || model.localClient)) return review('')
  popup(client ? tr(install?'安装客户端':'构建客户端') : tr(install?'安装服务端':'构建服务端'),
    group(line('RF4',esc(r.game))+line('OFCM',esc(releaseName(r)))+
      line(tr('服务端'),esc(r.stock)) + hint(esc(r.title))) +
    (client ? hint(tr(install ? '此版本需要本地客户端组件。' : '复用本地运行库，重新编译客户端插件。')) +
      (!model.localClient ? hint(tr('也可选择游戏对应的 BepInEx/interop 目录或独立 interop ZIP，Hub 将校验并安装运行库。')) : '') :
      install ? hint(tr('直接安装已编译的服务端，无需构建工具。')) : note(tr('首次构建需要几分钟，源码与构建依赖的下载量另计。'),'warning')),
    cancel()+(client&&!model.localClient ?
      button(tr('指定本地 ZIP'),'startRevision','zip')+hot(tr('指定已有目录'),'startRevision','folder') :
      hot(tr(install?'安装发布包':'本地构建'),'startRevision')))
}
function supportPage() {
  const game = preferredBase()
  const stock = buildSource(game?.version)
  return freeSections('framework', {
    header: buildManager(),
    client: localBuilds('framework'),
    server: localBuilds('enhanced'),
    advanced: detailBox(
      tr('高级设置 · 运行库与本地构建'),
      panel(
        tr('客户端 MOD 增强版'),
        tr('导入与游戏版本匹配的完整目录或 ZIP。'),
        button(tr('导入运行库'), 'importFramework')
      ) +
        panel(
          tr('服务端 MOD 增强版'),
          tr('优先安装匹配的预编译服务端，旧版才从纯净版构建并自动准备工具。'),
          stock ? button(tr('本地构建'), 'buildAsk', stock.id) : button(tr('查看本地服务'), 'lib', 'servers')
        )
    )
  })
}
pages.library = () => {
  let body = ''
  if (ui.lib === 'base') body = gameFiles()
  else if (ui.lib === 'servers') body = serverPage()
  else if (ui.lib === 'framework') body = supportPage()
  else if (ui.lib === 'external') {
    body = freeSections('external', {
      header: bar(tr('外部环境'), hot(tr('登记目录'), 'existing', '', 'plus')),
      items: (db.externals
        .map(x =>
          panel(
            esc(x.name),
            esc(x.check.directory || tr('未指定客户端')) +
              '<br>' +
              esc(x.check.rootServer || tr('未指定服务端')) +
              '<br>' +
              esc(verdict(x.check)[0]) +
              ' · ' +
              time(x.added),
            (x.check.service ? plain(tr('查看详情'), 'serviceInfo', x.id) : '') +
              button(tr('重新检查'), 'rescan', x.id) +
              (x.check.rootServer &&
              x.check.service?.hasData &&
              x.check.service.standard &&
              !x.check.service.enhanced
                ? plain(tr('迁移进度'), 'migrate', x.id)
                : '') +
              plain(tr('移除登记'), 'forget', x.id)
          )
        )
        .join('') ||
        empty(tr('没有登记的外部目录'), tr('登记只保存路径和检查结果。删除登记不会触碰源目录。')))
    })
  } else body = spacePage()
  const alert = historyUsage(spaceSnapshot?.root === model.root ? spaceSnapshot : null).warnings.length
  return (
    tabs(
      'lib',
      libTabs.map(([key, label]) => [key, key === 'space' && alert ? label + tr(' · 提醒') : label]),
      ui.lib
    ) + body
  )
}
function spaceFacts(r) {
  return (
    group(
      line(
        r.estimated || r.unreadable ? tr('磁盘分配 · 部分估算或缺失') : tr('磁盘实际分配'),
        bytes(r.allocated)
      ) +
        line(tr('文件夹大小 · 按路径合计'), bytes(r.unique + r.reused + (r.externalBytes || 0))) +
        (r.externalBytes ? line(tr('运行时链接 · 原目录占用'), bytes(r.externalBytes)) : '') +
        line(tr('复用节省'), bytes(r.reused + r.pooledSavings)) +
        line(tr('集中管理的资源 / 重复路径'), r.pooledFiles + ' / ' + r.extraLinks)
    ) +
    hint(
      (r.extraLinks
        ? tr('仍有硬链接，资源管理器会按路径累加。')
        : db.bases.some(b => b.linked)
          ? tr('链接模式下，运行时资源管理器会把临时链接也计入文件夹大小。')
          : tr('每份共享资源只有一个文件位置。')) +
        tr('上次核算：') +
        time(r.when)
    ) +
    (r.estimated ? note(r.estimated + tr(' 个文件以文件大小估算。'), 'warning') : '') +
    (r.unreadable ? note(r.unreadable + tr(' 个文件未能读取，以上仅包含可读部分。'), 'warning') : '')
  )
}
function locationPanel() {
  return panel(
    tr('存储位置　') +
      tag(model.portable ? tr('随 Hub 存放') : tr('自定义目录'), model.portable ? 'good' : 'neutral'),
    esc(model.root) + ('<br>' + tr('可用空间 ')) + bytes(model.available),
    link(tr('打开'), 'library') +
      (!model.portable ? plain(tr('随 Hub 存放'), 'switchRoot', 'beside') : '') +
      button(tr('更改位置'), 'switchRoot'),
    'camp'
  )
}
const GiB = 1024 ** 3
const sumBytes = values => Object.values(values).reduce((a, b) => a + b, 0)
function historyUsage(r) {
  const h = r?.history
  const rows = new Map()
  function row(id, name) {
    if (!rows.has(id))
      rows.set(id, {
        id,
        name: world(id)?.name || name,
        backups: [],
        snapshots: 0,
        bytes: 0,
        matching: new Set(),
        next: h?.nextBackup[id],
        snapshotSize: h?.snapshots[id] || 0,
      })
    return rows.get(id)
  }
  for (const w of db.worlds) row(w.id, w.name)
  const prior = new Map()
  for (const b of db.backups) {
    const item = row(b.worldId, b.name)
    item.backups.push(b)
    item.bytes += h?.backups[b.id] ?? b.bytes
    if (!b.digest) continue
    const key = b.worldId + ':' + b.digest
    if (prior.has(key)) {
      item.matching.add(prior.get(key))
      item.matching.add(b.id)
    }
    prior.set(key, b.id)
  }
  for (const s of db.snapshots) row(s.worldId, s.name).snapshots++
  const list = [...rows.values()]
  const limit = db.preferences.keepBackups || 10
  const total = list.reduce((n, x) => n + x.bytes, 0)
  const warnings = []
  const largest = list.reduce((n, x) => Math.max(n, x.next || 0), 0)
  if (largest && model.available <= largest + model.reserve)
    warnings.push(tr('按当前最大的存档估算，磁盘可能放不下下一份完整备份。'))
  else if (model.available < 5 * GiB) warnings.push(tr('磁盘可用空间低于 5 GiB。'))
  if (total >= GiB) warnings.push(tr('备份已占用 ') + bytes(total) + '。')
  if (list.some(x => x.backups.length > limit)) warnings.push(tr('有环境的备份超过 ') + limit + tr(' 份。'))
  if (list.some(x => x.snapshots >= 30)) warnings.push(tr('有环境已积累 30 条以上搭配快照。'))
  return { list, total, limit, warnings }
}
function historyPanel(r) {
  const h = r?.history
  const { list, total, limit, warnings } = historyUsage(r)
  const metric = (title, value, sub, art) =>
    '<div class="panel art ' +
    art +
    '"><small>' +
    esc(title) +
    '</small><h2>' +
    esc(value) +
    '</h2>' +
    hint(sub) +
    '</div>'
  const summary =
    '<div class="grid historyMetrics">' +
    metric(
      tr('存档备份 · ') + db.backups.length + tr(' 份'),
      bytes(total),
      h ? tr('每份独立保存，含校验索引') : tr('按备份时的文件大小合计'),
      'journal'
    ) +
    metric(
      tr('搭配快照 · ') + db.snapshots.length + tr(' 条'),
      h ? (db.snapshots.length ? tr('约 ') : '') + bytes(sumBytes(h.snapshots)) : tr('待核算'),
      tr('只记配置，计入资料库索引'),
      'camp'
    ) +
    metric(
      tr('当前存档'),
      h ? bytes(sumBytes(h.progress)) : tr('待核算'),
      tr('各环境正在使用的进度'),
      'bridge'
    ) +
    '</div>'
  const currentUses = new Set(
    [...db.worlds, ...db.pending].flatMap(x => [
      x.setup.serverId,
      x.setup.frameworkId,
      ...x.setup.mods.map(m => m.packageId),
    ])
  )
  const pinned = h?.historyPackages
    ? db.packages.filter(p => !currentUses.has(p.id) && referenceList(p.id).length)
    : []
  const breakdown = list
    .filter(x => x.backups.length || x.snapshots || x.next)
    .sort((a, b) => b.bytes - a.bytes)
    .map(x => {
      const earlier = x.backups.slice(0, Math.max(0, x.backups.length - limit))
      const past = earlier.reduce((n, b) => n + (h?.backups[b.id] ?? b.bytes), 0)
      const labels = []
      if (!world(x.id)) labels.push(tag(tr('原环境已移除'), 'neutral'))
      if (earlier.length)
        labels.push(tag(tr('较早备份 ') + earlier.length + tr(' 份 · ') + bytes(past), 'warm'))
      if (x.snapshots >= 30) labels.push(tag(tr('快照较多'), 'warm'))
      const facts = [
        tr('备份 ') + x.backups.length + tr(' 份 · ') + bytes(x.bytes),
        tr('快照 ') +
          x.snapshots +
          tr(' 条') +
          (h && x.snapshots ? tr(' · 约 ') + bytes(x.snapshotSize) : ''),
      ]
      if (x.next) facts.push(tr('下次备份约 ') + bytes(x.next))
      return panel(
        esc(x.name) + (labels.length ? '　' + labels.join(' ') : ''),
        facts.join('　 /　') +
          (x.matching.size
            ? '<br>' + tr('有 ') + x.matching.size + tr(' 份备份的进度与其他备份相同，恢复时的搭配可能不同。')
            : ''),
        (x.backups.length ? button(tr('查看备份'), 'spaceBackups', x.id) : '') +
          (x.snapshots && world(x.id) ? button(tr('查看快照'), 'spaceSnapshots', x.id) : '')
      )
    })
    .join('')
  return (
    bar(tr('存档与历史'), button(tr('提醒设置'), 'historySettings')) +
    (warnings.length ? note(esc(warnings.join(' ')) + tr(' 可在下方按环境查看。'), 'warning') : '') +
    summary +
    hint(tr('服务端搭配变化时会备份已有进度。备份与快照会持续累积，清理前需逐项确认。')) +
    (breakdown ? group(breakdown) : '') +
    (h
      ? group(
          line(tr('仅备份或快照引用的组件'), bytes(h.historyPackages)) +
            line(tr('修复前保留的文件'), bytes(h.repair)) +
            line(tr('环境日志与诊断'), bytes(h.logs)) +
            (h.serverArchives ? line(tr('服务端自行保留的备份'), bytes(h.serverArchives)) : '') +
            (h.unlistedBackups ? line(tr('备份目录中未登记的文件'), bytes(h.unlistedBackups)) : '')
        ) +
        (pinned.length
          ? detailBox(
              tr('查看历史引用的组件 · ') + pinned.length,
              group(
                pinned.map(p => panel(displ(p), tr('查看哪些备份或快照需要此版本。'), refs(p.id))).join('')
              )
            )
          : '') +
        hint(
          tr('旧组件计入组件占用。移除最后一条引用后，可在「闲置组件」中单独移除。') +
            (r.unreadable || r.estimated ? tr('核算包含估算值或缺失项，详见空间使用。') : '')
        )
      : '')
  )
}
function spacePage() {
  const recent = spaceSnapshot?.root === model.root ? spaceSnapshot : null
  const sum = (items, k) => items.reduce((v, x) => v + x[k], 0)
  const files = [...db.bases, ...db.packages]
  const idle = files.filter(x => !referenceList(x.id).length)
  return freeSections('space', {
    location: locationPanel(),
    history: historyPanel(recent),
    usage: bar(tr('空间使用'), hot(tr('核算实际占用'), 'measure', '', 'disk')) +
    (db.schema === 1
      ? panel(
          tr('旧版资源布局'),
          tr('整理后，资源管理器只会统计一次共享资源。'),
          button(tr('整理共享资源'), 'compactAssets')
        )
      : '') +
    (recent ? spaceFacts(recent) : hint(tr('点击「核算实际占用」查看磁盘分配。'))) +
    group(
      line(tr('磁盘可用'), bytes(model.available)) +
        line(tr('游戏文件与组件 · 按清单合计'), bytes(sum(files, 'bytes'))) +
        line(tr('环境创建时新增'), bytes(sum(db.worlds, 'private'))) +
        line(tr('环境复用合计'), bytes(sum(db.worlds, 'shared'))) +
        line(tr('闲置组件'), idle.length + tr(' 项'))
    ) +
    hint(tr('文件总量包含复用的资源。点击「核算实际占用」，查看去重后的大小和移除闲置组件能释放的空间。')),
    cleanup: panel(
      tr('下载缓存'),
      bytes(model.downloadSize) + tr(' · 包含已下载和未完成的包。'),
      model.downloadSize ? button(tr('清理缓存'), 'clear') : ''
    ) +
    bar(tr('闲置组件 · ') + idle.length) +
    idle
      .map(x =>
        panel(esc(x.label || tr('游戏文件')) + ' ' + esc(x.version), bytes(x.bytes), releaseButton(x.id))
      )
      .join('')
  })
}
function verdict(c) {
  return (
    {
      removeSteamApi: [tr('请删除 steam_api64.dll'), tr('请先退出游戏，删除上方游戏目录中的 steam_api64.dll，然后重新检查。无需清理备份。')],
      unknown: [tr('暂无对应构建'), tr('请核对客户端渠道和版本。此目录可以先登记。')],
      incomplete: [tr('检查未完成'), tr('有文件无法读取，请先退出游戏并检查目录权限。')],
      different: [tr('关键文件存在差异'), tr('请使用原始客户端副本。若有替换前备份，可以选择一并核对。')],
      server: [tr('已识别服务端'), tr('可以先登记服务端，再为存档选择游戏文件。')],
      extra: [tr('已找到游戏，目录中有附加组件'), tr('请保留原目录，另选纯净的 Game 文件夹。也可以先备份原游戏和 MOD，再核对原始游戏文件。')],
      candidate: [tr('匹配候选参考'), tr('等待独立复核，或指定此构建的本地 Steam 下载记录。')],
      package: [tr('已识别游戏文件'), tr('导入时将核对完整清单。只使用本地游玩所需的文件，原目录保持不变。')],
      depot: [tr('缺少匹配的游戏清单'), tr('请确认 package.conf 与当前游戏版本匹配。可先登记此目录。')],
      reviewed: [tr('关键文件匹配'), tr('关键项已经社区复核，范围外的文件独立保存。')],
    }[c.verdict] || [tr('待检查'), tr('请重新检查。')]
  )
}
function scanPage(existing = false) {
  const s = ui.pick || {}
  popup(
    existing ? tr('登记已有目录') : tr('检查游戏文件'),
    note(
      existing
        ? tr('可只选择一端。只读识别原目录，复制进度时再检查停服状态。')
        : tr('选择包含 rf4_x64.exe 和 package.conf 的游戏文件夹。检查后可选择链接原目录或独立托管。')
    ) +
      panel(
        tr('游戏根目录'),
        esc(s.path || tr('选择包含 rf4_x64.exe 的文件夹')),
        button(tr('选择目录'), 'choose', 'path')
      ) +
      (existing
        ? panel(
            tr('已有服务端'),
            esc(s.server || tr('选择包含 config.yaml 的根目录')),
            button(tr('选择目录'), 'choose', 'server')
          )
        : '') +
      tick('useOld', tr('同时核对 _official_backup 中的替换前备份'), s.backup) +
      detailBox(
        tr('指定本机 Steam 清单（默认自动识别）'),
        hint(s.manifest || tr('当本机有多个 Steam 安装目录时，可指定此构建对应的下载记录。')) +
          button(tr('选择 .manifest'), 'choose', 'manifest')
      ) +
      hint(tr('只读检查 · 不会改动游戏目录。结果仅代表所列文件。')),
    cancel() + hot(tr('开始检查'), 'doScan')
  )
}
function serverSummary(s) {
  if (!s) return ''
  return (
    group(
      line(tr('服务端程序'), esc(s.version || tr('与已收录版本未匹配'))) +
        line(tr('Hub 服务入口'), s.launcher ? tr('已找到') : tr('未找到')) +
        line(tr('扩展目录'), s.enhanced ? s.modCount + tr(' 项') : tr('未检测到')) +
        line(
          tr('存档'),
          s.hasData ? (s.standard ? tr('找到标准存档') : tr('配置待确认')) : tr('暂无标准存档')
        )
    ) +
    (s.enhanced
      ? note(tr('请先在 Hub 中核对扩展和存档依赖。带扩展数据的外部存档只做登记。'), 'warning')
      : '')
  )
}
function storageOptions(c) {
  const eligible = c.linkableBytes > 0
  return (
    '<fieldset class="storageChoices"><legend>' +
    tr('存放方式') +
    '</legend>' +
    '<label><input type="radio" name="storage" id="linked" ' +
    (eligible ? 'checked' : 'disabled') +
    ('><span><strong>' + tr('链接原目录') + '</strong>') +
    (eligible
      ? tag(tr('推荐')) +
        ('<b>' + tr('约需 ')) +
        bytes(c.bytes - c.linkableBytes) +
        ('</b>' + tr('复用 ')) +
        bytes(c.linkableBytes) +
        tr('。请保留原游戏，更新前先退出游戏并停止本地服务。')
      : tag(tr('暂不可用'), 'neutral') +
        ('<b>' + tr('当前目录无法链接') + '</b>') +
        esc(nativeText(c.linkReason) || tr('需要同一 NTFS 卷上的完整游戏目录。'))) +
    '</span></label><label><input type="radio" name="storage" id="managed" ' +
    (eligible ? '' : 'checked') +
    ('><span><strong>' + tr('独立托管') + '</strong><b>' + tr('最多需要 ')) +
    bytes(c.bytes) +
    ('</b>' +
      tr('将游戏文件复制到资料库。以后移动或删除原游戏，仍可从 Hub 游玩。') +
      '</span></label></fieldset>') +
    hint(tr('资料库：') + model.root + tr('　可用 ') + bytes(model.available))
  )
}
function linkedScanIssue(b, scan) {
  return b?.linked && scan?.linkableBytes === 0 && scan.linkReason && !live.busy &&
    b.source?.toUpperCase() === scan.directory.toUpperCase() ? scan.linkReason : ''
}
function existingGames(b, scan) {
  const games = db.worlds.filter(w => w.setup.baseId === b.id)
  const rows = active().filter(w => w.setup.baseId === b.id)
  const archived = games.length > rows.length
  const backups = db.backups.some(item => item.setup.baseId === b.id)
  const location = scan ? hint(scan.directory) : ''
  const source = !scan || scan.directory.toUpperCase() === b.source?.toUpperCase()
  const switched = !source && b.linked
  const issue = linkedScanIssue(b, scan)
  const one = rows.length === 1 && !switched && b.healthy ? rows[0] : null
  const actions = (archived ? button(tr('查看归档'), 'viewArchive') : '') +
    (backups ? button(tr('从备份恢复'), 'allSaves') : '') +
    (b.healthy && !issue ? plain(tr('开始新存档'), 'fromBase', b.id, 'plus') : '')
  popup(tr('查看已有游戏') + ' · RF4 ' + b.version,
    location +
    (issue ? note(esc(nativeText(issue)), 'warning') + hint(tr('已保留原目录链接设置和游戏进度。'))
      : switched ? note(tr('这个版本已链接到另一个目录。若原游戏已移动，请先重新定位。'), 'warning') + hint(b.source)
      : note(tr('已保留已有游戏与进度，无需重新创建。'))) +
    (one ? panel(esc(one.name), kinds[mode(one.setup)] + ' · ' + esc(pkg(one.setup.serverId)?.version || ''), status(one))
      : gameRows(rows)),
    cancel() + actions +
    (issue ? hot(tr('重新选择'), 'scan', '', 'folder')
      : b.linked && (!b.healthy || switched) ? hot(tr('重新定位'), scan ? 'relinkScan' : 'relink', b.id, 'folder')
       : !b.healthy ? hot(tr('重新校验'), 'verifyBase', b.id, 'refresh') : one ? play(one) : ''),
    true)
}
function scanResult(c) {
  const [title, sub] = verdict(c),
    n = c.checks.filter(x => x.state === 'match').length,
    ok = ['reviewed', 'depot', 'package'].includes(c.verdict)
  const plan = c.extraBackup
  if (plan) {
    actions.moveExtras = () => ask(
      tr('将附加项移入备份'),
      hint(c.directory) +
        group(plan.items.map(item => hint(item)).join('')) +
        hint(tr('备份位置：') + plan.destination) +
        note(tr('Hub 会请求当前游戏和占用文件的窗口正常退出。请完成可能出现的保存提示。移动后将重新检查游戏文件。'), 'warning'),
      tr('确认移动'),
      () => run('moveExtras', { token: plan.token }, result => {
        actions.showExtraResult = () => scanResult(result)
        popup(tr('已移动附加项并重新检查游戏文件'), hint(tr('备份位置：') + plan.destination) +
          hint(verdict(result)[0]), hot(tr('查看检查结果'), 'showExtraResult'))
      }),
      true,
      () => scanResult(c)
    )
  } else delete actions.moveExtras
  const labels = {
    match: tr('一致'),
    size: tr('大小不同'),
    hash: tr('哈希不符'),
    missing: tr('缺失'),
    unreadable: tr('不可读'),
  }
  const playable = c.verdict === 'package'
  const builds = playable ? db.bases.filter(b => b.build === c.build && b.version === c.version && standalone(b)) : []
  const duplicate = builds.find(b => b.healthy && b.source?.toUpperCase() === c.directory.toUpperCase()) ||
    builds.find(b => b.healthy) || builds.find(b => b.linked && db.worlds.some(w=>w.setup.baseId===b.id))
  if (linkedScanIssue(duplicate, c) && !c.service && !ui.pick?.existing) return existingGames(duplicate, c)
  if (duplicate && !ui.pick?.existing && !c.service &&
      (db.worlds.some(w => w.setup.baseId === duplicate.id) || db.backups.some(p => p.setup.baseId === duplicate.id)))
    return existingGames(duplicate, c)
  if (ui.pick?.quick && playable && !c.service && !db.worlds.length && !db.backups.length &&
      model.entry?.canStartFresh !== false) {
    if (duplicate?.linked && duplicate.source?.toUpperCase() !== c.directory.toUpperCase())
      return existingGames(duplicate, c)
    return actions.quickReview(duplicate?.id || '')
  }
  const registration =
    input('extName', tr('登记名称'), (c.directory || c.rootServer).split(/[\\/]/).pop() || tr('外部环境')) +
    button(tr('仅登记目录'), 'register')
  const details =
    (c.directory
      ? group(
          line(tr('识别版本'), esc(c.version || tr('未知')) + ' · ' + esc(c.build || tr('未知构建'))) +
            line(
              tr('关键项'),
              c.checks.length
                ? tag(n + ' / ' + c.checks.length + tr(' 匹配'), ok ? 'good' : 'warm')
                : tr('尚无参考')
            ) +
            (c.total ? line(tr('完整校验范围'), c.total + tr(' 个文件 · ') + bytes(c.bytes)) : '') +
            (c.review
              ? line(tr('社区参考'), c.review === 'reviewed' ? tr('已复核') : tr('候选 · 尚未独立复核'))
              : '')
        )
      : '') +
    (playable ? '' : note(esc(sub), 'warning')) +
    (c.extras.length ? hint(tr('附加项：') + c.extras.join('、')) : '') +
    (c.checks.length
      ? detailBox(
          tr('查看逐项结果'),
          c.checks
            .map(x =>
              line(
                x.path,
                tag(
                  labels[x.state] + (x.fromBackup ? tr(' · 备份') : ''),
                  x.state === 'match' ? 'good' : 'bad'
                )
              )
            )
            .join('')
        )
      : '')
  popup(
    duplicate ? tr('已添加 RF4 ') + c.version : playable ? tr('导入 RF4 ') + c.version : title,
    hint(c.directory || c.rootServer) +
      serverSummary(c.service) +
      (playable
        ? (duplicate
            ? linkedScanIssue(duplicate, c) ? note(esc(nativeText(c.linkReason)), 'warning') : note(
                tr('已使用') +
                  (duplicate.linked ? tr('链接原目录') : tr('独立托管')) +
                  tr('。可直接使用或更改存放方式。')
              )
            : storageOptions(c) + note(esc(sub))) +
          detailBox(tr('查看检查结果'), details) +
          (ui.pick?.existing || c.service
            ? registration
            : detailBox(tr('只登记目录，暂不导入'), registration))
        : details + registration),
    plain(tr('重新选择'), ui.pick?.existing ? 'existing' : ui.pick?.quick ? 'quickPick' : 'scan') +
      (plan ? button(tr('将附加项移入备份'), 'moveExtras') : '') +
      (duplicate
        ? (duplicate.linked ? button(tr('重新定位'), 'relink', duplicate.id) : '') +
          (duplicate.sharedBytes ? button(tr('更改存放方式'), 'storage', duplicate.id) : '') +
          hot(tr('使用已有游戏文件'), 'useBase', duplicate.id)
        : playable
          ? hot(tr('确认导入'), 'importBase')
          : button(tr('完成'), 'close')),
    true
  )
}
Object.assign(actions, {
  lib: library,
  baseGames: id => existingGames(base(id)),
  useBase: id => {
    const pending = ui.pick?.pendingMod
    if (pending && usableBase(base(id))) {
      delete ui.pick.pendingMod
      return newSetup(base(id), () => compose({ choose: true,
        setup: { ...suggest(base(id)), mods: [{ packageId: pending, enabled: true }] } }))
    }
    return db.worlds.some(w => w.setup.baseId === id) || db.backups.some(p => p.setup.baseId === id)
      ? existingGames(base(id)) : actions.fromBase(id)
  },
  relinkScan: id => run('relinkScan', { id }, b => existingGames(b)),
  spaceBackups: id => {
    ui.saveScope = world(id) ? 'world' : 'all'
    go('saves', world(id) ? id : ui.id)
    if (!world(id)) {
      const b = db.backups.findLast(b => b.worldId === id)
      if (b)
        document
          .querySelector('[data-action="saveInfo"][data-value="' + CSS.escape(b.id) + '"]')
          ?.scrollIntoView({ block: 'center' })
    }
  },
  spaceSnapshots: id => {
    go('world', id, 'diagnose')
    $('snapshotHistory')?.scrollIntoView({ block: 'start' })
  },
  historySettings: () =>
    ask(
      tr('存储提醒'),
      backupPreference() +
        hint(
          tr('备份总量达到 1 GiB、单个环境达到 30 条快照，或磁盘可用空间低于 5 GiB 时，存储空间页也会提醒。')
        ) +
        note(tr('仅提醒，所有备份和快照都由你手动管理。')),
      tr('保存设置'),
      () => run('settings', { prefs: { ...db.preferences, keepBackups: Number($('keep').value) } })
    ),
  scan: () => {
    ui.pick = {}
    scanPage()
  },
  existing: () => {
    ui.pick = { existing: true }
    scanPage(true)
  },
  choose: async slot => {
    ui.pick.backup = $('useOld').checked
    const path = await pick(slot === 'manifest' ? 'manifest' : 'folder')
    if (path) ui.pick[slot] = path
    scanPage(ui.pick.existing)
  },
  doScan: () => {
    const s = ui.pick
    if (!s.path && !s.server) {
      toast(tr('请选择客户端目录'))
      $('dialog-title').textContent = tr('请先选择游戏根目录')
      return
    }
    s.backup = $('useOld').checked
    const { pendingMod, ...scan } = s
    return run('scan', scan, scanResult)
  },
  serviceInfo: id => {
    const x = db.externals.find(e => e.id === id)
    popup(x.name, hint(x.check.rootServer) + serverSummary(x.check.service), button(tr('关闭'), 'close'))
  },
  rescan: id => run('rescan', { id }, scanResult),
  register: () => run('register', { name: $('extName').value }, () => library('external')),
  importBase: () =>
    run('base', { linked: !!$('linked')?.checked }, b => {
      library('base')
      if (standalone(b)) actions.useBase(b.id)
      else toast(tr('已保存可复用资源。请检查原游戏目录。'))
    }),
  verifyBase: id =>
    ask(
      tr('重新校验游戏文件'),
      hint(tr('读取受管目录中所有已登记文件。建议在游戏退出后进行，期间不会改写资源。')),
      tr('开始校验'),
      () =>
        run('verifyBase', { id }, b =>
          toast(b.healthy ? tr('游戏文件校验通过') : tr('游戏文件发生变化，已暂停新建'))
        )
    ),
  forget: id =>
    ask(tr('移除外部登记'), hint(tr('只清除资料库中的引用，原目录保持不变。')), tr('确认移除'), () =>
      run('forget', { id })
    ),
  storage: async id => {
    const b = base(id)
    const linked = !b.linked
    const path = linked ? await pick('folder') : ''
    if (linked && !path) return
    ask(
      linked ? tr('改为链接原目录') : tr('改为独立托管'),
      (linked
        ? hint(path) +
          note(
            tr('核对原目录后，最多可释放 ') +
              bytes(b.sharedBytes) +
              tr('。请保留原游戏，更新前先退出游戏并停止本地服务。')
          )
        : note(
            tr('从原目录复制资源，最多需要 ') +
              bytes(b.sharedBytes) +
              tr('。当前可用 ') +
              bytes(model.available) +
              '。'
          )) + hint(tr('所有使用此版本的环境将一起切换，存档和配置保留。请先停止本地服务。')),
      tr('校验并切换'),
      () => run('changeStorage', { id, linked, path }, () => library('base'))
    )
  },
  relink: async (id, resume) => {
    const path = await pick('folder')
    if (path)
      ask(
        tr('重新定位原游戏'),
        hint(path) + note(tr('核对同版本的原游戏目录。全部校验通过后更新来源，现有环境和进度保留。')),
        tr('校验并连接'),
        () => run('relink', { id, path }, typeof resume === 'function' ? resume : () => library('base'))
      )
  },
  baseInfo: id => {
    const b = base(id)
    popup(
      channelName(b) + ' · ' + b.version,
      group(
        line(tr('用途'), standalone(b) ? tr('本地游玩') : tr('旧版资源')) +
          line(tr('来源'), b.steamSource || !standalone(b) ? tr('Steam 游戏目录') : tr('本地游戏目录')) +
          line(tr('存放方式'), b.linked ? tr('链接原目录') : tr('独立托管')) +
          (b.linked ? line(tr('原游戏目录'), esc(b.source)) : '') +
          line(tr('文件状态'), b.healthy ? tag(tr('已校验')) : tag(tr('检查未通过'), 'bad')) +
          line(tr('文件总量'), b.count + tr(' 个 · ') + bytes(b.bytes)) +
          line(tr('可复用'), bytes(b.sharedBytes)) +
          line(tr('构建'), esc(b.build))
      ) + hint(tr('文件总量包含可复用资源。实际占用请查看「存储空间」。')),
      releaseButton(id) +
        refs(id) +
        (b.linked ? button(tr('重新定位'), 'relink', id) : '') +
        button(tr('完整校验'), 'verifyBase', id) +
        hot(tr('完成'), 'close')
    )
  },
  packageInfo: id => {
    const p = pkg(id)
    const r = p.kind === 'server' && db.releases.find(r => r.tag === p.version)
    popup(
      p.label + ' · ' + p.version,
      group(
        line(tr('适用游戏'), esc(p.gameVersion)) +
          line(tr('安装大小'), bytes(p.bytes)) +
          (r ? line(tr('下载包大小'), bytes(r.bytes)) : '') +
          (['enhanced','framework'].includes(p.kind) ? line(tr('增强组件源码'), esc((p.source||p.id).slice(0, 8))) : '')
      ) +
        detailBox(
          tr('校验信息'),
          hint(tr('目录摘要：') + p.digest) + (r ? hint('ZIP SHA-256：' + r.sha256) : '')
        ),
      releaseButton(id) + refs(id) + hot(tr('完成'), 'close')
    )
  },
  refs: id =>
    popup(
      tr('正在使用此版本'),
      usage(id)
        .map(([kind, names]) => bar(names.length + ' ' + kind) + group(names.map(hint).join('')))
        .join(''),
      button(tr('关闭'), 'close')
    ),
  release: id =>
    ask(
      tr('移除闲置组件'),
      note(tr('将从本机资料库中删除这份组件。日后需要重新导入或下载。'), 'warning'),
      tr('确认移除'),
      () => run('release', { id }),
      true
    ),
  compactAssets: () =>
    ask(
      tr('整理共享资源'),
      note(tr('请先退出所有游戏和服务。整理后请使用 Hub 0.1.2 或更新版本启动各环境。')),
      tr('开始整理'),
      () =>
        run('compactAssets', {}, r => {
          spaceSnapshot = { ...r, root: model.root }
          draw()
        })
    ),
  measure: () =>
    run('measure', {}, result => {
      const r = result
      spaceSnapshot = { ...r, root: model.root }
      draw()
      popup(
        tr('空间核算 · ') + time(r.when),
        spaceFacts(r) +
          group(
            line(tr('存档备份 · ') + db.backups.length + tr(' 份'), bytes(sumBytes(r.history.backups))) +
              line(
                tr('搭配快照 · ') + db.snapshots.length + tr(' 条'),
                tr('约 ') + bytes(sumBytes(r.history.snapshots))
              ) +
              line(tr('去重后文件大小'), bytes(r.unique)) +
              line(tr('移除全部闲置项可释放'), bytes(r.idle)) +
              line(tr('修复时保留的独立文件'), bytes(r.history.repair))
          ) +
          (Object.keys(r.idleItems).length
            ? bar(tr('单独移除可释放')) +
              group(
                Object.entries(r.idleItems)
                  .map(([id, size]) => {
                    const x = base(id) || db.packages.find(p => p.id === id)
                    return line((x.label || tr('游戏文件')) + ' ' + x.version, bytes(size))
                  })
                  .join('')
              ) +
              hint(tr('若多项共用一份文件，移除最后一份引用才会释放它占用的空间。'))
            : '') +
          bar(tr('各环境的独立文件')) +
          group(db.worlds.map(w => line(w.name, bytes(r.worlds[w.id]))).join('') || hint(tr('暂无环境'))) +
          hint(tr('按同一卷的文件标识去重，共检查 ') + r.scanned + tr(' 个文件。可释放空间按文件长度估算。')),
        link(tr('查看修复保留项'), 'recovery') + button(tr('完成'), 'close')
      )
    }),
  clear: () =>
    ask(tr('清理下载缓存'), hint(tr('移除所有已下载及未完成的安装包。已安装内容保留。')), tr('清理'), () =>
      run('clear')
    ),
  librarySource: () => downloadOptions(() => library('servers'), actions.close),
  refresh: () => db.preferences.localResourcesOnly ? actions.librarySource() : run('refresh'),
  refreshPreview: () => db.preferences.localResourcesOnly ? actions.librarySource() : run('refresh', { preview: true }),
  downloadAsk: (tag, after, back) => run('inspectServer', { tag }, source => {
    const r = db.releases.find(x => x.tag === tag)
    const done = typeof after === 'function' ? after : () => library('servers')
    actions.offerLocalZip = () => importLocalServer(done)
    actions.serverSource = () => downloadOptions(() => actions.downloadAsk(tag, after, back))
    if (db.preferences.localResourcesOnly && !source.local)
      return popup(tr('本地服务'), hint(tr('已启用仅使用本地资源。请导入本地包，或在设置中关闭此选项。')),
        cancel() + button(tr('自定义更新源'), 'serverSource') + hot(tr('使用本地 ZIP'), 'offerLocalZip', '', 'folder'))
    const invalid = source.kind === 'invalid'
    ask(
      tr('安装纯净版 ') + tag,
      group(
        line(tr('发布方'), source.local ? tr('使用本地服务包') : esc(releaseSource())) +
          line(tr('客户端'), esc(r.gameVersion)) +
          line(tr('下载'), source.local ? '0 B' : bytes(r.bytes))
      ) +
        (invalid ? note(tr('本地服务包校验失败。请选择匹配的原始 ZIP 或明确选择重新下载。'),'warning') : '') +
        (source.received ? hint(tr('已接收 ') + bytes(source.received) + tr('，来源支持时可续传。')) : '') +
        detailBox(tr('校验信息'), hint(source.resourceName || r.name) + hint('SHA-256: ' + (source.resourceHash || r.sha256))) +
        hint(tr('将安装到资料库，已创建的环境继续使用原版本。')) +
        (!source.local ? button(tr('使用本地 ZIP'), 'offerLocalZip', '', '', 'folder') +
          button(tr('自定义更新源'), 'serverSource') : ''),
      source.local ? tr('本地安装') : invalid ? tr('重新下载并安装') : tr('下载并安装'),
      () => run('download', { tag, sha256: source.sha256, network: !source.local }, done),
      false,
      back
    )
  }),
  importServer: () => importLocalServer(),
  autoFramework: () => run('autoFramework', {}, () => library('framework')),
  importFramework: () => importSupport(),
  buildAsk: id => buildSupport(id),
})
async function importLocalServer(after = () => library('servers')) {
  const path = await pick('zip')
  if (path) await run('server', { path }, after)
}
function importSupport(after = () => library('framework'), back = actions.close) {
  actions.supportBack = back
  actions.frameworkSource = async kind => {
    const path = await pick(kind)
    if (path) await run('framework', { path }, after)
  }
  popup(
    tr('导入客户端 MOD 增强版'),
    hint(tr('选择含 BepInEx、dotnet 和 winhttp.dll 的完整客户端运行库，或选择使用该框架的本地客户端目录。')) +
      note(
        tr(
          '仅复制框架运行所需文件和本机互操作程序集。不会带入账号、游戏主程序、私有配置或其他 MOD。请确认运行库来自可信来源。'
        )
      ),
    plain(tr('返回'), 'supportBack') +
      button(tr('选择 ZIP'), 'frameworkSource', 'zip') +
      hot(tr('选择目录'), 'frameworkSource', 'folder')
  )
}
function buildSupport(id, after = () => library('framework'), back = actions.close) {
  actions.supportBack = back
  const shortage = spaceWarning(model.ofcm.buildSpace)
  if (shortage)
    return popup(
      tr('准备 MOD 增强版需要更多空间'),
      shortage,
      cancel() + button(tr('切换资料库'), 'switchRoot')
    )
  actions.goPath = async () => {
    const go = await pick('go')
    if (go) await run('build', { id, go }, after)
  }
  actions.buildNow = () => run('build', { id }, after)
  popup(
    tr('准备服务端 MOD 增强版'),
    group(
      line(tr('上游模拟器'), (model.ofcm.simulatorPin || '').slice(0, 7)) +
        line('OFCM', (model.ofcm.frameworkPin || '').slice(0, 7)) +
        line(tr('自动准备'), 'Git · Go 1.27.3 x64')
    ) +
      note(
        tr(
          '从社区仓库获取固定版本的源码，在独立目录中应用补丁并运行测试，然后编译服务端。首次构建可能需要几分钟。'
        )
      ) +
      link(tr('查看社区来源'), 'ofcm'),
    plain(tr('返回'), 'supportBack') +
      button(tr('指定 go.exe'), 'goPath', id) +
      hot(tr('自动准备并构建'), 'buildNow', id)
  )
}
