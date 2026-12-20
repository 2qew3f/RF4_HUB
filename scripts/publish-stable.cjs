// Stage the Desktop, legacy updater bridge and theme kit as one release.
// Never replace public ZIPs on retry: timestamps may differ across runners.
const fs = require('node:fs')
const path = require('node:path')
const { createHash } = require('node:crypto')
const digest = data => 'sha256:' + createHash('sha256').update(data).digest('hex')
const checksum = (hash, name) => Buffer.from(hash.slice(7) + '  ' + name + '\n')
const names = tag => ['RF4-Hub-Desktop-' + tag + '-win-x64.zip',
  'RF4-Hub-' + tag + '-win-x64.zip', 'RF4-Hub-Theme-Kit-' + tag + '.zip']

function packages(dir, tag) {
  if (!/^v\d+\.\d+\.\d+$/.test(tag)) throw Error('Expected a vX.Y.Z release tag')
  const expected = names(tag)
  const files = fs.readdirSync(dir)
  if (files.length !== 6) throw Error('Expected three ZIPs with checksums')
  const result = []
  for (const name of expected) {
    const data = fs.readFileSync(path.join(dir, name))
    const sum = checksum(digest(data), name)
    if (!data.length || fs.readFileSync(path.join(dir, name + '.sha256'), 'utf8').trimEnd() !== sum.toString().trimEnd())
      throw Error('Invalid local asset: ' + name)
    result.push({ name, data }, { name: name + '.sha256', data: sum })
  }
  return result
}

function verify(release, tag) {
  if (release.tag_name !== tag || release.prerelease) throw Error('Wrong release channel')
  for (const name of names(tag)) {
    const find = key => {
      const matches = release.assets.filter(a => a.name.toLowerCase() === key.toLowerCase())
      if (matches.length !== 1 || matches[0].name !== key || matches[0].state !== 'uploaded' || !matches[0].size)
        throw Error('Incomplete published asset: ' + key)
      return matches[0]
    }
    const zip = find(name)
    const sum = find(name + '.sha256')
    if (!/^sha256:[a-f0-9]{64}$/.test(zip.digest) || digest(checksum(zip.digest, name)) !== sum.digest)
      throw Error('Published checksum mismatch: ' + name)
  }
}

async function publish(github, repo, sha, tag, version, dir) {
  if (tag !== 'v' + version || !/^[a-f0-9]{40}$/.test(sha)) throw Error('Tag and build version must match')
  const assets = packages(dir, tag)
  const { repos } = github.rest
  const assertTag = async () => {
    const commit = (await repos.getCommit({ ...repo, ref: 'tags/' + tag })).data
    if (commit.sha !== sha) throw Error('Release tag moved')
  }
  await assertTag()
  const marker = '<!-- rf4-hub:stable:' + sha + ' -->'
  const all = await github.paginate(repos.listReleases, { ...repo, per_page: 100 })
  const matches = all.filter(r => r.tag_name === tag)
  if (matches.length > 1 || matches[0]?.prerelease) throw Error('Ambiguous or preview release')
  let release = matches[0]
  if (release?.draft && (release.author?.login !== 'github-actions[bot]' || !release.body?.includes(marker)))
    throw Error('Refusing to publish a maintainer draft')
  if (!release) {
    release = (await repos.createRelease({ ...repo, tag_name: tag, target_commitish: sha,
      name: 'RF4 Hub ' + tag, draft: true, prerelease: false,
      body: [
        '首次安装请下载 **' + names(tag)[0] + '**，完整解压后运行 RF4Hub.exe。',
        '旧版 Hub 会自动选择兼容升级包。Theme-Kit 仅供主题作者使用。',
        '想同时获得服务端？请前往 [RF4SS 下载整合版](https://github.com/OpenFisherCommunity/rf4_server_simulator/releases)。',
        marker
      ].join('\n\n') })).data
  }
  const ref = { ...repo, release_id: release.id }
  const read = async () => (await repos.getRelease(ref)).data
  if (!release.draft && release.assets.some(a => assets.some(f => f.name === a.name))) {
    verify(await read(), tag)
    return // Complete publication or a conflict that needs manual inspection.
  }
  for (const asset of assets) {
    const existing = release.assets.find(a => a.name === asset.name)
    if (existing) {
      if (!release.draft || existing.digest !== digest(asset.data)) throw Error('Conflicting asset: ' + asset.name)
      continue
    }
    const uploaded = (await repos.uploadReleaseAsset({ ...ref, ...asset })).data
    if (uploaded.size !== asset.data.length || uploaded.digest !== digest(asset.data))
      throw Error('Upload mismatch: ' + asset.name)
  }
  verify(await read(), tag)
  await assertTag()
  if (release.draft) await repos.updateRelease({ ...ref, draft: false, prerelease: false })
  const result = await read()
  verify(result, tag)
  if (result.draft) throw Error('Release was not published')
}

module.exports = { names, packages, publish, verify }
