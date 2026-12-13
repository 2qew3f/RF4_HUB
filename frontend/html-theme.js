'use strict'

// Same template parser in the SDK, desktop and preview; only host code creates live nodes.
const HtmlTheme = (() => {
  const tags = new Set(('main section header footer aside nav article div h1 h2 h3 h4 h5 h6 p small span ' +
    'i b strong em code time ol ul li dl dt dd label figure figcaption img br hr button mark sup sub').split(' '))
  const fields = new Set(['number','name','edition','count','status','lastRun','gameVersion','serverVersion','region','backupCount','lastBackup','modNames','saveState'])
  const counts = new Set(['worlds','mods','packages','backups','available','events','pending','themes','version','worldsLabel','backupsLabel','modsLabel','packagesLabel','availableLabel','pendingLabel','themesLabel','clientLabel','serverLabel','lastRunLabel','lastBackupLabel','saveLabel','regionLabel','statusLabel'])
  const actions = new Set(['mods','saves','worlds','library','select','configure'])
  const escape = message => { throw Error(message) }

  function css(source) {
    const s = source.replace(/\/\*[\s\S]*?\*\//g,'')
    if (/\\|:host|::(?:slotted|part)|\b(?:url|image|src|image-set|paint|element|attr|cross-fade)\s*\(|@(?!media\b|container\b|keyframes\b)|!\s*important|position\s*:\s*fixed|(?:^|[;{])\s*behavior\s*:/i.test(s))
      escape('CSS: only local, scoped rules')
    let depth = 0
    for (const c of s) {
      if (c === '{' && ++depth > 6 || c === '}' && --depth < 0) escape('CSS: braces')
    }
    if (depth) escape('CSS: braces')
    return s
  }

  // Public control parts. Authors never supply selectors into the host document.
  const parts = {
    primary:'button.hot', launch:'[data-component="launch.actions"] button.hot',
    secondary:'[data-component="launch.actions"] button:not(.hot,.stopEnv)',
    pager:'.carousel button', shortcut:'.shortcuts button', storage:'.homeStorage',
    navigation:'#sidebar nav button', current:'#sidebar nav button.active',
    tab:'.tabs button', active:'.tabs button.active', option:'.choiceCheck',
    selected:'.choiceCheck:has(input:checked)', item:'.choiceItem', chosen:'.choiceItem:has(input:checked)',
    field:'.field :is(select,input:not([type=checkbox],[type=radio]))', section:'.panel', group:'.group',
    ornament:'.ffBlock:not([data-variant=tiles]) :is(.panel,.activity>div,.homeStorage)',
    row:'.activity>div', cover:'.ffItem button.cover', empty:'button.blank', switch:'.editionSwitch',
    mod:'[data-component="mod.actions"] button:not(.plain)', preference:'.switchRow',
    dialog:':is(#dialog,.sampleDialog)>header', footer:':is(#dialog,.sampleDialog)>footer'
  }
  function controls(source) {
    const rules = []
    const safe = css(source).replace(/([^{}]+)\{([^{}]*)\}/g, (_,target,body) => {
      const selectors = target.split(',').map(key => {
        const m = /^([a-z]+)(:(?:hover|active|focus-visible|focus-within))?(:(?:icon|shine))?$/.exec(key.trim())
        if (!m || !Object.hasOwn(parts,m[1])) failControl(key)
        if (m[1] === 'ornament' && m[3]) failControl(key)
        return 'body.freeTheme.authored:not([hidden])' + (m[1] === 'launch' || m[1] === 'secondary' ? ' rf4-view' : '') +
          ' ' + parts[m[1]] + (m[2] || '') + (m[1] === 'ornament' ? '::before' : m[3] === ':icon' ? ' > .icon' : m[3] === ':shine' ? '::after' : '')
      })
      const declarations = body.split(';').map(d => d.trim()).filter(Boolean).map(d => {
        const match = /^([a-z-]+)\s*:\s*([^:{};!@]+)$/.exec(d)
        if (!match) failControl(d)
        const [,key,value] = match
        if (!/^(?:background(?:-color|-image|-size|-position)?|color|text-shadow|border(?:-(?:left|bottom|right|top|radius|color|style|width))?|box-shadow|transition|transform|letter-spacing|font-weight|text-decoration|text-underline-offset|transform-origin)$/.test(key))
          failControl(key)
        if (key === 'transform' && !target.split(',').every(t=>/:shine\s*$/.test(t))) {
          const moves = value.trim().split(/\s+/)
          const names = new Set(moves.map(move => move.split('(')[0]))
          if (value.trim() !== 'none' && (moves.length !== names.size ||
              moves.some(move => !/^(?:translate[XY]\(-?(?:\d|1[0-2])px\)|scale\((?:0?\.9\d?|1(?:\.0\d)?)\)|rotate\(-?(?:\d|1[0-2])deg\))$/.test(move)))) failControl(value)
        }
        return key + ':' + value
      })
      rules.push(selectors.join(',\n') + '{' + declarations.join(';') + '}')
      return ''
    })
    if (safe.trim() || rules.length > 120) failControl('syntax')
    return rules.join('\n')
  }
  function failControl(key) { escape('controls.css: ' + key.slice(0,60)) }

  function parse(text, page, registry, assets, common) {
    const slots = [], used = new Set(), roots = []
    const stack = [{ children:roots }]
    let styles = common, count = 0, pictures = 0, each = false
    const source = text.replace(/<!--[\s\S]*?-->/g,'').replace(/<style>([\s\S]*?)<\/style>/gi, (_,s) => {
      styles += '\n' + css(s)
      return ''
    }).replace(/<!doctype html>|<\/?(?:html|head|body)(?: lang="[a-zA-Z-]+")?>|<meta charset="utf-8"\s*\/?>|<title>[^<>]*<\/title>/gi,'')
    const re = /<(\/?)([a-z][a-z0-9]*)((?:\s+[a-z-]+="[^"<>]*")*)\s*(\/?)>|[^<]+/gy
    let pos = 0
    while (pos < source.length) {
      re.lastIndex = pos
      const token = re.exec(source)
      if (!token || ++count > 550 || stack.length > 16) escape('HTML @' + pos)
      pos = re.lastIndex
      const [raw,close,tag,attrs,end] = token
      const parent = stack.at(-1)
      if (!tag) {
        if (raw.trim()) parent.children.push(raw)
        continue
      }
      if (close) {
        if (attrs || end || stack.length < 2 || stack.pop().tag !== tag) escape('/' + tag)
        continue
      }
      if (!tags.has(tag) || parent.tag === 'button') escape(tag)
      const a = Object.create(null)
      for (const [,key,value] of attrs.matchAll(/([a-z-]+)="([^"]*)"/g)) {
        if (!/^(?:class|alt|aria-label|data-(?:action|text|art|slot|variant|each|row))$/.test(key) || key in a || !value && key !== 'alt') escape(key)
        a[key] = value
      }
      const slot = a['data-slot'], repeat = a['data-each'], action = a['data-action']
      const inside = stack.some(x => x.a?.['data-each'])
      if (repeat && (each || repeat !== 'worlds' || page !== 'home')) escape('data-each')
      if (repeat) each = true
      if (a['data-row'] && (!inside || tag !== 'div' || !['play','configure'].includes(a['data-row']) ||
          used.has(a['data-row']))) escape('data-row')
      if (a['data-row']) used.add(a['data-row'])
      const selectName = action === 'select' && a['data-text'] === 'name'
      if ([a['data-row'], slot, repeat, action, a['data-art'], !selectName && a['data-text']].filter(Boolean).length > 1) escape(tag)
      if (slot) {
        if (inside || used.has(slot) || !Object.hasOwn(registry,slot) ||
            !['div','section','aside','article','header','nav','footer','main'].includes(tag)) escape('slot: ' + slot)
        const variant = a['data-variant'] || registry[slot].variants[0]
        if (!registry[slot].variants.includes(variant)) escape(slot + ': ' + variant)
        slots.push({name:slot,variant})
        used.add(slot)
      } else if (a['data-variant']) escape('data-variant')
      if (a['data-text'] && (!counts.has(a['data-text']) && (!fields.has(a['data-text']) || !['home','launch'].includes(page)))) escape('data-text')
      if (repeat && tag === 'button') escape(tag)
      if (tag === 'button' ? (!actions.has(action) || (action === 'select') !== inside) : action) escape('button')
      if (tag === 'img' ? !Object.hasOwn(assets,a['data-art']) || ++pictures>4 || inside : a['data-art']) escape('data-art')
      const node = { tag, a, children:[] }
      parent.children.push(node)
      if (!end && !['img','br','hr'].includes(tag)) stack.push(node)
    }
    if (stack.length !== 1 || !roots.length) escape('HTML: unclosed element')
    for (const [key,spec] of Object.entries(registry))
      if (spec.required && !used.has(key)) escape('missing ' + key)
    function check(node) {
      if (typeof node === 'string') return
      if ((node.a['data-row'] || node.a['data-slot'] || node.a['data-text']) && node.children.length) escape('binding must be empty')
      node.children.forEach(check)
    }
    roots.forEach(check)
    return { html:true, roots, styles, slots, rows:['play','configure'].filter(x=>used.has(x)) }
  }
  return {parse,css,controls}
})()
if (typeof module !== 'undefined') module.exports = HtmlTheme
