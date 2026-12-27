import { test, expect } from '@playwright/test'

test.beforeEach(async ({page}) => {
  await page.goto('/smoke.html')
  await page.addScriptTag({path:'src-tauri/src/player.js'})
})

test('B 站播放器优先并限制进度', async ({page}) => {
  const result = await page.evaluate(() => {
    let time = 3, paused = false
    const w = window as any
    w.player = {
      isPaused: () => paused, play: () => paused = false, pause: () => paused = true,
      getCurrentTime: () => time, getDuration: () => 30, seek: (t:number) => time = t
    }
    w.__bgp.toggle()
    w.__bgp.seek(-5)
    const start = time
    w.__bgp.seek(60)
    return {paused, start, time}
  })
  expect(result).toEqual({paused:true,start:0,time:29.9})
  await expect(page.getByRole('status')).toHaveText('+60 秒 · 00:29')
})

test('原生视频回退和无视频提示', async ({page}) => {
  const time = await page.evaluate(() => {
    const media = document.querySelector('video')!
    const w = window as any
    w.__bgp.seek(5)
    const time = media.currentTime
    media.remove()
    w.__bgp.toggle()
    return time
  })
  expect(time).toBe(5)
  await expect(page.getByRole('status')).toContainText('未检测到')
})

test('动态加载直播容器和退出恢复', async ({page}) => {
  await page.evaluate(() => {
    document.body.replaceChildren()
    const w = window as any
    w.__bgp.mini()
    w.__bgp.mini()
    const live = document.createElement('div')
    live.id='live-player-ctnr'
    document.body.append(live)
  })
  await expect(page.locator('html')).toHaveClass('biligamepip-mini-active')
  await expect(page.locator('#live-player-ctnr')).toHaveCSS('position','fixed')
  await page.evaluate(() => (window as any).__bgp.restore())
  await expect(page.locator('#biligamepip-mini-style')).toHaveCount(0)
  await expect(page.locator('html')).not.toHaveClass('biligamepip-mini-active')
})
