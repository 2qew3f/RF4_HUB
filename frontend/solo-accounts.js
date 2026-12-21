'use strict'

// This state only exists while a local sign-in dialog is open. Passwords live
// in the input fields until submission, never in model, history or retry state.
let soloDialog = null

function soloLoginTools(prompt) {
  return '<div class="soloLogin">' +
    (prompt.defaultPlayer ? '<div class="soloTools"><span>' + esc(tr('初始玩家')) +
      '　<bdi>player / player123</bdi></span>' + button(tr('填入默认账号'), 'soloFill') + '</div>' : '') +
    '<div class="soloTools">' + plain(tr('账号管理'), 'soloOpen', '', 'prefs') +
    plain(tr('创建账号'), 'soloOpen', 'create', 'plus') + '</div></div><div id="soloError" role="alert"></div>'
}
const soloSecret = (id, label, max = 64) => '<label class="field">' + esc(label) +
  '<input type="password" id="' + id + '" maxlength="' + max + '" autocomplete="new-password"></label>'
const soloBack = () => plain(tr('返回登录'), 'soloBack', '', 'back')
const soloError = message => {
  const box = $('soloError')
  if (box) {
    box.innerHTML = note(esc(message), 'warning')
    box.scrollIntoView({ block: 'nearest' })
  }
}

function soloReturn(account, notice) {
  const s = soloDialog
  if (!s || s.busy) return
  playerResult({ worldId: s.id, signIn: { ...s.prompt, account: account ?? s.prompt.account, reason: '' } }, s.id, notice)
}

function soloEnter(id, action) {
  $(id).onkeydown = event => {
    if (event.key === 'Enter' && !event.isComposing) {
      event.preventDefault()
      dlg.querySelector('[data-action="' + action + '"]').click()
    }
  }
}

function soloList() {
  const s = soloDialog
  if (!s || s.busy) return
  popup(tr('账号管理') + ' · ' + world(s.id).name,
    '<div class="soloTools">' + input('soloSearch', tr('查找账号或角色名')) +
      hot(tr('创建账号'), 'soloEdit', '', 'plus') + '</div>' +
    '<div id="soloRows" class="soloRows"></div><div id="soloError" role="alert"></div>',
    soloBack() + plain(tr('刷新'), 'soloOpen', '', 'refresh'), true, '', actions.soloBack)
  const render = () => {
    const query = $('soloSearch').value.trim().toLowerCase()
    const rows = s.rows.filter(r => (r.account + ' ' + r.profile).toLowerCase().includes(query))
    $('soloRows').innerHTML = rows.map(r => {
      const type = r.kind === 'admin' ? tr('管理员 · 仅限后台') : r.kind === 'gateway' ? tr('初始玩家') : tr('玩家账号')
      return '<div class="soloRow"><div><strong><bdi>' + esc(r.account) + '</bdi></strong>' +
        (r.disabled ? ' ' + tag(tr('已停用'), 'warn') : '') + '<small>' + esc(type) +
        (r.profile ? ' · <bdi>' + esc(r.profile) + '</bdi>' : '') + '</small></div><div class="actions">' +
        (r.kind === 'admin' || r.disabled ? '' : plain(tr('使用账号'), 'soloUse', r.key)) +
        button(tr('修改密码'), 'soloEdit', r.key) + '</div></div>'
    }).join('') || hint(tr('没有匹配的账号。'))
  }
  $('soloSearch').oninput = render
  render()
}

function soloEdit(key) {
  const s = soloDialog
  if (!s || s.busy) return
  const row = key && s.rows.find(r => r.key === key)
  if (key && !row) return
  const back = s.create ? actions.soloBack : soloList
  popup(row ? tr('修改密码') + ' · ' + row.account : tr('创建账号'),
    (row ? (row.kind === 'player' ? hint(tr('仅修改密码，保留角色、进度和账号状态。')) :
      note(esc(tr('密码将写入此存档的服务端配置，重启本地服务后生效。')))) :
      input('soloName', tr('玩家账号'), '', '', 20) + hint(tr('账号须为 3 至 20 位英文字母、数字或下划线。'))) +
    (row && row.kind !== 'admin' ? hint(tr('改密后将清除此账号在本机保存的旧密码。')) : '') +
    soloSecret('soloPassword', tr('新密码')) + hint(tr('密码须为 6 至 64 个 UTF-8 字节，不能包含控制字符。')) +
    soloSecret('soloRepeat', tr('确认新密码')) + '<div id="soloError" role="alert"></div>',
    plain(tr('返回'), 'dialogBack', '', 'back') +
    hot(row ? tr('确认修改') : tr('创建账号'), 'soloSave', key, 'check'), false, '', back)
  soloEnter('soloRepeat', 'soloSave')
}

async function soloRequest(action, fields = {}) {
  const s = soloDialog
  if (!s || s.busy || job || !dlg.open) return
  s.busy = true
  const controls = [...dlg.querySelectorAll('button,input')].filter(el => !el.disabled)
  for (const el of controls) el.disabled = true
  const cancel = dlg.oncancel
  dlg.oncancel = e => e.preventDefault()
  const error = $('soloError')
  error.textContent = tr('正在处理')
  const unlock = () => {
    s.busy = false
    dlg.oncancel = cancel
    for (const el of controls) el.disabled = false
    error.textContent = ''
  }
  let result
  try {
    const pending = post(action, { id: s.id, token: s.token, ...fields })
    fields = {}
    for (const field of dlg.querySelectorAll('input[type=password]')) field.value = ''
    result = await pending
  } catch (e) {
    if (s === soloDialog && dlg.open) {
      unlock()
      soloError(nativeText(e.message))
    }
    return
  }
  if (s !== soloDialog || !dlg.open) return
  unlock()
  if (result.login) {
    popup(tr('验证本地管理员') + ' · ' + world(s.id).name,
      hint(tr('此存档已设置管理密码，验证后可以创建账号和修改密码。')) +
      '<strong><bdi>' + esc(result.login) + '</bdi></strong>' + soloSecret('soloPassword', tr('管理密码'), 256) +
      '<div id="soloError" role="alert"></div>', soloBack() + hot(tr('验证'), 'soloVerify'), false, '', actions.soloBack)
    s.admin = result.login
    if (result.denied) soloError(tr('管理账号或密码不正确，或授权已过期。'))
    soloEnter('soloPassword', 'soloVerify')
  } else if (result.accounts) {
    s.rows = result.accounts
    if (s.create) soloEdit('')
    else soloList()
  } else {
    const warning = result.forgetFailed ? tr('未能清除旧密码，请在单机账号中移除已保存的登录信息。') : ''
    if (result.restart) {
      return popup(tr('密码已保存'), note(esc(tr('重启本地服务后新密码才会生效。重启不会打开游戏。'))) +
        (warning ? note(esc(warning), 'warning') : ''), plain(tr('稍后重启'), 'close') +
        hot(tr('重启并返回登录'), 'soloRestart', '', 'refresh'))
    }
    const notice = action === 'soloCreate' ? tr('账号已创建，请输入刚设置的密码。') :
      result.disabled ? tr('密码已修改。账号仍处于停用状态。') : tr('密码已修改，请输入新密码。')
    soloReturn(result.disabled ? '' : result.account, notice + (warning ? ' ' + warning : ''))
  }
}

Object.assign(actions, {
  soloPrompt: id => {
    if ($('favoritePassword')) $('favoritePassword').value = ''
    return run('soloPrompt', { id }, state => {
      playerResult(state, id)
      return actions.soloOpen()
    })
  },
  soloFill: () => {
    if (!soloDialog?.prompt.defaultPlayer || !$('playerPassword')) return
    $('playerAccount').value = 'player'
    $('playerPassword').value = 'player123'
    dlg.querySelector('[data-action=playerLogin]').focus()
  },
  soloOpen: mode => {
    if (!soloDialog || soloDialog.busy) return
    if ($('playerAccount')) soloDialog.prompt = { ...soloDialog.prompt, account: $('playerAccount').value.trim() }
    soloDialog.create = mode === 'create'
    return soloRequest('soloAccounts')
  },
  soloVerify: () => soloRequest('soloAdminLogin', { account: soloDialog.admin, password: $('soloPassword').value }),
  soloBack: () => soloReturn(),
  soloUse: key => {
    const row = soloDialog?.rows?.find(r => r.key === key)
    if (row && !row.disabled && row.kind !== 'admin') soloReturn(row.account)
  },
  soloEdit,
  soloSave: key => {
    if (!soloDialog || soloDialog.busy || !$('soloRepeat')) return
    const account = $('soloName')?.value.trim()
    const password = $('soloPassword').value
    if (!key && !/^[A-Za-z0-9_]{3,20}$/.test(account || '')) return soloError(tr('账号须为 3 至 20 位英文字母、数字或下划线。'))
    const bytes = new TextEncoder().encode(password).length
    if (bytes < 6 || bytes > 64 || /[\x00-\x1f\x7f-\x9f]/.test(password)) return soloError(tr('密码须为 6 至 64 个 UTF-8 字节，不能包含控制字符。'))
    if (password !== $('soloRepeat').value) return soloError(tr('两次输入的密码不一致。'))
    return key ? soloRequest('soloReset', { target: key, password }) : soloRequest('soloCreate', { account, password })
  },
  soloRestart: () => {
    const { id, token } = soloDialog
    return run('soloRestart', { id, token }, state => playerResult(state, id, tr('本地服务已重启，新密码已生效。')))
  },
})
