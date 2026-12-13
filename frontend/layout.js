'use strict'

// Layouts select a renderer by stable name. They cannot bind commands or supply markup.
const currentLayout = () => {
  const design = selectedDesign()
  if (design?.free) return { ...model.appearance.layouts[0], navigation: design.navigation }
  const custom = design?.layout
  if (custom && (appearancePreview || db.preferences.themeLayout)) return custom
  const layouts = model.appearance.layouts
  return layouts.find(l => l.id === db.preferences.layout) || layouts[0]
}

function renderHome(components, context) {
  if (selectedDesign()?.trees?.home) {
    const parts = Object.fromEntries(Object.entries(components).map(([key, render]) => [key, render(context)]))
    const custom = freeLayout('home', parts)
    if (custom) return custom
  }
  let slots
  try {
    slots = HubComposition.home(currentLayout().home)
    if (slots.some(s => !Object.hasOwn(components, s.component))) throw Error('Missing renderer')
  } catch {
    slots = HubComposition.home(HubComposition.defaults)
  }
  const grid = slots.some(s => s.span < 12 || s.variant !== HubComposition.slots[s.component].variants[0])
  const html = slots.map(({ component, span, variant }) => {
    const content = components[component](context)
    if (!content || !grid) return content
    return `<div class="homeSlot" data-component="${component}" data-variant="${variant}" style="--span:${span}">${content}</div>`
  }).join('')
  return grid ? '<div class="homeLayout">' + html + '</div>' : html
}

function pageSections(page) {
  return selectedDesign()?.pages?.[page] || HubComposition.pageDefaults(page)
}

function renderSections(page, components) {
  const custom = freeLayout(page, components)
  if (custom) return custom
  const blocks = pageSections(page).map(({ component, span, variant }) =>
    `<div class="pageSlot" data-component="${component}" data-variant="${variant}" style="--span:${span}">${components[component]}</div>`)
  return '<div class="sectionFrame"><div class="pageSections">' + blocks.join('') + '</div></div>'
}
