<script lang="ts">
  import { onMount } from 'svelte'
  import { invoke } from '@tauri-apps/api/core'
  import { listen } from '@tauri-apps/api/event'
  import { getCurrentWebview } from '@tauri-apps/api/webview'
  import type { Snapshot, Update } from './bridge'
  import Toolbar from './Toolbar.svelte'
  import Settings from './Settings.svelte'

  const label = getCurrentWebview().label
  const settings = label === 'preferences'
  let data = $state.raw<Snapshot>()
  let update = $state.raw<Update | null>(null)
  let error = $state('')
  $effect(() => {
    if (!settings && data) document.documentElement.dataset.theme = data.prefs.Theme
  })

  onMount(() => {
    const target = { kind: 'Webview' as const, label }
    const subscription = listen<Snapshot>('snapshot', e => data = e.payload, {target})
    async function connect() {
      await subscription
      const initial = await invoke<Snapshot>('initial')
      data ??= initial
      if (!settings && !initial.smoke && initial.prefs.CheckUpdates) {
        update = await invoke<Update | null>('check_update').catch(() => null)
      }
    }
    connect().catch(e => error = String(e))
    return () => { void subscription.then(fn => fn()) }
  })
</script>

{#if error}
  <p class="error" role="alert">{error}</p>
{:else if data}
  {#if settings && data.preferencesOpen}
    <Settings initial={data} />
  {:else if !settings}
    <Toolbar {data} available={!!update && data.prefs.CheckUpdates && data.skipped !== update.version} />
  {/if}
{/if}
