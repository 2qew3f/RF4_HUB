// Synchronous desktop regression in a disposable in-memory model. Never post fixture data.
;(() => {
  const original = { db, live, draft, diagnostics: model.diagnostics, ui: { ...ui } }
  const expect = (ok, label) => {
    if (!ok) throw Error(label)
  }
  try {
    const paths = ['Assembly-CSharp.dll', 'Il2Cppmscorlib.dll', 'UnityEngine.CoreModule.dll']
      .map(file => 'BepInEx/interop/' + file).join(', ')
    for (const language of ['en', 'fr', 'ru']) {
      db = { ...original.db, preferences: { ...original.db.preferences, language } }
      const message = nativeText('该 OFCM 包需要本地互操作组件。请补齐 ' + paths + ' 后选择完整的客户端目录。')
      expect(message.includes(paths) && !/[一-龥]/.test(message), 'Localized interop warning ' + language)
    }
    db = original.db
    const version = '4.0.25034'
    const steam = { id: 'steam', healthy: true, version, channel: 'steam-win64' }
    const game = { ...steam, id: 'local', channel: 'standalone-win64', proof: 'package' }
    live = { busy: false }
    db = { ...db, worlds: [], backups: [], packages: [], bases: [steam] }
    go('home', '')
    expect(main.querySelector('.hero .hot').dataset.action === 'scan', 'Legacy records need a rescan')
    const scan = {
      version,
      verdict: 'package',
      directory: 'X:/Game',
      checks: [],
      extras: [],
      bytes: 5000,
      linkableBytes: 4000,
      build: 'qa',
    }
    scanResult(scan)
    expect($('linked').checked && !$('managed').checked, 'Prefer eligible links')
    $('managed').click()
    expect(!$('linked').checked, 'Allow switching to managed copy')
    scanResult({ ...scan, linkableBytes: 0, linkReason: 'NTFS' })
    expect(
      $('linked').disabled && $('managed').checked && dlg.textContent.includes('NTFS'),
      'Explain disabled links'
    )
    dlg.close()
    db.bases.push(game)
    const stock = { id: 'stock', gameVersion: version, kind: 'server', version: model.ofcm.stock }
    const mod = {
      id: 'sample',
      name: 'Sample',
      gameVersion: '*',
      client: true,
      server: true,
      apiVersion: model.ofcm.api,
      dependencies: [],
      version: '1',
    }
    db.packages = [
      { ...stock, id: 'other', gameVersion: 'other', version: 'v9' },
      { ...stock, kind: 'enhanced', id: 'enhanced' },
      stock,
      { ...stock, kind: 'framework', id: 'loader' },
      { id: 'sample', kind: 'mod', mod },
    ]
    const installed = db.packages
    db.packages = []
    db.releases = [{ gameVersion: version, tag: model.ofcm.stock, bytes: 100 }]
    actions.new()
    $('envName').value = 'Deferred'
    actions.switchEdition('client')
    actions.switchEdition('server')
    expect(
      mode(draft.setup) === 3 && db.packages.length === 0 && $('envName').value === 'Deferred',
      'Pure draft, deferred components'
    )
    actions.switchEdition('server')
    actions.switchEdition('client')
    expect(
      draft.setup.serverId === '@stock:' + model.ofcm.stock && mode(draft.setup) === 0,
      'Return to deferred stock'
    )
    db.packages = installed
    const setup = suggest()
    expect(
      setup.serverId === stock.id && setup.baseId === game.id,
      'Match the game before choosing a service'
    )
    db.backups = [{ setup, name: 'Backup', id: '1', created: '2026-01-01' }]
    draw()
    expect(main.querySelector('.hero [data-action=allSaves]'), 'Restore must be discoverable without worlds')
    actions.new()
    $('envName').value = 'Example'
    actions.draftMods()
    $('chooseMod0').click()
    actions.useMatch()
    expect(mode(draft.setup) === 3 && $('envName').value === 'Example', 'Dual Mod and draft name')
    actions.switchEdition('server')
    expect(dlg.textContent.includes('同时停用 1 个 MOD'), 'Disabling a side needs consent')
    actions.stopAffected()
    expect(mode(draft.setup) === 1 && !draft.setup.mods[0].enabled, 'Keep the other loader and disabled slot')
    actions.switchEdition('client')
    expect(mode(draft.setup) === 0, 'Both sides return to pure')
    $('keepPure').click()
    actions.switchEdition('server')
    expect(dlg.textContent.includes('已锁定') && mode(draft.setup) === 0, 'Protect server')
    actions.draftBack()
    $('keepPure').click()
    actions.draftMods()
    $('chooseMod0').click()
    actions.useMatch()
    expect(mode(draft.setup) === 0, 'Removing the Mod must release inferred components')
    const ok = { setup, name: 'Playable', id: '2', created: '2026-01-01', cover: 0 }
    db.worlds = [{ ...ok, id: '1', pinned: true, problem: 'Files changed' }, ok]
    draw()
    expect(main.querySelector('.hero .hot').dataset.value === ok.id, 'Prefer playable to broken pinned world')
    const next = main.querySelector('.carousel button:last-child')
    actions.showWorld('1', next)
    expect(main.querySelector('.hero .hot').dataset.action === 'diagnose', 'Carousel respects broken worlds')
    live = { ...live, worldId: ok.id, ready: true, busy: true, status: 'service' }
    draw()
    expect(!main.querySelector('.carousel') && main.querySelector('.hero [data-action=stop]').dataset.value === ok.id,
      'The live environment keeps its stop action')
    live = original.live
    db.community = [{ id: 'demo.id', name: 'Example', author: 'Example Team' }]
    model.diagnostics = {}
    go('world', ok.id, 'diagnose')
    receive({ data: { type: 'diagnostic', update: { worldId: ok.id, notify: true, runs: [{
      started: '2026-01-01', game: version, server: 'v0.1.13', client: '0.8.0',
      mods: [{ id: 'demo.id', version: '1.2.3' }],
      findings: [
        { source: 'LogOutput.log', code: 'mod', modId: 'demo.id', severity: 'error', count: 3, exceptionType: 'MissingMethodException' },
        { source: 'Player.log', code: 'overlay-il', severity: 'error', count: 1 },
      ],
    }] } } })
    expect(main.textContent.includes('Example Team') && main.textContent.includes('OFCM 客户端维护者'), 'Issue routing')
    actions.feedback('0:0')
    expect(dlg.textContent.includes('demo.id@1.2.3') && dlg.textContent.includes('MissingMethodException') &&
      !dlg.textContent.includes('Player.log'), 'Focused feedback uses original versions')
    dlg.close()
    db.preferences = { ...db.preferences, keepBackups: 3 }
    const point = { ...ok, worldId: ok.id, bytes: 1024, digest: 'matched' }
    db.backups = Array.from({ length: 4 }, (_, i) => ({ ...point, id: String(i) }))
    db.snapshots = Array.from({ length: 30 }, (_, i) => ({ ...point, id: String(i), reason: 'edit' }))
    const report = historyUsage()
    expect(report.total === 4096 && report.warnings.some(x => x.includes('超过 3 份')) &&
      report.warnings.some(x => x.includes('30 条')), 'History thresholds')
    db.packages.push({ ...mod, kind: 'mod', id: 'archivedMod', label: 'Archived Example' })
    db.snapshots[0].setup = { ...setup, mods: [{ packageId: 'archivedMod', enabled: true }] }
    const measured = historyPanel({ history: { historyPackages: 300, backups: {}, snapshots: {}, progress: {}, nextBackup: {} } })
    expect(measured.includes('Archived Example') && measured.includes('data-action="refs"'), 'Explain components retained by history')
    live = { busy: false }
    go('saves', ok.id)
    actions.saveScope('transfer')
    expect($('transferBackup')?.options.length === 4 && $('transferTarget')?.value === '1' &&
      transferRequest().mode === 'sql' && !$('transferName'), 'Migration defaults to SQL and excludes its source')
    main.querySelector('.storageChoices input[value=copy]').click()
    expect(transferRequest().mode === 'copy' && !!$('transferName'), 'New environment is opt-in')
    main.querySelector('.storageChoices input[value=replace]').click()
    expect(transferRequest().mode === 'replace' && !$('transferName'), 'Replacement must be explicitly requested')
    ui.lib = 'space'
    go('library')
    expect(main.textContent.includes('较早备份 1 份') && main.textContent.includes('4 份备份的进度'), 'Storage summary')
    actions.spaceBackups(ok.id)
    expect(main.textContent.includes('进度相同') && main.querySelectorAll('[data-action=deleteSave]').length === 4, 'All restore points retained')
    actions.spaceSnapshots(ok.id)
    expect(!!$('snapshotHistory'), 'Jump to snapshot history')
    return 'ok'
  } catch (e) {
    return String(e)
  } finally {
    dlg.close()
    model.diagnostics = original.diagnostics
    db = original.db
    live = original.live
    draft = original.draft
    Object.assign(ui, original.ui)
    draw()
  }
})()
