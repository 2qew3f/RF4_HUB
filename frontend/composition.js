'use strict'

// The public API is data. No WebView, DOM or application state is needed to validate a design.
const HubComposition = (() => {
  const slots = {
    'home.currentEnvironment': { name: '当前环境', min: 6, required: true, variants: ['landscape', 'compact'] },
    'home.shortcuts': { name: '常用操作', min: 4, required: true, variants: ['auto', 'list'] },
    'home.recentActivity': { name: '最近动态', min: 5, required: false, variants: ['standard', 'compact'] },
    'home.storage': { name: '可用空间', min: 4, required: false, variants: ['standard', 'compact'] },
  }
  // Editor, validator and renderer share these per-page component contracts.
  const pages = {
    mods: {
      'mods.sources': { name: '资源来源', min: 6, required: true, variants: ['standard', 'compact'] },
      'mods.search': { name: '搜索 MOD', min: 4, required: true, span: 8, variants: ['standard', 'compact'] },
      'mods.side': { name: '运行位置', min: 3, required: true, span: 4, variants: ['standard', 'compact'] },
      'mods.notice': { name: '来源提示', min: 6, variants: ['standard', 'compact'] },
      'mods.results': { name: 'MOD 列表', min: 6, required: true, variants: ['auto', 'grid', 'list', 'compact'] },
    },
    worlds: {
      'worlds.filter': { name: '环境筛选', min: 6, required: true, span: 7, variants: ['standard', 'compact'] },
      'worlds.actions': { name: '环境操作', min: 4, required: true, span: 5, variants: ['standard', 'compact'] },
      'worlds.items': { name: '环境列表', min: 6, required: true, variants: ['grid', 'list', 'compact'] },
    },
    library: {
      'library.files': { name: '游戏文件', min: 6, required: true, variants: ['landscape', 'compact'] },
      'library.versions': { name: '游戏版本', min: 6, required: true, variants: ['list', 'compact'] },
      'library.tips': { name: '存储说明', min: 5, variants: ['standard'] },
    },
  }
  const pageDefaults = page => Object.entries(pages[page]).map(([component, spec]) => ({
    component, span: spec.span || 12, variant: spec.variants[0],
  }))
  const defaults = ['home.currentEnvironment', 'home.shortcuts', 'home.recentActivity']
    .map(component => ({ component, span: 12 }))
  // The first value of each list is the single stock behavior for every skin.
  const flowOptions = {
    config: ['stack', 'aside', 'desk'],
    installed: ['list', 'grid', 'rail'],
    chooser: ['modal', 'drawer'],
    collection: ['list', 'grid', 'rail'],
    detail: ['modal', 'drawer'],
    review: ['columns', 'stack'],
  }
  function flow(base, overrides = {}) {
    return Object.fromEntries(Object.entries(flowOptions).map(([key, values]) => {
      const fallback = values.includes(base?.[key]) ? base[key] : values[0]
      return [key, values.includes(overrides?.[key]) ? overrides[key] : fallback]
    }))
  }
  const styles = ['default', 'paper', 'pill', 'rounded']
  const scenes = catalog => [...new Set(catalog.themes.filter(t=>t.mode==='light' && t.landscape).map(t=>t.landscape))]
  const colors = ['base', 'ink', 'soft', 'accent', 'wash', 'line', 'nav', 'sun', 'panel', 'deep', 'inset', 'btn']
  const object = value => value && typeof value === 'object' && !Array.isArray(value)
  function fields(value, allowed, path) {
    if (!object(value)) throw Error(path + ' 需要一个对象')
    for (const key of Object.keys(value))
      if (!allowed.includes(key)) throw Error(path + ' 不支持字段：' + key)
  }
  // The editor reports errors. At runtime a newer optional block may simply be skipped.
  const home = (items, strict = false) => validate(items, slots, 'layout.home', strict)
  function validate(items, slots, path, strict = true) {
    if (!Array.isArray(items)) throw Error(path + ' 需要组件列表')
    const seen = new Set(), result = []
    for (const [index, item] of items.entries()) {
      fields(item, ['component', 'span', 'variant'], path + '[' + index + ']')
      const { component, span, variant } = item
      if (typeof component !== 'string' || !Object.hasOwn(slots, component)) {
        if (strict) throw Error('未识别第 ' + (index + 1) + ' 个组件')
        continue
      }
      const spec = slots[component]
      if (seen.has(component)) throw Error('重复组件：' + spec.name)
      if (!Number.isInteger(span) || span < spec.min || span > 12)
        throw Error(spec.name + ' 的宽度应为 ' + spec.min + ' 至 12 列')
      if (variant !== undefined && !spec.variants.includes(variant))
        throw Error(spec.name + ' 不支持此样式')
      seen.add(component)
      result.push({ component, span, variant: variant ?? spec.variants[0] })
    }
    for (const [key, spec] of Object.entries(slots))
      if (spec.required && !seen.has(key)) throw Error('缺少必需组件：' + spec.name)
    return result
  }
  function compile(input, catalog) {
    fields(input, ['format', 'id', 'version', 'name', 'extends', 'colors', 'style', 'scene', 'layout', 'flow', 'pages'], 'theme')
    const { format, id, version, name, colors: overrides = {}, layout } = input
    if (format !== 1) throw Error('仅支持 format: 1')
    if (typeof id !== 'string' || !/^[a-z][a-z0-9-]{0,47}$/.test(id)) throw Error('id 用小写字母开头，可含数字与短横线，最多 48 位')
    if (typeof name !== 'string' || !name.trim() || name.length > 48) throw Error('名称应为 1 至 48 个字符')
    if (typeof version !== 'string' || !/^\d{1,6}\.\d{1,6}\.\d{1,6}$/.test(version)) throw Error('版本示例：1.0.0')
    const base = catalog.themes.find(t => t.id === input.extends)
    if (!base) throw Error('extends 请指定内置主题')
    fields(overrides, colors, 'colors')
    for (const [key, value] of Object.entries(overrides))
      if (typeof value !== 'string' || !/^#[0-9a-fA-F]{6}$/.test(value)) throw Error(key + ' 需要 #RRGGBB 色值')
    const { style = base.style, scene = base.landscape } = input
    if (!styles.includes(style)) throw Error('未知的控件风格')
    if (input.scene !== undefined && (base.mode !== 'light' || !scenes(catalog).includes(scene)))
      throw Error('插画仅适用于浅色主题，请使用内置场景名')
    if (input.flow !== undefined) {
      fields(input.flow, Object.keys(flowOptions), 'flow')
      for (const [key, value] of Object.entries(input.flow))
        if (!flowOptions[key].includes(value)) throw Error('flow.' + key + ': ' + flowOptions[key].join(' / '))
    }
    const sections = {}
    if (input.pages !== undefined) {
      fields(input.pages, Object.keys(pages), 'pages')
      for (const [page, items] of Object.entries(input.pages))
        sections[page] = validate(items, pages[page], 'pages.' + page)
    }
    let plan
    if (layout !== undefined) {
      fields(layout, ['navigation', 'home'], 'layout')
      if (!['side', 'top'].includes(layout.navigation)) throw Error('导航可选 side 或 top')
      plan = { navigation: layout.navigation, home: home(layout.home, true) }
    }
    // Never use the author's id as a class or selector.
    const theme = { ...base, name, style, landscape: scene, flow: flow(base.flow, input.flow), colors: { ...base.colors, ...overrides },
      chips: { ...base.chips, swatch: overrides.accent ?? base.chips.swatch } }
    return { theme, layout: plan, pages: sections }
  }
  return { pages, pageDefaults, flowOptions, flow, slots, defaults, styles, scenes, colors, home, compile }
})()
if (typeof module !== 'undefined') module.exports = HubComposition
