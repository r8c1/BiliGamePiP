// After the installation tests, replace only the disposable VM's installed
// executable with a test client. Its updater points to localhost and trusts a
// one-use key. No production signing secrets are available to this process.
import { execFileSync, spawn } from 'node:child_process'
import { once } from 'node:events'
import { copyFileSync, mkdtempSync, readFileSync, readdirSync, writeFileSync } from 'node:fs'
import { createServer } from 'node:http'
import { join } from 'node:path'
import { manifest, setupName, sign, version } from './sign-update.mjs'

if (process.platform !== 'win32' || process.env.GITHUB_ACTIONS !== 'true' ||
    process.env.RUNNER_ENVIRONMENT !== 'github-hosted') throw Error('Requires disposable Windows runner')

const work = mkdtempSync(join(process.env.RUNNER_TEMP, 'signed-update-'))
const key = join(work, 'test.key')
const cli = 'node_modules/@tauri-apps/cli/tauri.js'
const bundle = 'src-tauri/target/release/bundle/nsis'
const installers = readdirSync(bundle).filter(f => f.endsWith('-setup.exe'))
if (installers.length !== 1) throw Error('Expected the tested NSIS installer')
const setup = join(work, setupName)
copyFileSync(join(bundle, installers[0]), setup)
execFileSync(process.execPath, [cli, 'signer', 'generate', '--ci', '-w', key], {stdio: 'ignore'})
const candidate = version + '-rc.1'
const wrongVersion = sign(setup, key, candidate)
const valid = sign(setup, key, version)
const bytes = readFileSync(setup)
const damaged = Buffer.from(bytes)
damaged[damaged.length - 1] ^= 1
let downloads = 0
const server = createServer((req, res) => {
  res.setHeader('Cache-Control', 'no-store')
  if (req.url === '/latest.json') {
    console.log('Manifest request after', downloads, 'downloads')
    res.setHeader('Content-Type', 'application/json')
    res.end(JSON.stringify(manifest(downloads === 1 ? wrongVersion : valid, base)))
  } else if (req.url === '/' + setupName) {
    downloads++
    console.log('Update package request', downloads)
    res.setHeader('Content-Type', 'application/octet-stream')
    res.end(downloads === 1 ? damaged : bytes)
  } else {
    res.writeHead(404).end()
  }
})
server.listen(0, '127.0.0.1')
await once(server, 'listening')
const base = 'http://127.0.0.1:' + server.address().port
try {
  const config = join(work, 'candidate.json')
  writeFileSync(config, JSON.stringify({
    version: candidate,
    plugins: {updater: {
      pubkey: readFileSync(key + '.pub', 'utf8').trim(),
      endpoints: [base + '/latest.json'],
      dangerousInsecureTransportProtocol: true
    }}
  }))
  execFileSync(process.execPath, [cli, 'build', '--ci', '--debug', '--no-bundle', '--config', config, '--', '--locked'], {
    stdio: 'inherit'
  })
  const test = spawn('pwsh', ['-NoProfile', '-File', 'scripts/check-update-restart.ps1'], {stdio:'inherit'})
  const [code] = await once(test, 'exit')
  if (code !== 0 || downloads !== 3) throw Error(`Unexpected result: exit ${code}, ${downloads} downloads`)
  console.log('PASS: damaged download and mismatched version rejected, signed release installed and restarted')
} finally {
  server.close()
  server.closeAllConnections()
}
