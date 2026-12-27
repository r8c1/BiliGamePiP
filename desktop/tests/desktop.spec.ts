import { test, expect, type Page } from '@playwright/test'
import type { Snapshot, Preferences } from '../src/bridge'

const binding = (VirtualKey: number, Modifiers = 0) => ({ VirtualKey, Modifiers })
const defaults: Preferences = {
  SeekBackward: binding(103), PlayPause: binding(104), SeekForward: binding(105),
  ToggleClickThrough: binding(96), ToggleMiniMode: binding(110),
  SeekSeconds: 5, MiniOpacity: 1, Theme: 'system', CheckUpdates: true
}

async function boot(page: Page, width: number, height: number, mode: 'settings'|'mini'|'main', signed = false) {
  const state: Snapshot = {
    defaults, prefs: { ...defaults, ToggleMiniMode: binding(34, 15) },
    url: 'https://www.bilibili.com/video/BV1Q541167Qg/?' + 'abc'.repeat(40),
    version: '2.0.2', warning: '', mini: mode === 'mini',
    locked: false, skipped: '', smoke: false
  }
  await page.setViewportSize({ width, height })
  await page.addInitScript(({state, label, signed}) => {
    let rejectDownload: (reason: string) => void
    const calls: unknown[] = []
    const callbacks: Function[] = []
    const events = new Map<string, number>()
    Object.assign(window, {
      calls,
      __TAURI_INTERNALS__: {
        metadata: {currentWebview: { label }, currentWindow: { label: 'main' }},
        transformCallback: (fn: Function) => callbacks.push(fn) - 1,
        invoke: async (cmd: string, args: Record<string,any>) => {
          if (cmd === 'plugin:event|listen') {
            events.set(args.event, args.handler)
            return args.handler
          }
          if (cmd === 'initial') return state
          if (cmd === 'check_update') return { version:'2.0.3', signed }
          if (cmd === 'install_update') {
            calls.push({cmd,version:args.version})
            args.progress.onmessage({received: 3, total: 4})
            return new Promise((_, reject) => {
              rejectDownload = reject
              Object.assign(window, {fail: () => reject('签名验证失败，已停止安装')})
            })
          }
          if (cmd === 'cancel_update') rejectDownload('已取消下载')
          if (cmd === 'releases') calls.push({cmd})
          if (cmd === 'action') {
            calls.push(args)
            if (args.input === 'bad') throw new Error('请输入有效的 B 站链接或 BV 号')
            if (args.name === 'mini' || args.name === 'lock') {
              state.mini = args.name === 'mini' ? !state.mini : true
              state.locked = args.name === 'lock'
              callbacks[events.get('snapshot')!]({payload: {...state}})
            }
          }
        }
      }
    })
  }, {state, label: mode === 'settings' ? 'preferences' : 'controls', signed})
  await page.goto('/')
  await expect(page.locator(mode === 'settings' ? '.preferences' : 'nav')).toBeVisible()
}

async function capture(page: Page, name: string) {
  if (process.env.PREVIEW_DIR) await page.screenshot({path: process.env.PREVIEW_DIR + '/' + name + '.png', animations:'disabled'})
}

async function checkGeometry(page: Page) {
  const errors = await page.evaluate(() => {
    const problems = []
    for (const row of document.querySelectorAll('nav, .row, h2, footer, .themes')) {
      const visible = [...row.children].filter(el => el.getBoundingClientRect().width > 0)
      let last = 0
      for (const el of visible) {
        const box = el.getBoundingClientRect()
        if (box.left < last - 0.5 || box.right > innerWidth + 0.5) problems.push(el.outerHTML.slice(0,80))
        if (row.matches('nav') && (box.top < 0 || box.bottom > innerHeight)) problems.push('超出顶部工具栏')
        last = box.right
      }
    }
    for (const btn of document.querySelectorAll('button')) {
      if (btn.scrollWidth > btn.clientWidth + 1 || btn.scrollHeight > btn.clientHeight + 1) {
        problems.push('按钮被裁切 ' + btn.outerHTML.slice(0,80))
      }
    }
    if (document.documentElement.scrollWidth > innerWidth) problems.push('横向滚动')
    return problems
  })
  expect(errors).toEqual([])
}

for (const scale of [1,1.25,1.5,1.75,2]) {
  test.describe('缩放 ' + scale, () => {
    test.use({ deviceScaleFactor: scale })
    test('选片、置顶和穿透布局', async ({ page }) => {
      await boot(page, 1120, 56, 'main')
      for (const width of [1120, 680, 601, 600, 441, 380]) {
        await page.setViewportSize({width, height:56})
        await checkGeometry(page)
        if (scale === 1) await capture(page, 'main-' + width)
      }
      await page.getByRole('button',{name:'置顶小窗'}).click()
      await expect(page.getByText('穿透')).toBeAttached()
      for (const width of [520, 320, 301, 280]) {
        await page.setViewportSize({width, height:32})
        await checkGeometry(page)
        if (scale === 1) await capture(page, 'mini-' + width)
      }
      await page.getByRole('button',{name:'鼠标穿透'}).click()
      await expect(page.locator('nav')).toHaveCount(0)
    })
  })
}

test('输入地址和错误恢复', async ({page}) => {
  await boot(page, 410, 56, 'main')
  const input = page.getByRole('textbox')
  await input.fill('bad')
  await input.press('Enter')
  await expect(page.locator('.inline-error')).toBeVisible()
  await page.locator('.inline-error').click()
  await input.fill('BV1Q541167Qg')
  await page.getByRole('button',{name:'打开链接'}).click()
  expect(await page.evaluate(() => (window as any).calls.at(-1))).toMatchObject({name:'navigate',input:'BV1Q541167Qg'})
})

test('长快捷键、主题、冲突和保存', async ({page}) => {
  await boot(page, 500, 650, 'settings')
  await checkGeometry(page)
  await capture(page, 'settings')
  await page.getByRole('button',{name:'浅色'}).click()
  await expect(page.locator('html')).toHaveAttribute('data-theme','light')
  await page.setViewportSize({width:360, height:520})
  await checkGeometry(page)
  await capture(page, 'settings-narrow')
  const record = page.getByRole('button',{name:'录制快进'})
  await record.click()
  await record.dispatchEvent('keydown', {key:'Home', code:'Numpad7', keyCode:36})
  await expect(page.getByRole('alert')).toContainText('Num Lock')
  await record.dispatchEvent('keydown', {key:'7', code:'Numpad7', keyCode:103})
  await expect(page.getByRole('alert')).toContainText('快退')
  await page.keyboard.press('Control+Shift+K')
  await expect(record).toHaveText('Ctrl + Shift + K')
  await page.getByRole('button',{name:'录制快退'}).click()
  await page.keyboard.press('Delete')
  await page.getByRole('spinbutton').fill('25')
  await page.getByRole('button',{name:'保存'}).click()
  expect(await page.evaluate(() => (window as any).calls.at(-1))).toMatchObject({
    name:'save', prefs:{SeekSeconds:25, SeekForward:binding(75,6), SeekBackward:binding(0), Theme:'light'}
  })
})

test('更新跳过与取消改键', async ({page}) => {
  await boot(page, 360, 420, 'settings')
  await page.getByRole('button',{name:'录制快退'}).click()
  await page.keyboard.press('Escape')
  await expect(page.getByRole('button',{name:'录制快退'})).toHaveText('Num7')
  await page.getByRole('button',{name:'跳过'}).click()
  await expect(page.getByRole('status').filter({hasText:'已跳过'})).toBeVisible()
  await page.getByRole('button',{name:'检查更新'}).click()
  await expect(page.getByRole('button',{name:'发布页'})).toBeVisible()
  await page.getByRole('button',{name:'取消'}).click()
  expect(await page.evaluate(() => (window as any).calls)).toEqual([{name:'skip',input:'2.0.3'}, {name:'cancel'}])
})

test('应用内更新显示进度，允许取消、重试和验证失败后手动下载', async ({page}) => {
  await boot(page, 360, 420, 'settings', true)
  const install = page.getByRole('button', {name:'更新并重启'})
  await install.click()
  await expect(page.getByRole('progressbar')).toHaveJSProperty('value', 75)
  await expect(page.getByText('正在下载 75%')).toBeVisible()
  await expect(page.getByRole('button', {name:'保存'})).toBeDisabled()
  await checkGeometry(page)
  await page.locator('main').evaluate(el => el.scrollTop = el.scrollHeight)
  await capture(page, 'updater-progress')
  await page.getByRole('button', {name:'取消下载'}).click()
  await expect(page.getByText('已取消下载')).toBeVisible()
  await install.click()
  await page.evaluate(() => (window as any).fail())
  await expect(page.getByText(/签名验证失败/)).toBeVisible()
  await page.getByRole('button', {name:'发布页'}).click()
  expect(await page.evaluate(() => (window as any).calls)).toEqual([
    {cmd:'install_update', version:'2.0.3'}, {cmd:'install_update', version:'2.0.3'}, {cmd:'releases'}
  ])
})

test('未保存的设置不会被重启丢弃', async ({page}) => {
  await boot(page, 360, 420, 'settings', true)
  await page.getByRole('spinbutton').fill('35')
  await page.getByRole('button', {name:'更新并重启'}).click()
  await expect(page.getByText(/请先保存更改/)).toBeVisible()
  expect(await page.evaluate(() => (window as any).calls)).toEqual([])
})
