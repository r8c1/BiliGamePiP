import { execFileSync } from 'node:child_process'
import { createHash } from 'node:crypto'
import { readFileSync, writeFileSync } from 'node:fs'
import { homedir } from 'node:os'
import { join, resolve } from 'node:path'
import { fileURLToPath } from 'node:url'

const cli = fileURLToPath(new URL('../node_modules/@tauri-apps/cli/tauri.js', import.meta.url))
const read = path => readFileSync(path, 'utf8').trim()
export const version = JSON.parse(read(new URL('../package.json', import.meta.url))).version
export const setupName = `BiliGamePiP-Setup-${version}.exe`
const origin = 'https://github.com/r8c1/BiliGamePiP/releases'

export function sign(file, key, appVersion) {
  execFileSync(process.execPath, [cli, 'signer', 'sign', '-f', key, '--app-version', appVersion, file], {
    stdio: ['ignore', 'ignore', 'inherit'],
    env: {...process.env, TAURI_SIGNING_PRIVATE_KEY_PASSWORD: process.env.TAURI_SIGNING_PRIVATE_KEY_PASSWORD ?? ''}
  })
  const signature = read(file + '.sig')
  const comment = Buffer.from(signature, 'base64').toString().split('\n')[2]
  if (!comment?.split('\t').includes('version:' + appVersion)) throw Error('Missing signed version')
  return signature
}

export function manifest(signature, base = origin + '/download/v' + version) {
  return { version, platforms: { 'windows-x86_64': {url: base + '/' + setupName, signature} } }
}

// The release owner signs the exact tested installer after downloading it from CI.
// CI only ever uses a disposable key for its local test server.
if (process.argv[1] === fileURLToPath(import.meta.url)) {
  if (!process.argv[2] || !/^\d+\.\d+\.\d+$/.test(version)) throw Error('Expected a release folder and stable version')
  const folder = resolve(process.argv[2])
  const key = process.env.TAURI_SIGNING_PRIVATE_KEY_PATH || join(homedir(), '.tauri', 'biligamepip-updater.key')
  const config = JSON.parse(read(new URL('../src-tauri/tauri.conf.json', import.meta.url))).plugins.updater
  if (read(key + '.pub') !== config.pubkey || !config.requireSignedVersion ||
      config.endpoints[0] !== origin + '/latest/download/latest.json') throw Error('Unexpected updater configuration')
  const setup = join(folder, setupName)
  const digest = createHash('sha256').update(readFileSync(setup)).digest('hex')
  if (!read(join(folder,'SHA256SUMS.txt')).split(/\r?\n/).includes(digest + '  ' + setupName)) {
    throw Error('Installer does not match the tested build')
  }
  const update = manifest(sign(setup, key, version))
  writeFileSync(join(folder, 'latest.json'), JSON.stringify(update, null, 2) + '\n')
  console.log('Signed', setupName, 'and wrote latest.json')
}
