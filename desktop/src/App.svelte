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
  let editing = $state.raw<Snapshot>()
  let update = $state.raw<Update | null>(null)
  let error = $state('')
  let editId = $state(0)

  function edit(snapshot: Snapshot) {
    editing = snapshot
    data = snapshot
    editId++
  }
  $effect(() => {
    if (!settings && data) document.documentElement.dataset.theme = data.prefs.Theme
  })

  onMount(() => {
    const target = { kind: 'Webview' as const, label }
    const subscriptions = [
      listen<Snapshot>('snapshot', e => data = e.payload, {target}),
      listen<Snapshot>('edit', e => edit(e.payload), {target})
    ]
    async function connect() {
      await Promise.all(subscriptions)
      const initial = await invoke<Snapshot>('initial')
      data = initial
      if (settings) {
        if (!editing) edit(initial)
      } else if (!initial.smoke && initial.prefs.CheckUpdates) {
        update = await invoke<Update | null>('check_update').catch(() => null)
      }
    }
    connect().catch(e => error = String(e))
    return () => { for (const unsub of subscriptions) void unsub.then(fn => fn()) }
  })
</script>

{#if error}
  <p class="error" role="alert">{error}</p>
{:else if data}
  {#if settings && editing}
    {#key editId}
      <Settings initial={editing} />
    {/key}
  {:else if !settings}
    <Toolbar {data} available={!!update && data.prefs.CheckUpdates && data.skipped !== update.version} />
  {/if}
{/if}
