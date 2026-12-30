<script lang="ts">
  import { onMount, untrack } from 'svelte'
  import { Channel, invoke } from '@tauri-apps/api/core'
  import { ArrowUpRight, Download, Keyboard, Monitor, Moon, Sun, SlidersHorizontal, RefreshCw } from '@lucide/svelte'
  import { action, capture, commonSingleKey, keys, keyLabel, sameBinding, shortcuts,
    type Shortcut, type Snapshot, type Update } from './bridge'

  let { initial }: { initial: Snapshot } = $props()
  const themes = [
    {id: 'system', text: '系统', icon: Monitor},
    {id: 'light', text: '浅色', icon: Sun},
    {id: 'dark', text: '深色', icon: Moon}
  ] as const
  let draft = $state(untrack(() => structuredClone(initial.prefs)))
  let recording = $state<Shortcut | null>(null)
  let testing = $state(false)
  let testResult = $state('')
  let confirmed = $state('')
  let riskNotice = $state<HTMLLabelElement>()
  const risks = $derived(keys.filter(key => commonSingleKey(draft[key]) &&
    !sameBinding(draft[key], initial.prefs[key])).map(key => keyLabel(draft[key])).join('、'))
  const conflicts = $derived(keys.filter(key => initial.conflicts.some(b => sameBinding(b, draft[key]))))
  let saving = $state(false)
  let error = $state(untrack(() => initial.warning))
  let status = $state('')
  let busy = $state(false)
  let downloading = $state(false)
  let percent = $state<number>()
  let failed = $state(false)
  let changed = $derived(JSON.stringify(draft) !== JSON.stringify(initial.prefs))
  let available = $state.raw<Update | null>(null)

  onMount(() => {
    if (!initial.smoke && initial.prefs.CheckUpdates) void check(true)
    return () => { document.documentElement.dataset.theme = initial.prefs.Theme }
  })
  $effect(() => { document.documentElement.dataset.theme = draft.Theme })
  $effect(() => {
    if (risks) riskNotice?.scrollIntoView({block:'nearest'})
  })

  function keydown(e: KeyboardEvent) {
    if (downloading) {
      if (e.key === 'Escape') void cancelDownload()
      return
    }
    if (!testing && recording === null) {
      if (e.key === 'Escape') void perform('cancel')
      return
    }
    if (testing && e.key === 'Tab') return
    e.preventDefault()
    if (e.key === 'Escape') {
      recording = null
      testing = false
      error = ''
      return
    }
    if (/^Numpad(\d|Decimal)$/.test(e.code) && (e.keyCode < 96 || e.keyCode > 111)) {
      error = '请开启 Num Lock 后再使用小键盘数字'
      return
    }
    const binding = capture(e)
    if (!binding || e.repeat) return
    const duplicate = keys.find(key => key !== recording && binding.VirtualKey && sameBinding(draft[key], binding))
    if (testing) {
      error = ''
      testResult = duplicate ? keyLabel(binding) + ' · ' + shortcuts[duplicate] : '未绑定此按键'
      return
    }
    if (!recording) return
    if (duplicate) {
      error = '此组合已用于“' + shortcuts[duplicate] + '”，请换一个'
      return
    }
    draft[recording] = binding
    confirmed = ''
    error = ''
    recording = null
  }

  async function perform(name: 'save' | 'cancel') {
    if (saving || downloading || (name === 'save' && (recording || (risks && confirmed !== risks)))) return
    saving = true
    error = ''
    try {
      await action(name, undefined, name === 'save' ? $state.snapshot(draft) : undefined)
    } catch (e) { error = String(e) }
    finally { saving = false }
  }

  async function check(automatic = false) {
    if (busy) return
    busy = true
    failed = false
    status = automatic ? '' : '正在检查更新…'
    available = null
    try {
      const update = await invoke<Update | null>('check_update')
      if (update && (!automatic || update.version !== initial.skipped)) available = update
      else if (!automatic) status = '没有可用的新版本'
    } catch (e) { if (!automatic) { status = String(e); failed = true } }
    finally { busy = false }
  }
  async function install(update: Update) {
    if (busy || saving) return
    if (!update.signed) return openRelease()
    if (changed) {
      status = '请先保存更改，再打开设置安装更新。'
      return
    }
    busy = true
    downloading = true
    failed = false
    percent = undefined
    status = '正在连接更新服务…'
    const progress = new Channel<{received: number, total: number | null}>()
    progress.onmessage = ({received, total}) => {
      if (!downloading) return
      percent = total ? Math.min(100, Math.floor(received * 100 / total)) : undefined
      status = percent === 100 ? '正在验证签名…' : percent === undefined
        ? '已下载 ' + (received / 1048576).toFixed(1) + ' MB' : '正在下载 ' + percent + '%'
    }
    try {
      await invoke('install_update', {version: update.version, progress})
      status = '即将重启并安装…'
    } catch (e) {
      status = String(e)
      failed = status !== '已取消下载'
    } finally {
      downloading = false
      busy = false
    }
  }
  async function cancelDownload() {
    try { await invoke('cancel_update') }
    catch (e) { status = String(e) }
  }
  async function openRelease() {
    try { await invoke('releases') }
    catch (e) { status = String(e) }
  }
  async function skip(version: string) {
    try {
      await action('skip',version)
      available = null
      status = '已跳过 ' + version
    } catch (e) { status = String(e) }
  }
</script>

<svelte:window onkeydown={keydown} />
<form class="preferences" onsubmit={e => { e.preventDefault(); perform('save') }}>
  <main>
    <fieldset disabled={downloading}>
    <section>
      <h2><SlidersHorizontal />播放与外观</h2>
      <div class="row">
        <span>界面主题</span>
        <div class="themes" role="group" aria-label="界面主题">
          {#each themes as theme}
            <button type="button" aria-pressed={draft.Theme === theme.id}
              onclick={() => draft.Theme = theme.id}><theme.icon />{theme.text}</button>
          {/each}
        </div>
      </div>
      <label class="row">快进和快退
        <span class="value"><input type="number" required min="1" max="60" step="1" bind:value={draft.SeekSeconds} />秒</span>
      </label>
      <label class="row">小窗不透明度
        <span class="value"><input type="range" aria-label="小窗不透明度" min="0.35" max="1"
          step="0.01" bind:value={draft.MiniOpacity} /><output>{Math.round(draft.MiniOpacity * 100)}%</output></span>
      </label>
    </section>

    <section>
      <h2><Keyboard />全局快捷键
        <button type="button" class="text-link" aria-pressed={testing}
          onblur={() => testing = false}
          onclick={() => { testing = !testing; testResult = ''; error = '' }}>
          {testing ? '结束试按' : '试按'}
        </button>
        <button type="button" class="text-link" onclick={() => {
          for (const key of keys) draft[key] = {...initial.defaults[key]}
          confirmed = ''
          error = ''
        }}>恢复默认</button>
      </h2>
      <p class="hint paused">设置打开期间，全局快捷键已暂停。关闭后恢复。</p>
      {#if testing}
        <p class="hint" role="status">{testResult || '请按下快捷键，试按不会控制视频。Esc 结束。'}</p>
      {:else}
        <p class="hint">点击录制，Delete 清除，Esc 取消。小键盘需开启 <span>Num Lock</span>。</p>
      {/if}
      {#each keys as key}
        <div class="row shortcut">
          <span>{shortcuts[key]}{#if conflicts.includes(key)}<strong id={'conflict-' + key} class="occupied">已占用</strong>{/if}</span>
          <button type="button" class={['binding',{recording: recording === key}]}
            title={keyLabel(draft[key])} aria-label={'录制' + shortcuts[key]}
            aria-describedby={conflicts.includes(key) ? 'conflict-' + key : undefined}
            onblur={() => { if (recording === key) recording = null }}
            onclick={() => {recording = recording === key ? null : key; error = ''}}>
            {recording === key ? '请按下快捷键…' : keyLabel(draft[key])}
          </button>
        </div>
      {/each}
      {#if risks}
        <label class="risk" bind:this={riskNotice}>
          <input type="checkbox" checked={confirmed === risks}
            onchange={e => confirmed = e.currentTarget.checked ? risks : ''} />
          <span>单独按 {risks} 会触发全局快捷键，可能影响游戏或打字。我仍要使用这些按键。</span>
        </label>
      {/if}
    </section>

    </fieldset>
    <section class="updates">
      <h2><RefreshCw />版本更新<small>v{initial.version}</small>
        <button type="button" class="text-link" disabled={busy} onclick={() => check()}>检查更新</button>
      </h2>
      <label class="auto"><input type="checkbox" disabled={downloading} bind:checked={draft.CheckUpdates} />启动时检查更新</label>
      {#if available}
        <div class="row update">
          <span>发现 v{available.version}</span>
          {#if downloading}
            <button type="button" onclick={cancelDownload}>取消下载</button>
          {:else}
            <button type="button" disabled={busy} onclick={() => available && skip(available.version)}>跳过</button>
            <button type="button" class={{primary: available.signed}} disabled={busy || saving} onclick={() => available && install(available)}>
              {#if available.signed}<Download />更新并重启{:else}发布页<ArrowUpRight />{/if}
            </button>
          {/if}
        </div>
      {/if}
      {#if downloading}<progress max="100" value={percent} aria-label="更新下载进度"></progress>{/if}
      <p class="hint" role="status">{status}{#if failed}<button type="button" class="text-link" onclick={openRelease}>发布页<ArrowUpRight /></button>{/if}</p>
    </section>
  </main>

  <footer>
    {#if error}<span class="error" role="alert">{error}</span>{/if}
    <button type="button" disabled={saving || downloading} onclick={() => perform('cancel')}>取消</button>
    <button class="primary" type="submit"
      disabled={saving || downloading || recording !== null || (!!risks && confirmed !== risks)}>保存</button>
  </footer>
</form>
