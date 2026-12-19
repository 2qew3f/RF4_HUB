'use strict'

const environmentLabels = labels({
  archived: ['已归档', 'neutral'], launching: ['游戏启动中'], game: ['游戏运行中'],
  joining: ['等待登录'], ready: ['服务已就绪'], partial: ['部分服务运行中'],
  waiting: ['等待服务就绪'], fault: ['需要检查', 'bad'], legacy: ['Steam · 仅保留', 'neutral'],
  busy: ['等待切换', 'warm'], idle: ['可以启动'],
})
const environmentButtons = labels({
  unarchive: ['取消归档', 'archive', '', ''],
  progress: ['Hub 正在准备', 'diagnose', 'info', ''],
  returnGame: ['返回游戏', 'returnGame', 'play'],
  focusLogin: ['返回 Hub 登录窗口', 'focusLogin', 'external'],
  checkFiles: ['检查游戏文件', 'lib', 'refresh'],
  copy: ['创建本地副本', 'standaloneCopy', 'copy'],
  addGame: ['添加游戏文件', 'standaloneCopy', 'copy'],
  login: ['启动游戏', 'login', 'play'],
  inspect: ['查看 Hub 状态', 'diagnose', 'info'],
  startService: ['启动 Hub 服务', 'start', 'play'],
  diagnose: ['检查环境', 'diagnose', 'refresh'],
  blocked: ['查看启动条件', 'blocked', 'info'],
  start: ['启动游戏', 'start', 'play'],
  resume: ['继续游戏', 'start', 'play'],
})
const controlsFor = w => model.controls[w.id]
const needsModReview = w => !controlsFor(w).current && model.modDrift?.includes(w.id)
function status(w) {
  if (needsModReview(w)) return tag(tr('待核对 MOD'),'warm')
  const [label, tone] = environmentLabels[controlsFor(w).status]
  return tag(label, tone)
}
function play(w) {
  if (needsModReview(w)) return hot(tr('核对后台 MOD'),'reviewMods',w.id,'refresh')
  if (live.lan && controlsFor(w).current && controlsFor(w).primary === 'login')
    return hot(tr('管理房间'), 'invitations', w.id, 'server')
  const [label, action, glyph, css = 'hot'] = environmentButtons[controlsFor(w).primary]
  return button(label, action, action === 'lib' ? 'base' : w.id, css, glyph)
}
function stopButton(w) {
  const control = controlsFor(w)
  return control?.current ? button(tr(live.lan ? '停止开服' : '关闭环境'), 'stop', w.id, 'stopEnv', 'power') : ''
}
function runningActions(w) {
  return (controlsFor(w).panel ? button(tr('服务状态'), 'controller', w.id, '', 'server') : '') + stopButton(w)
}
const cover = n => 'lake' + (coverNames()[n] ? n : 0)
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
  const custom = typeof freeLayout === 'function' && freeLayout('world-card', {
    'world.cover':'<button class="cover ' + cover(w.cover) + '" data-action="world" data-value="' +
      esc(w.id) + '" aria-label="' + esc(w.name) + '">' + status(w) + (w.pinned ? icon('pin') : '') + '</button>',
    'world.name':button(w.name,'world',w.id,'plain','arrow'),
    'world.summary':'<small>' + kinds[mode(w.setup)] + ' · ' + counts(w.setup) + tr(' 个 MOD') + '</small>',
    'world.actions':'<div class="actions">' + controls + '</div>'
  })
  if (custom) return '<article class="ffItem">' + custom + '</article>'
  return '<div class="runningCard">' + cardBody + '<div class="runStrip">' + controls + '</div></div>'
}
const addCard = () =>
  '<button class="blank art boat" data-action="new">' +
  icon('plus') +
  (tr('创建环境') + '<small>' + tr('选择游戏文件、导入或复制') + '</small></button>')
