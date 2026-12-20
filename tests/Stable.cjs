const { test } = require('node:test')
const assert = require('node:assert/strict')
const fs = require('node:fs')
const os = require('node:os')
const path = require('node:path')
const { createHash } = require('node:crypto')
const { names, packages, verify } = require('../scripts/publish-stable.cjs')

const hash = data => 'sha256:' + createHash('sha256').update(data).digest('hex')
test('stable package staging requires the Desktop, bridge and theme kit pair', () => {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'hub-stable-'))
  try {
    for (const name of names('v1.2.3')) {
      const data = Buffer.from(name)
      fs.writeFileSync(path.join(dir, name), data)
      fs.writeFileSync(path.join(dir, name + '.sha256'), hash(data).slice(7) + '  ' + name + '\n')
    }
    assert.equal(packages(dir, 'v1.2.3').length, 6)
  } finally { fs.rmSync(dir, { recursive: true, force: true }) }
})
test('stable release verifier rejects a wrong channel', () => {
  assert.throws(() => verify({ tag_name: 'preview-x', prerelease: true, assets: [] }, 'v1.2.3'))
})
