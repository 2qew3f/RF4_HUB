// Maintainer-only: regenerate the lake illustrations and application icon.
// Requires playwright-core and Chrome. No network or game files.
const fs = require('node:fs'),
  path = require('node:path')
const { chromium } = require('playwright-core')
const root = path.join(__dirname, '..')
async function render() {
  const browser = await chromium.launch({ channel: 'chrome' })
  try {
    const p = await browser.newPage({ viewport: { width: 1550, height: 630 } })
    await p.setContent(
      '<div class="brand"><svg viewBox="0 0 40 40" fill="none" stroke="#ffcb85" stroke-width="2.6" stroke-linecap="round"><path d="M3 23 16 7l7 9 5-6 9 13M6 27q6-4 14 0t14 0M10 33q5-3 10 0t10 0"/><circle cx="28" cy="5" r="2" fill="#ffcb85"/></svg></div>'
    )
    for (let n = 0; n < 3; n++) {
      const url = await p.evaluate(n => {
        const el = document.createElement('canvas')
        el.style.cssText = 'width:1500px;height:585px;position:absolute;top:0;left:0'
        document.body.append(el)
        el.dataset.lake = n
        function lake(el) {
          let n = +el.dataset.lake % 3,
            u = 389 + n * 11,
            R = () => (u = (u * 16807) % 2147483647) / 2147483647,
            c = el.getContext('2d'),
            w = (el.width = 1500),
            h = (el.height = Math.round((1500 * el.clientHeight) / el.clientWidth)),
            m = h * 0.58
          let [sky, haze, sun, far, mid, near, sea, ink] = [
            ['#557f98', '#ffb77e', '#fff0be', '#b08c81', '#806f71', '#38535e', '#25475a', '#102c39'],
            ['#447798', '#e2efef', '#fffbda', '#95b4c4', '#547d96', '#284f68', '#194360', '#0d293f'],
            ['#447d86', '#ffe1ac', '#ffebbd', '#91aba0', '#61897e', '#325961', '#215268', '#122f35'],
          ][n]
          function grad(y, z, a, b) {
            let g = c.createLinearGradient(0, y, 0, z)
            g.addColorStop(0, a)
            g.addColorStop(1, b)
            return g
          }
          function rect(f, x, y, a, b) {
            c.fillStyle = f
            c.fillRect(x, y, a, b)
          }
          function poly(f, pts) {
            c.beginPath()
            for (let [x, y] of pts) c.lineTo(x, y)
            c.closePath()
            c.fillStyle = f
            c.fill()
          }
          rect(grad(0, m, sky, haze), 0, 0, w, m)
          let sx = [1040, 870, 530][n],
            sy = h * 0.29
          let glow = c.createRadialGradient(sx, sy, 15, sx, sy, h * 0.64)
          glow.addColorStop(0, sun)
          glow.addColorStop(0.24, haze + '9a')
          glow.addColorStop(1, haze + '00')
          rect(glow, 0, 0, w, h)
          for (let i = 0; i < 135; i++) rect(sun + '12', R() * 1500, R() * m * 0.76, R() * 290, R() * 2)
          c.beginPath()
          c.arc(sx, sy, h * 0.07, 0, 7)
          c.fillStyle = sun
          c.fill()
          function tree(f, x, y, s) {
            rect(f, x - s * 0.012, y - s, s * 0.024, s)
            for (let j = 0; j < 6; j++) {
              let b = y - s + j * s * 0.127,
                k = s * (0.045 + j * 0.018)
              poly(f, [
                [x, b],
                [x - k, b + s * 0.29],
                [x, b + s * 0.25],
                [x + k, b + s * 0.29],
              ])
            }
          }
          for (let i = 0; i < 3; i++) {
            let f = [far, mid, near][i],
              p = [[0, m]],
              z = 0
            for (let x = 0; x < w + 6; x += 4) {
              z = z * 0.92 + R() * 5 - 2.5
              let y =
                m -
                h *
                  ((0.215 - i * 0.071) *
                    (0.85 + 0.31 * Math.sin(x / 81 + i * 4) + 0.34 * Math.sin(x / 143 + 5 * i)) +
                    0.07 * Math.cos(x / 43 + i * 2) * (0.7 - i * 0.32)) +
                z
              y += h * 0.077 * Math.exp(-(((x - sx) / 195) ** 2))
              p.push([x, y])
              if (i > 0) tree(f, x, y + 2, R() * h * (i === 1 ? 0.034 : 0.068))
            }
            poly(f, [...p, [w, m]])
            rect(grad(m - h * 0.135, m, haze + '00', haze + '65'), 0, m - h * 0.135, w, h * 0.135)
          }
          rect(grad(m, h, haze, sea), 0, m - 1, w, h - m + 1)
          for (let j = 0; j < h - m; j++) {
            let a = j / (h - m)
            c.globalAlpha = (1 - a) * 0.58
            c.drawImage(el, 0, m - j * 0.93, w, 1, (R() - 0.5) * a * 60, m + j, w, 1)
          }
          c.globalAlpha = 1
          for (let i = 0; i < 3200; i++) {
            let a = R(),
              x = R() * w
            rect(R() > 0.6 ? ink + '22' : sun + '31', x, m + a * (h - m), R() * (12 + 42 * a), 1 + 1.5 * a)
          }
          for (let i = 0; i < 220; i++) {
            let v = R()
            rect(sun + '99', sx + (R() - 0.5) * (35 + v * 156), m + v * v * (h - m), R() * 42, 1.5)
          }
          for (let j of [1, -1]) {
            for (let x = 0; x < (j == 1 ? 320 : 450); x += 5) {
              let t = j == 1 ? w - x : x,
                v = 1 - x / (j == 1 ? 320 : 450),
                y = m + h * 0.055
              rect(ink, t, y - h * 0.05 * v, 6, h * 0.05 * v + 2)
              tree(ink, t, y, h * (0.055 + R() * 0.39) * v)
              rect(ink + '66', t, y + 1, 6, R() * h * v * 0.25)
            }
          }
          let x = sx + 115,
            y = h * 0.744
          poly(ink, [
            [x - 53, y - 12],
            [x + 58, y - 12],
            [x + 39, y + 1],
            [x - 37, y + 1],
          ])
          rect(ink, x - 9, y - 29, 14, 20)
          c.beginPath()
          c.arc(x - 3, y - 33, 6, 0, 7)
          c.fillStyle = ink
          c.fill()
          rect(ink, x - 14, y - 37, 18, 2)
          poly(ink, [
            [x, y - 13],
            [x - 75, y - 59],
            [x - 3, y - 17],
          ])
          for (let j = 0; j < 35; j++) rect(ink + '4a', x - 43 + R() * 62, y + 3 + R() * 18, R() * 30, 1.3)
          for (let i = 0; i < 6; i++) {
            let x = sx - 190 + R() * 113,
              y = sy - 60 + R() * 52
            poly(ink, [
              [x - 11, y - 3],
              [x, y],
              [x + 10, y - 5],
              [x, y + 3],
            ])
          }
          for (let i = 0; i < 27000; i++)
            rect(R() > 0.6 ? '#ffffff10' : '#0000000c', R() * w, R() * h, 1.4, 1.4)
        }

        lake(el)
        return el.toDataURL('image/webp', 0.94)
      }, n)
      fs.writeFileSync(
        path.join(root, 'app', 'web', 'lake' + n + '.webp'),
        Buffer.from(url.split(',')[1], 'base64')
      )
    }
    const data = await p.evaluate(() => {
      const svg = document.querySelector('.brand svg').cloneNode(true)
      svg.setAttribute('xmlns', 'http://www.w3.org/2000/svg')
      svg.setAttribute('width', '192')
      svg.setAttribute('height', '192')
      return new Promise(resolve => {
        let icon = new Image()
        icon.onload = () => {
          const el = document.createElement('canvas')
          el.width = el.height = 256
          const ctx = el.getContext('2d')
          ctx.fillStyle = '#112937'
          ctx.beginPath()
          ctx.roundRect(0, 0, 256, 58)
          ctx.fill()
          ctx.drawImage(icon, 25, 27, 206, 206)
          resolve(el.toDataURL())
        }
        icon.src = 'data:image/svg+xml;charset=utf-8,' + encodeURIComponent(svg.outerHTML)
      })
    })
    const png = Buffer.from(data.split(',')[1], 'base64')
    const head = Buffer.alloc(22)
    head[2] = head[4] = head[10] = 1
    head[12] = 32
    head.writeUInt32LE(png.length, 14)
    head[18] = 22
    fs.writeFileSync(path.join(root, 'app', 'hub.ico'), Buffer.concat([head, png]))
  } finally {
    await browser.close()
  }
}
render().catch(err => {
  console.error(err)
  process.exitCode = 1
})
