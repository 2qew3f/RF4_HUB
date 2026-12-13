// No library required. Data is read-only; the host resolves the real command.
const play=document.querySelector('#play')
const all=document.querySelector('#all')
function render(state) {
  const current=state.worlds.find(w=>w.id===state.recent)
  const zh=state.language==='zh'
  document.querySelector('h1').textContent=current?.name || 'First Light'
  play.textContent=current ? (zh?'打开环境':'Open') : (zh?'新建环境':'Create')
  play.onclick=async()=>{
    const result=current ? await hub.environment.start(current.id) : await hub.environment.create()
    if(!result.accepted) document.querySelector('output').textContent=zh?'请在 Hub 中操作。':'Open in Hub.'
  }
  all.textContent=zh?'全部环境 →':'All environments →'
  all.onclick=()=>hub.navigate('worlds')
}
render(hub.getState())
hub.subscribe(render)
