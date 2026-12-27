// Rasterize the installer's two original vector scenes to the 24-bit format
// required by NSIS. Run after installing the Playwright Chromium browser.
import { chromium } from '@playwright/test'
import { writeFile } from 'node:fs/promises'

const scene = `
<defs>
  <g id="pine"><path d="M0 0L-4 12l2-1-4 9 3-1-5 10 7-1v6h2v-6l7 1-5-10 3 1-4-9 2 1Z"/></g>
  <g id="screen" stroke-linecap="round" stroke-linejoin="round">
    <rect x="-32" y="-22" width="64" height="43" rx="8" fill="#18181d"/>
    <path d="M-5 21h-19q-8 0-8-8v-27q0-8 8-8h48q8 0 8 8v12" fill="none" stroke="#ff87a9" stroke-width="3.5"/>
    <path d="M-10-10L4-1l-14 9Z" fill="#fff7f2" stroke="#fff7f2" stroke-width="2"/>
    <rect x="5" y="6" width="30" height="19" rx="4" fill="#18181d" stroke="#fff7f2" stroke-width="3"/>
  </g>
</defs>
<circle cx="105" cy="176" r="45" fill="#fb7299"/>
<path d="M0 173l22-10 14 4 17-10 17 16 10-3 13 10 21 2 20-16 17 4 13-10v155H0Z" fill="#b84f76"/>
<path d="M0 161l18 14 12-2 4 5 10-2 33 15 22-5 20 13 23-12 9-12 13 2v138H0Z" fill="#7c3d60"/>
<path d="M0 197l27-9 18 9 25 1 25 9 14-4 13 3 42-19v128H0Z" fill="#52314c"/>
<path d="M0 213h164v102H0Z" fill="#d96a8a"/>
<path d="M63 216h61l-39 2 24 3-12 1 8 3-22 2 10 2-17 4 10 3-29 7H42l18-6-12-2 17-4-8-2 22-6-14-2 21-3Z" fill="#ffb497"/>
<path d="M0 178l8 5 25 18 8 1 13 8 21 5-53 2 14 3-36 5Z" fill="#32263c"/>
<path d="M164 176l-13 10-5 13-18 6-5 6-26 3 32 3-17 5 52 6Z" fill="#32263c"/>
<g fill="#32263c">
  <use href="#pine" transform="translate(15 168) scale(.9 1)"/><use href="#pine" transform="translate(24 182) scale(.7)"/>
  <use href="#pine" transform="translate(28 178) scale(.55 .85)"/><use href="#pine" transform="translate(37 189) scale(.5)"/>
  <use href="#pine" transform="translate(157 155) scale(1.1 1.4)"/><use href="#pine" transform="translate(146 181) scale(.6 .8)"/>
  <use href="#pine" transform="translate(139 190) scale(.6)"/><use href="#pine" transform="translate(132 193) scale(.45)"/>
</g>
<path d="M0 221l24 8 10 14 38 9 23-13 48-5 21-17v98H0Z" fill="#38263f"/>
<g fill="#211f30">
  <path d="M0 228l12 17 18-3 10 14 44 11 29-16 51-16v80H0Z"/>
  <use href="#pine" transform="translate(31 217) scale(1 1.2)"/><use href="#pine" transform="translate(43 235) scale(.8)"/>
  <use href="#pine" transform="translate(105 231)"/><use href="#pine" transform="translate(115 219) scale(1.2)"/>
  <use href="#pine" transform="translate(128 201) scale(1.5)"/>
</g>
<g fill="#141418">
  <path d="M0 258l20 3 46 23 26-4 24-16 29-7 19-13v71H0Z"/>
  <use href="#pine" transform="translate(7 178) scale(2.6 3)"/><use href="#pine" transform="translate(20 211) scale(2.4)"/>
  <use href="#pine" transform="translate(31 234) scale(1.5)"/><use href="#pine" transform="translate(58 258)"/>
  <use href="#pine" transform="translate(154 172) scale(2.9 3.3)"/><use href="#pine" transform="translate(138 210) scale(2.2)"/>
  <use href="#pine" transform="translate(127 242)"/><use href="#pine" transform="translate(98 261)"/>
</g>`

const sidebar = `
<rect width="164" height="314" fill="#18181d"/>
<g fill="#fda6bb">
  <circle cx="38" cy="31" r="1"/><circle cx="26" cy="108" r=".75"/><circle cx="100" cy="24" r=".8"/>
  <circle cx="143" cy="116" r="1"/><circle cx="124" cy="92" r=".6"/><circle cx="16" cy="57" r=".7"/>
  <path d="M127 32l1 5 4 1-4 1-1 5-1-5-4-1 4-1ZM46 114l1 4 3 1-3 1-1 4-1-4-3-1 3-1Z"/>
</g>
${scene}
<g fill="none" stroke="#261e2c" stroke-width="1.4" stroke-linecap="round">
  <path d="M94 152q4 0 6 3 1-4 5-5M108 146q3 0 4 2 1-3 4-3"/>
</g>
<use href="#screen" x="80" y="76"/>`

const header = `
<rect width="150" height="57" fill="white"/>
<g transform="translate(0 -120) scale(.94)">
  ${scene}
  <path d="M159 134L138 147 121 172 100 196h65v-62Z" fill="#302134"/>
  <g fill="#18181d"><use href="#pine" x="126" y="156"/><use href="#pine" x="135" y="151"/>
    <use href="#pine" transform="translate(148 125) scale(2.3)"/></g>
</g>`

const browser = await chromium.launch({executablePath: process.env.PLAYWRIGHT_CHROMIUM_EXECUTABLE_PATH})
try {
  const page = await browser.newPage()
  for (const [name, width, height, markup] of [['sidebar',164,314,sidebar], ['header',150,57,header]]) {
    const w = width * 2, h = height * 2
    const svg = `<svg xmlns="http://www.w3.org/2000/svg" width="${w}" height="${h}" viewBox="0 0 ${width} ${height}">${markup}</svg>`
    const data = await page.evaluate(async ({svg,w,h}) => {
      const img = new Image()
      img.src = 'data:image/svg+xml;charset=utf-8,' + encodeURIComponent(svg)
      await img.decode()
      const canvas = document.createElement('canvas')
      canvas.width = w
      canvas.height = h
      const ctx = canvas.getContext('2d')
      ctx.drawImage(img,0,0)
      const pixels = ctx.getImageData(0,0,w,h).data
      const stride = (w*3+3) & ~3
      const bmp = new Uint8Array(54 + stride*h)
      const header = new DataView(bmp.buffer)
      header.setUint16(0,0x4d42,true)
      header.setUint32(2,bmp.length,true)
      header.setUint32(10,54,true)
      header.setUint32(14,40,true)
      header.setUint32(18,w,true)
      header.setUint32(22,h,true)
      header.setUint16(26,1,true)
      header.setUint16(28,24,true)
      for (let y=0;y<h;y++) for (let x=0;x<w;x++) {
        const src=(y*w+x)*4
        const dest=54+(h-1-y)*stride+x*3
        bmp[dest]=pixels[src+2]
        bmp[dest+1]=pixels[src+1]
        bmp[dest+2]=pixels[src]
      }
      return {bmp:await new Promise(resolve=>{
        const reader=new FileReader()
        reader.onload=()=>resolve(reader.result.split(',')[1])
        reader.readAsDataURL(new Blob([bmp]))
      }), png:canvas.toDataURL().split(',')[1]}
    },{svg,w,h})
    await writeFile(new URL('../src-tauri/windows/'+name+'.bmp',import.meta.url),Buffer.from(data.bmp,'base64'))
    if (process.env.PREVIEW_DIR) await writeFile(process.env.PREVIEW_DIR+'/'+name+'.png',Buffer.from(data.png,'base64'))
  }
} finally { await browser.close() }
