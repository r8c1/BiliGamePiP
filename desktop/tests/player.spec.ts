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

test('拒绝播放不误报成功，也不执行第二次播放', async ({page}) => {
  const errors: Error[] = []
  page.on('pageerror', e => errors.push(e))
  await page.evaluate(() => {
    const w = window as any
    w.attempts = 0
    document.querySelector('video')!.play = async () => { w.attempts++ }
    w.player = {
      isPaused: () => true, pause() {},
      play() { w.attempts++; return Promise.reject(new Error('blocked')) }
    }
    w.__bgp.toggle()
  })
  await expect(page.getByRole('status')).toContainText('播放失败')
  expect(await page.evaluate(() => (window as any).attempts)).toBe(1)
  expect(errors).toEqual([])
})

test('播放未确认时不显示成功，晚到的失败不能覆盖新消息', async ({page}) => {
  const text = await page.evaluate(() => {
    const w = window as any
    w.player = {
      isPaused: () => true, pause() {},
      play: () => new Promise((_, reject) => { w.rejectPlay = reject })
    }
    w.__bgp.toggle()
    return document.getElementById('biligamepip-osd')?.textContent
  })
  expect(text).toBeFalsy()
  await page.evaluate(async () => {
    const w = window as any
    w.__bgp.osd('已解除穿透')
    w.rejectPlay(new Error('late'))
    await new Promise(resolve => setTimeout(resolve, 0))
  })
  await expect(page.getByRole('status')).toHaveText('已解除穿透')
})

test('原生播放器异常时用同一视频接管，部分执行的跳转不会再加一次步长', async ({page}) => {
  const result = await page.evaluate(async () => {
    const media = document.querySelector('video')!
    let paused = true, plays = 0
    Object.defineProperty(media, 'paused', {get: () => paused})
    media.play = async () => { plays++; paused = false }
    const w = window as any
    w.player = {
      play() {}, pause() {}, isPaused() { throw new Error('not ready') },
      getCurrentTime: () => media.currentTime,
      seek(t:number) { media.currentTime = t; throw new Error('partial') }
    }
    await w.__bgp.toggle()
    const notice = document.getElementById('biligamepip-osd')?.textContent
    await w.__bgp.seek(5)
    w.player.seek = () => { throw new Error('not ready') }
    await w.__bgp.seek(5)
    return {plays, paused, notice, time:media.currentTime}
  })
  expect(result).toEqual({plays:1, paused:false, notice:'继续播放', time:10})
  await expect(page.getByRole('status')).toHaveText('+5 秒 · 00:10')
})

test('只存在一个原生 video 时铺满小窗，容器接管及退出时清除回退样式', async ({page}) => {
  await page.setViewportSize({width:480,height:270})
  await page.evaluate(() => {
    const v = document.querySelector('video')!
    document.body.replaceChildren(v)
    ;(window as any).__bgp.mini()
  })
  const video = page.locator('video')
  await expect(video).toHaveCSS('position','fixed')
  await expect(video).toHaveCSS('width','480px')
  await expect(video).toHaveCSS('height','270px')
  await page.evaluate(() => {
    const player = document.createElement('div')
    player.id = 'bilibili-player'
    player.append(document.querySelector('video')!)
    document.body.append(player)
  })
  await expect(video).not.toHaveClass(/biligamepip-mini-media/)
  await expect(page.locator('#bilibili-player')).toHaveCSS('position','fixed')
  await page.evaluate(() => (window as any).__bgp.restore())
  await expect(video).not.toHaveCSS('position','fixed')
})

test('多个不明视频不误控，超时提示返回选片，晚到的播放器仍能恢复', async ({page}) => {
  await page.clock.install()
  await page.evaluate(() => {
    document.body.innerHTML = '<video></video><video></video>'
    const w = window as any
    w.__bgp.seek(5)
    w.__bgp.mini()
  })
  expect(await page.locator('video').evaluateAll(nodes => nodes.map(v => (v as HTMLVideoElement).currentTime))).toEqual([0,0])
  await expect(page.getByRole('status')).toContainText('等待播放器')
  await page.clock.fastForward(3600)
  await expect(page.getByRole('status')).toContainText('托盘返回选片')
  await page.evaluate(() => document.body.innerHTML = '<div class="bpx-player-container"></div>')
  await expect(page.locator('html')).toHaveClass('biligamepip-mini-active')
  await expect(page.getByRole('status')).toHaveCount(0)
})

test('等待期间退出小窗不会遗留定时提示', async ({page}) => {
  await page.clock.install()
  await page.evaluate(() => {
    document.body.replaceChildren()
    const w = window as any
    w.__bgp.mini()
    w.__bgp.restore()
  })
  await page.clock.fastForward(5000)
  await expect(page.getByRole('status')).toHaveCount(0)
})

test('延迟播放确认后再提示，进度未变时不误报快进成功', async ({page}) => {
  await page.clock.install()
  await page.evaluate(() => {
    const w = window as any
    let paused = true
    w.player = {
      isPaused: () => paused, play: () => setTimeout(() => paused = false, 180),
      pause() {}, getCurrentTime: () => 15, seek() {}
    }
    w.__bgp.toggle()
  })
  await expect(page.getByRole('status')).toHaveCount(0)
  await page.clock.runFor(350)
  await expect(page.getByRole('status')).toHaveText('继续播放')
  await page.evaluate(() => (window as any).__bgp.seek(5))
  await expect(page.getByRole('status')).toContainText('跳转失败')
})
