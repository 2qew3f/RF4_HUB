const { test } = require('node:test')
const assert = require('node:assert/strict')
const fs = require('node:fs')
const path = require('node:path')
const os = require('node:os')
const { createHash } = require('node:crypto')
const { publish } = require('../scripts/publish-preview.cjs')

const first = '1'.repeat(40)
const next = '2'.repeat(40)
const tag = 'preview-111111111111'
const hash = bytes => createHash('sha256').update(bytes).digest('hex')

function fixture(t) {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'hub-preview-'))
  t.after(() => fs.rmSync(dir, { recursive: true, force: true }))
  for (const name of ['RF4-Hub-v1.2.3-win-x64.zip', 'RF4-Hub-Theme-Kit-v1.2.3.zip']) {
    const file = path.join(dir, name)
    fs.writeFileSync(file, name)
    fs.writeFileSync(file + '.sha256', hash(name) + '  ' + name + '\r\n')
  }
  const releases = new Map()
  const tags = new Map()
  let id = 0
  const state = { dir, releases, tags, main: first }
  const repos = {
    getBranch: () => ({ data: { commit: { sha: state.main } } }),
    getRelease: ({ release_id }) => ({ data: releases.get(release_id) }),
    createRelease: request => {
      assert.equal(request.draft, true)
      const item = { ...request, id: ++id, author: { login: 'github-actions[bot]' }, assets: [] }
      releases.set(id, item)
      return { data: item }
    },
    uploadReleaseAsset: ({ release_id, name, data }) => {
      const asset = { name, state: 'uploaded', size: data.length, digest: 'sha256:' + hash(data) }
      releases.get(release_id).assets.push(asset)
      return { data: asset }
    },
    updateRelease: request => {
      assert.equal(request.make_latest, 'false')
      assert.equal(request.prerelease, true)
      assert.equal(request.draft, false)
      const item = releases.get(request.release_id)
      assert.equal(item.assets.length, 4)
      item.draft = false
      tags.set('tags/' + item.tag_name, item.target_commitish)
    },
    deleteRelease: ({ release_id }) => releases.delete(release_id)
  }
  const git = {
    getRef: ({ ref }) => {
      if (!tags.has(ref)) throw Object.assign(Error('No ref'), { status: 404 })
      return { data: { object: { sha: tags.get(ref) } } }
    },
    deleteRef: ({ ref }) => tags.delete(ref)
  }
  const api = { rest: { repos, git }, paginate: () => Array.from(releases.values()) }
  state.run = (sha = state.main) => publish(api, { owner: 'test', repo: 'hub' }, sha, dir)
  state.repos = repos
  return state
}

test('publish, retry, replace; keep stable releases, drafts and manual previews', async t => {
  const f = fixture(t)
  await f.run()
  await f.run()
  assert.equal(f.releases.size, 1)
  assert.equal(f.tags.get('tags/' + tag), first)
  for (const [id, flags] of [[10, { prerelease: false }], [11, { draft: true }],
      [12, { author: { login: 'maintainer' } }], [13, { body: '' }]]) {
    const sha = id.toString(16).repeat(40)
    const name = 'preview-' + sha.slice(0, 12)
    f.releases.set(id, { ...f.releases.get(1), id, tag_name: name, target_commitish: sha,
      body: '<!-- rf4-hub:preview:' + sha + ' -->', ...flags })
    f.tags.set('tags/' + name, sha)
  }
  f.main = next
  await f.run()
  await f.run(first) // An out-of-order completion must not replace the newer preview.
  assert.deepEqual([...f.releases.keys()], [10, 11, 12, 13, 2])
  assert.equal(f.tags.has('tags/' + tag), false)
  assert.equal(f.tags.size, 5)
})

test('bad upload or corrupt checksum leaves the previous download available', async t => {
  const f = fixture(t)
  await f.run()
  f.main = next
  f.repos.uploadReleaseAsset = () => ({ data: { size: 0 } })
  await assert.rejects(f.run(), /Upload mismatch/)
  fs.writeFileSync(path.join(f.dir, 'RF4-Hub-v1.2.3-win-x64.zip'), 'oops')
  await assert.rejects(f.run(), /Bad checksum/)
  assert.deepEqual([...f.releases.keys()], [1])
  assert.equal(f.tags.get('tags/' + tag), first)
})

test('a newer push during upload discards only the unpublished draft', async t => {
  const f = fixture(t)
  await f.run()
  const upload = f.repos.uploadReleaseAsset
  f.repos.uploadReleaseAsset = args => {
    f.main = '3'.repeat(40)
    return upload(args)
  }
  f.main = next
  await f.run()
  assert.deepEqual([...f.releases.keys()], [1])
  assert.equal(f.tags.get('tags/' + tag), first)
})

test('a manually retargeted tag is left alone', async t => {
  const f = fixture(t)
  await f.run()
  f.tags.set('tags/' + tag, '3'.repeat(40))
  f.main = next
  await f.run()
  assert.equal(f.releases.size, 2)
  assert.equal(f.tags.get('tags/' + tag), '3'.repeat(40))
})
