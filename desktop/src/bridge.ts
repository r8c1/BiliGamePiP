import { invoke } from '@tauri-apps/api/core'

export const shortcuts = {
  SeekBackward: '快退',
  PlayPause: '播放 / 暂停',
  SeekForward: '快进',
  ToggleClickThrough: '鼠标穿透',
  ToggleMiniMode: '置顶小窗'
} as const

export type Shortcut = keyof typeof shortcuts
export const keys = Object.keys(shortcuts) as Shortcut[]
export type Binding = { Modifiers: number, VirtualKey: number }
export type Preferences = Record<Shortcut, Binding> & {
  SeekSeconds: number
  MiniOpacity: number
  Theme: 'light' | 'dark' | 'system'
  CheckUpdates: boolean
}

export interface Snapshot {
  prefs: Preferences
  defaults: Preferences
  url: string
  mini: boolean
  locked: boolean
  warning: string
  conflicts: Binding[]
  preferencesOpen: boolean
  version: string
  skipped: string
  smoke: boolean
}
export type Update = {version: string, signed: boolean}

export function action(name: string, input?: string, prefs?: Preferences) {
  return invoke<void>('action', { name, input, prefs })
}

export const shortcutNames: Record<number,string> = {
  9: 'Tab', 13: 'Enter', 19: 'Pause', 20: 'Caps Lock', 32: 'Space',
  33: 'Page Up', 34: 'Page Down', 35: 'End', 36: 'Home', 37: '←', 38: '↑',
  39: '→', 40: '↓', 45: 'Insert', 106: 'Num*', 107: 'Num+', 109: 'Num-',
  110: 'Num.', 111: 'Num/', 144: 'Num Lock', 145: 'Scroll Lock',
  186: ';', 187: '=', 188: ',', 189: '-', 190: '.', 191: '/', 192: '`',
  219: '[', 220: '\\', 221: ']', 222: "'"
}

function keyName(key: number) {
  if (key >= 96 && key <= 105) return 'Num' + (key - 96)
  if (key >= 112 && key <= 135) return 'F' + (key - 111)
  if ((key >= 48 && key <= 57) || (key >= 65 && key <= 90)) return String.fromCharCode(key)
  return shortcutNames[key] ?? 'VK ' + key
}

export function keyLabel(binding: Binding) {
  const { VirtualKey: key, Modifiers: mods } = binding
  if (!key) return '未设置'
  return [mods & 2 && 'Ctrl', mods & 1 && 'Alt', mods & 4 && 'Shift',
    mods & 8 && 'Win', keyName(key)].filter(Boolean).join(' + ')
}

export function sameBinding(a: Binding, b: Binding) {
  return a.VirtualKey === b.VirtualKey && a.Modifiers === b.Modifiers
}

export function commonSingleKey({ VirtualKey: key, Modifiers: mods }: Binding) {
  return !mods && ((key >= 48 && key <= 57) || (key >= 65 && key <= 90) ||
    (key >= 32 && key <= 40) || [9, 13, 20, 144].includes(key))
}

export function capture(e: KeyboardEvent): Binding | undefined {
  // WebView2 exposes the Windows virtual key through keyCode. Keep numpad
  // and navigation keys distinct when migrating 1.x bindings.
  if (['Backspace', 'Delete'].includes(e.key)) return { Modifiers: 0, VirtualKey: 0 }
  if (['Control', 'Shift', 'Alt', 'Meta'].includes(e.key) || !e.keyCode || e.isComposing) return
  return {
    Modifiers: Number(e.altKey) + 2 * Number(e.ctrlKey) + 4 * Number(e.shiftKey) + 8 * Number(e.metaKey),
    VirtualKey: e.keyCode
  }
}
