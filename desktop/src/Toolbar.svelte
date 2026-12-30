<script lang="ts">
  import { ArrowLeft, ArrowRight, ChevronDown, GripVertical, House, MousePointer2,
    PictureInPicture2, RotateCw, Settings2, SquareArrowOutUpLeft } from '@lucide/svelte'
  import { action, keyLabel, type Snapshot } from './bridge'

  let { data, available }: {data: Snapshot, available: boolean} = $props()
  let address = $state('')
  let editing = $state(false)
  let error = $state('')
  let addressError = $state('')
  let field = $state<HTMLInputElement>()
  let settingsTip = $derived(data.preferencesOpen ? '设置已打开，全局快捷键已暂停' :
    data.conflicts.length ? '快捷键被占用，请在设置中更换' :
    data.warning || (available ? '有新版本，打开设置查看' : '设置'))
  $effect(() => {
    if (!editing && !addressError) address = data.url
  })
  $effect(() => {
    if (!error) return
    const timer = setTimeout(() => error = '', 5000)
    return () => clearTimeout(timer)
  })

  async function run(name: string, input?: string) {
    error = ''
    try {
      await action(name, input)
      if (name === 'navigate') {
        addressError = ''
        field?.blur()
      }
    } catch (reason) {
      if (name === 'navigate') addressError = String(reason)
      else error = String(reason)
    }
  }
  function keyboard(e: KeyboardEvent) {
    if (e.ctrlKey && e.key.toLowerCase() === 'l' && !data.mini) {
      e.preventDefault()
      field?.focus()
      field?.select()
    }
    if (e.key === 'Escape') {
      error = ''
      addressError = ''
      field?.blur()
    }
  }
</script>

<svelte:window onkeydown={keyboard} />
{#if data.mini && !data.locked}
  <nav class="mini" aria-label="小窗工具栏">
    <button class="grip" title="拖动小窗" aria-label="拖动小窗"
      onmousedown={e => { if (e.button === 0) run('drag') }}
      ondblclick={() => run('mini')}><GripVertical /></button>
    <button title="鼠标穿透" aria-label="鼠标穿透" onclick={() => run('lock')}>
      <MousePointer2 /><span>穿透</span>
    </button>
    <button title="返回选片" aria-label="返回选片" onclick={() => run('mini')}>
      <SquareArrowOutUpLeft /><span>选片</span>
    </button>
    <button title="隐藏到托盘" aria-label="隐藏到托盘" onclick={() => run('hide')}><ChevronDown /></button>
  </nav>
{:else if !data.mini}
  <nav class="main" aria-label="选片工具栏">
    <button title="后退" aria-label="后退" onclick={() => run('back')}><ArrowLeft /></button>
    <button title="刷新" aria-label="刷新" onclick={() => run('refresh')}><RotateCw /></button>
    <button class="home" title="B 站首页" aria-label="B 站首页" onclick={() => run('navigate','')}><House /></button>
    <form class={{invalid: !!addressError}} onsubmit={event => {event.preventDefault(); run('navigate', address)}}>
      <input type="text" aria-label="B 站链接或 BV 号" spellcheck="false" autocomplete="off"
        placeholder="粘贴 B 站链接或 BV 号" bind:this={field} bind:value={address}
        onfocus={() => {editing = true; field?.select()}} oninput={() => addressError = ''}
        onblur={() => editing = false} />
      {#if addressError}<button type="button" class="inline-error" aria-live="polite" title={addressError}
          onmousedown={e => e.preventDefault()}
          onclick={() => {field?.focus(); addressError = ''}}>{addressError}</button>{/if}
      <button type="submit" title="打开链接" aria-label="打开链接"
        onmousedown={e => e.preventDefault()}><ArrowRight /></button>
    </form>
    <button class="primary" title={'置顶小窗 · ' + keyLabel(data.prefs.ToggleMiniMode)}
      aria-label="置顶小窗" onclick={() => run('mini')}><PictureInPicture2 /><span>置顶小窗</span></button>
    <button class={{notice: data.warning || available, conflict: data.conflicts.length > 0}}
      title={settingsTip} aria-label="设置" onclick={() => run('settings')}>
      <Settings2 /><span>{data.preferencesOpen ? '热键已暂停' : data.conflicts.length ? '快捷键冲突' : '设置'}</span>
    </button>
  </nav>
{/if}
{#if error}
  <div class="operation-error" role="alert">
    <span title={error}>{error}</span>
    <button aria-label="关闭错误提示" onclick={() => error = ''}>×</button>
  </div>
{/if}
