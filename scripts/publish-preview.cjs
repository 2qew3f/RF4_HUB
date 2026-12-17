// Only main's publish job has write access. PR checks run against a fake GitHub API.
const fs = require('node:fs')
const path = require('node:path')
const { createHash } = require('node:crypto')

const digest = data => 'sha256:' + createHash('sha256').update(data).digest('hex')
const tagFor = sha => 'preview-' + sha.slice(0, 12)
const marker = sha => '<!-- rf4-hub:preview:' + sha + ' -->'
const zipNames = tag => ['RF4-Hub-' + tag + '-win-x64.zip', 'RF4-Hub-Theme-Kit-' + tag + '.zip']
const checksum = (hash, name) => Buffer.from(hash.slice(7) + '  ' + name + '\n')

function packages(dir, tag) {
  const files = fs.readdirSync(dir)
  const version = files.map(f => /^RF4-Hub-(v\d+\.\d+\.\d+)-win-x64\.zip$/.exec(f)).find(Boolean)?.[1]
  if (!version || files.filter(f => f.endsWith('.zip')).length !== 2) throw Error('Expected one Hub and one theme kit')
  const assets = []
  for (const name of zipNames(tag)) {
    const source = name.replace(tag, version)
    const data = fs.readFileSync(path.join(dir, source))
    const expected = fs.readFileSync(path.join(dir, source + '.sha256'), 'utf8').trimEnd()
    const hash = digest(data)
    if (!data.length || expected !== checksum(hash, source).toString().trimEnd()) throw Error('Bad checksum: ' + source)
    assets.push({ name, data }, { name: name + '.sha256', data: checksum(hash, name) })
  }
  return { version, assets }
}

function managed(release) {
  const sha = release.target_commitish
  return release.author?.login === 'github-actions[bot]' && release.prerelease &&
    /^[0-9a-f]{40}$/.test(sha) && release.tag_name === tagFor(sha) && release.body?.includes(marker(sha))
}

// On a rerun the ZIP timestamps can differ. Validate the existing release against
// its own paired checksums instead of replacing a public download in place.
function verify(release) {
  const files = release.assets
  if (!managed(release) || files.length !== 4 || files.some(f => f.state !== 'uploaded' || !f.size))
    throw Error('Incomplete or unmanaged preview')
  for (const name of zipNames(release.tag_name)) {
    const zip = files.find(f => f.name === name)
    const sidecar = files.find(f => f.name === name + '.sha256')
    if (!/^sha256:[a-f0-9]{64}$/.test(zip?.digest) || digest(checksum(zip.digest, name)) !== sidecar?.digest)
      throw Error('Published checksum mismatch: ' + name)
  }
}

async function publish(github, repo, sha, dir) {
  const { repos, git } = github.rest
  const tag = tagFor(sha)
  const current = async () => (await repos.getBranch({ ...repo, branch: 'main' })).data.commit.sha === sha
  const read = async id => (await repos.getRelease({ ...repo, release_id: id })).data
  const ref = async name => {
    try { return (await git.getRef({ ...repo, ref: 'tags/' + name })).data.object.sha }
    catch (error) { if (error.status !== 404) throw error }
  }
  const remove = id => repos.deleteRelease({ ...repo, release_id: id })
  if (!await current()) return console.log('A newer main commit superseded this build.')
  const { version, assets } = packages(dir, tag)
  const releases = await github.paginate(repos.listReleases, { ...repo, per_page: 100 })
  let release = releases.find(r => r.tag_name === tag)
  if (release && (!managed(release) || release.target_commitish !== sha)) throw Error('Preview name already in use')
  if (release?.draft) {
    await remove(release.id)
    release = null
  }
  if (!release) {
    if (await ref(tag)) throw Error('Tag already in use: ' + tag)
    release = (await repos.createRelease({
      ...repo, tag_name: tag, target_commitish: sha, draft: true, prerelease: true, make_latest: 'false',
      name: 'RF4 Hub · 预览版 ' + sha.slice(0, 12),
      body: [
        '自动构建自 main 的 ' + sha + '（程序版本 ' + version + '）。下一次预览发布成功后会移除本版。',
        '下载以 -win-x64.zip 结尾的便携包，校验后解压到独立目录。Theme-Kit 是主题开发包。',
        '日常使用请下载[最新正式版](https://github.com/' + repo.owner + '/' + repo.repo + '/releases/latest)。',
        marker(sha)
      ].join('\n\n')
    })).data
    const id = release.id
    try {
      for (const { name, data } of assets) {
        const uploaded = (await repos.uploadReleaseAsset({ ...repo, release_id: id, name, data })).data
        if (uploaded.size !== data.length || uploaded.digest !== digest(data)) throw Error('Upload mismatch: ' + name)
      }
      verify(await read(id))
      if (!await current()) return await remove(id)
      await repos.updateRelease({ ...repo, release_id: id, draft: false, prerelease: true, make_latest: 'false' })
    } catch (error) {
      const failed = await read(id)
      if (failed.draft && managed(failed)) await remove(id)
      throw error
    }
  }
  const live = await read(release.id)
  verify(live)
  if (live.draft || await ref(tag) !== sha) throw Error('Published preview tag mismatch')
  console.log('Verified ' + tag)
  for (const old of releases) {
    if (old.id === live.id || old.draft || !managed(old)) continue
    const item = await read(old.id)
    if (!managed(item) || item.draft || item.tag_name !== old.tag_name || !await current()) continue
    const name = item.tag_name
    if (await ref(name) !== item.target_commitish) continue
    await remove(item.id)
    if (await ref(name) === item.target_commitish) await git.deleteRef({ ...repo, ref: 'tags/' + name })
    console.log('Retired ' + name)
  }
}

module.exports = { publish }
