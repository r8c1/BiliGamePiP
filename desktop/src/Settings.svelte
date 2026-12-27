<script lang="ts">
  import { onMount, untrack } from 'svelte'
  import { invoke } from '@tauri-apps/api/core'
  import { ArrowUpRight, Keyboard, Monitor, Moon, Sun, SlidersHorizontal, RefreshCw } from '@lucide/svelte'
  import { action, capture, keys, keyLabel, shortcuts, type Shortcut, type Snapshot, type Update } from './bridge'

  let { initial }: { initial: Snapshot } = $props()
  const themes = [
    {id: 'system', text: '系统', icon: Monitor},
    {id: 'light', text: '浅色', icon: Sun},
    {id: 'dark', text: '深色', icon: Moon}
  ] as const
  let draft = $state(untrack(() => structuredClone(initial.prefs)))
  let recording = $state<Shortcut | null>(null)
  let saving = $state(false)
  let error = $state(untrack(() => initial.warning))
  let status = $state('')
  let busy = $state(false)
  let available = $state.raw<Update | null>(null)

  onMount(() => {
    if (!initial.smoke && initial.prefs.CheckUpdates && document.visibilityState === 'visible') void check(true)
    return () => { document.documentElement.dataset.theme = initial.prefs.Theme }
  })
  $effect(() => { document.documentElement.dataset.theme = draft.Theme })

  function keydown(e: KeyboardEvent) {
    if (recording === null) {
      if (e.key === 'Escape') void perform('cancel')
      return
    }
    e.preventDefault()
    if (e.key === 'Escape') {
      recording = null
      return
    }
    if (/^Numpad(\d|Decimal)$/.test(e.code) && (e.keyCode < 96 || e.keyCode > 111)) {
      error = '请开启 Num Lock 后再录入小键盘数字'
      return
    }
    const binding = capture(e)
    if (!binding || e.repeat) return
    const duplicate = keys.find(key => key !== recording && binding.VirtualKey &&
      draft[key].Modifiers === binding.Modifiers && draft[key].VirtualKey === binding.VirtualKey)
    if (duplicate) {
      error = '此组合已用于“' + shortcuts[duplicate] + '”，请换一个'
      return
    }
    draft[recording] = binding
    error = ''
    recording = null
  }

  async function perform(name: 'save' | 'cancel') {
    if (saving) return
    saving = true
    error = ''
    try {
      await action(name, undefined, name === 'save' ? $state.snapshot(draft) : undefined)
    } catch (e) { error = String(e) }
    finally { saving = false }
  }

  async function check(automatic = false) {
    busy = true
    status = automatic ? '' : '正在检查更新…'
    available = null
    try {
      const update = await invoke<Update | null>('check_update')
      if (update && (!automatic || update.version !== initial.skipped)) available = update
      else if (!automatic) status = '没有可用的新版本'
    } catch (e) { if (!automatic) status = String(e) }
    finally { busy = false }
  }
  async function install(update: Update) {
    busy = true
    try {
      if (update.signed) {
        status = '正在下载并验证签名…'
        await invoke('install_update', {version: update.version})
      } else await invoke('releases')
    } catch (e) { status = String(e) }
    finally { busy = false }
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
        <button type="button" class="text-link" onclick={() => {
          for (const key of keys) draft[key] = {...initial.defaults[key]}
          error = ''
        }}>恢复默认</button>
      </h2>
      <p class="hint">点击按键后录入新组合，Delete 清除，Esc 取消。</p>
      {#each keys as key}
        <div class="row shortcut">
          <span>{shortcuts[key]}</span>
          <button type="button" class={['binding',{recording: recording === key}]}
            title={keyLabel(draft[key])} aria-label={'录制' + shortcuts[key]}
            onblur={() => { if (recording === key) recording = null }}
            onclick={() => {recording = recording === key ? null : key; error = ''}}>
            {recording === key ? '请按下快捷键…' : keyLabel(draft[key])}
          </button>
        </div>
      {/each}
    </section>

    <section>
      <h2><RefreshCw />版本更新<small>v{initial.version}</small>
        <button type="button" class="text-link" disabled={busy} onclick={() => check()}>检查更新</button>
      </h2>
      <label class="auto"><input type="checkbox" bind:checked={draft.CheckUpdates} />启动时检查更新</label>
      {#if available}
        <div class="row update">
          <span>发现 v{available.version}</span>
          <button type="button" disabled={busy} onclick={() => available && skip(available.version)}>跳过</button>
          <button type="button" disabled={busy} onclick={() => available && install(available)}>
            {available.signed ? '安装更新' : '发布页'}<ArrowUpRight />
          </button>
        </div>
      {/if}
      <p class="hint" role="status">{status}</p>
    </section>
  </main>

  <footer>
    {#if error}<span class="error" role="alert">{error}</span>{/if}
    <button type="button" disabled={saving} onclick={() => perform('cancel')}>取消</button>
    <button class="primary" type="submit" disabled={saving || recording !== null}>保存</button>
  </footer>
</form>
