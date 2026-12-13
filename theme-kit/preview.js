'use strict'

// Browser-only fixture. The preview never loads bridge.js or start.js.
document.addEventListener('click', event => event.stopImmediatePropagation(), true)
document.addEventListener('change', event => event.stopImmediatePropagation(), true)
window.addEventListener('message', event => {
  if (event.source !== parent) return
  try {
    const { design, state, lang } = event.data
    const { theme, layout } = HubComposition.compile(design, catalog)
    const running = state === 'running', emptyLibrary = state === 'empty', fault = state === 'fault'
    const example = {
      id: 'demo', name: '松林湖畔', created: '2026-04-18', cover: 0,
      setup: { baseId: 'local', serverId: 'stock', mods: [] }, problem: fault ? tr('游戏文件有变化') : '',
    }
    db = {
      preferences: { theme: theme.id, layout: 'sample', language: lang, reducedMotion: true },
      packages: [{ id: 'stock', kind: 'server', gameVersion: '4.0', version: '1.0' }],
      bases: emptyLibrary ? [] : [{ id: 'local', channel: 'standalone-win64', proof: 'package', healthy: true, version: '4.0' }],
      worlds: emptyLibrary ? [] : [example], pending: [], community: [], backups: [], releases: [],
      events: emptyLibrary ? [] : ['backup', 'create'].map((task, i) =>
        ({ task, state: 'ok', worldId: 'demo', when: '2026-04-18T1' + (8 - i) + ':30:00' })),
    }
    live = { busy: running, ready: running, worldId: running ? 'demo' : '', status: running ? 'game' : 'idle' }
    model = {
      root: '', version: '0.4.2', ofcm: {api:'1', compatibleBuilds:[]}, available: 386 * 1024 ** 3, saveIds: ['demo'],
      controls: { demo: { current: running, panel: running, primary: running ? 'returnGame' : fault ? 'diagnose' : 'resume',
        status: running ? 'game' : fault ? 'fault' : 'idle' } },
      appearance: { layouts: layout ? [{ ...layout, id: 'sample' }] : catalog.layouts,
        themes: catalog.themes.map(t => t.id === theme.id ? theme : t) },
    }
    draw()
    document.body.style.setProperty('--landscape', theme.landscape ? 'url("' + images['scenes/' + theme.landscape + '.svg'] + '")' : '')
    for (const el of main.querySelectorAll('img')) el.src = images[el.getAttribute('src')]
    parent.postMessage({ status: 'rendered' }, '*')
  } catch (err) {
    parent.postMessage({ status: 'error', detail: err.message }, '*')
  }
})
parent.postMessage({ status: 'ready' }, '*')
