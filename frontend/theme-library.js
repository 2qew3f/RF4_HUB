'use strict'

// Keep filtering and navigation local to this page. Only favorites and the view mode are preferences.
const themeBrowser = { filter:'all', query:'', order:'default', scroll:0 }
function themeCollection() {
  const catalog = freeCatalog()
  const records = new Map(freeRecords().map(x => [x.id,x]))
  const available = ids => ids.filter(id => catalog.has(id))
  // Introduce the original three works first, independent of filesystem order.
  const all = [...new Set([...available(['neon-tide','lantern-festival','lake-express']),...catalog.keys()])]
  const favorites = available(db.preferences.freeFavorites || [])
  // Applying a theme moves its record to the end. Browsing and starring never touch this order.
  const recent = available([...records.keys()].reverse())
  const groups = {
    all, favorites, recent,
    supplied:all.filter(id => !records.get(id)?.files),
    imported:all.filter(id => records.get(id)?.files)
  }
  return { catalog, records, groups, active:globalThis.RF4_SAFE_THEME ? '' : db.preferences.freeTheme }
}

function freeArtwork(d) {
  return '<span class="freeArtwork" style="background:' + d.theme.colors.base + ';color:' + d.theme.colors.accent + '">' +
    (d.art || icon('palette')) + '</span>'
}
const bundleButton = () => plain(tr('导入主题包'), 'importTheme', 'bundle', 'download')
function freeGallery() {
  const {catalog,groups,active} = themeCollection()
  const ranked = new Set([active,...groups.favorites,...groups.recent,...groups.all])
  const tiles = [...ranked].filter(id => catalog.has(id)).slice(0,3).map(id => {
    const d = catalog.get(id)
    const status = active === id ? '使用中' : groups.favorites.includes(id) ? '已收藏' :
      groups.recent.includes(id) ? '最近使用' : groups.imported.includes(id) ? '已导入' : '随附主题'
    return `<button class="freeQuick${active === id ? ' current' : ''}" data-action="previewFree" data-value="${id}"
      title="${esc(tr('预览') + ' · ' + d.source.name)}">
      ${freeArtwork(d)}<span class="quickLabel"><strong>${esc(d.source.name)}</strong><small>${tr(status)}</small></span>
      ${icon(active === id ? 'check' : 'arrow')}</button>`
  })
  return `<section class="group themeBox" id="freeShelf"><div class="row">
    <h2>${tr('自由主题')} ${tag(catalog.size,'neutral')}</h2>
    <div class="actions">${bundleButton()}${hot(tr('全部主题'),'openFreeLibrary','','arrow')}</div></div>
    <div class="freeGrid">${tiles.join('')}</div></section>`
}

function libraryCard(d, collection) {
  const {name,id,version} = d.source
  const active = collection.active === id
  const installed = collection.groups.imported.includes(id)
  const star = collection.groups.favorites.includes(id)
  const title = tr(star ? '取消收藏' : '收藏') + ' · ' + name
  return `<article class="freeCard${active ? ' current' : ''}">
    <button class="freePoster" data-action="previewFree" data-value="${id}" aria-label="${esc(tr('预览')+' · '+name)}">
      ${freeArtwork(d)}
    </button>
    <button class="freeStar" aria-pressed="${star}" aria-label="${esc(title)}" title="${esc(title)}"
      data-action="starFree" data-value="${id}"><svg class="icon" viewBox="0 0 24 24" aria-hidden="true"
      fill="${star ? 'currentColor' : 'none'}" stroke="currentColor" stroke-width="1.8" stroke-linejoin="round">
      <path d="M12 2l3.1 6.4 7 1-5 5 1.2 7L12 18l-6.3 3.4 1.2-7-5-5 7-1Z"/></svg></button>
    <div class="freeCaption">
      <strong>${esc(name)}</strong>
      <small>${esc(d.author)} · v${esc(version)}</small>
    </div>
    <div class="actions">
      ${plain(tr('预览'),'previewFree',id)}
      ${plain(tr('导出'),'exportFree',id)}
      ${installed ? plain(tr('移除'),'removeFree',id) : ''}
      ${active ? tag(tr('使用中'),'good') : button(tr('应用'),'useFree',id)}
    </div></article>`
}

function visibleThemes(collection) {
  const {catalog,groups,records} = collection
  const {query,filter,order} = themeBrowser
  const needle = query.trim().toLowerCase()
  const ids = groups[filter].filter(id => {
    const d = catalog.get(id)
    return (d.source.name + ' ' + d.author + ' ' + id).toLowerCase().includes(needle)
  })
  if (order === 'name') ids.sort((a,b) => catalog.get(a).source.name.localeCompare(catalog.get(b).source.name,locale()))
  if (order === 'added') ids.sort((a,b) => (records.get(b)?.importedAt || 0) - (records.get(a)?.importedAt || 0))
  return ids
}
function themeResults(collection) {
  const ids = visibleThemes(collection)
  return ids.length ? ids.map(id => libraryCard(collection.catalog.get(id),collection)).join('') :
    '<div class="freeEmpty">' + hint(tr('没有匹配的主题')) + plain(tr('全部主题'),'resetFreeFilter') + '</div>'
}

function freeLibrary() {
  const collection = themeCollection()
  const list = db.preferences.freeList
  const categories = [['all','全部'],['favorites','收藏'],['recent','最近使用'],['supplied','随附主题'],['imported','已导入']]
  const filters = categories.map(([key,name]) => [key,tr(name) + ' · ' + collection.groups[key].length])
  const order = [['default',tr('默认排序')],['added',tr('最近添加')],['name',tr('按名称排序')]]
  const search = tr('搜索主题名称或作者')
  return `<section class="freeLibrary">
    <div class="row"><div class="line">${plain(tr('主题与外观'),'backFreeLibrary','','back')}<h2>${tr('自由主题')}</h2></div>
      ${bundleButton()}</div>
    ${freeSections('gallery', {
      tools: `<div class="themeTools">
      <input id="freeQuery" type="search" maxlength="100" aria-label="${search}" placeholder="${search}" value="${esc(themeBrowser.query)}">
      <select id="freeOrder" aria-label="${tr('默认排序')}">${order.map(([id,name]) =>
        '<option value="' + id + '"' + (themeBrowser.order === id ? ' selected' : '') + '>' + name + '</option>').join('')}</select>
      ${button(tr(list ? '卡片' : '列表'),'freeView','','',list ? 'worlds' : 'layout')}
    </div>`,
      filters: tabs('freeFilter',filters,themeBrowser.filter),
      results: `<div id="freeResults" class="themeResults${list ? ' asList' : ''}">${themeResults(collection)}</div>`
    })}
  </section>`
}

actions.openFreeLibrary = () => {
  Object.assign(themeBrowser,{filter:'all',query:'',scroll:scrollY})
  go('prefs',ui.id,'free-library')
}
actions.backFreeLibrary = () => {
  go('prefs',ui.id,'appearance')
  window.scrollTo(0,themeBrowser.scroll)
  main.querySelector('[data-action=openFreeLibrary]')?.focus({preventScroll:true})
}
actions.freeFilter = filter => { themeBrowser.filter = filter; draw() }
actions.resetFreeFilter = () => { themeBrowser.query = ''; actions.freeFilter('all') }
actions.freeView = () => changeAppearance({freeList:!db.preferences.freeList})
actions.starFree = async id => {
  const {groups,catalog} = themeCollection()
  if (!catalog.has(id)) return
  const favorites = groups.favorites.includes(id) ? groups.favorites.filter(key => key !== id) : [id,...groups.favorites]
  if (await changeAppearance({freeFavorites:favorites}))
    main.querySelector('[data-action=starFree][data-value="' + id + '"]')?.focus({preventScroll:true})
}
document.addEventListener('input', e => {
  if (e.target.id !== 'freeQuery') return
  themeBrowser.query = e.target.value
  $('freeResults').innerHTML = themeResults(themeCollection())
})
document.addEventListener('change', e => {
  if (e.target.id !== 'freeOrder') return
  themeBrowser.order = e.target.value
  $('freeResults').innerHTML = themeResults(themeCollection())
})
