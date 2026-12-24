// Only the pet's own WebGL canvas is sampled, never the desktop or input events.
import { invoke } from '@tauri-apps/api/core';
import { listen } from '@tauri-apps/api/event';
import type { Camera, Scene, WebGLRenderer } from 'three';
import type { HandoverStageGeometry } from './handoverStage';

interface View {
  epoch: number;
  active?: boolean; // Older hosts always capture.
  prism: boolean;
  size: number;
  dx: number;
  dy: number;
  rotation: number;
  mirror_x: boolean;
  mirror_y: boolean;
}

const stage = document.createElement('canvas');
stage.width = 480;
stage.height = 640;
const ctx = stage.getContext('2d', {alpha:false})!;
const paper = ctx.createLinearGradient(0,0,0,640);
paper.addColorStop(0, '#fff8ec');
paper.addColorStop(1, '#ebded0');
let busy = false, next = 0, hidden = true, serial = 0;
const frameMs = 1000 / 40;
let source: HTMLCanvasElement | null = null;
let enabled = false, started = false, sleeping = false;
let view: View | null = null;
let wake: () => void;

function capturing() {
  return enabled && !sleeping && view !== null && view.active !== false;
}

function wakeIfReady() {
  if (!busy && capturing()) wake();
}

export async function startMirror(requestRender: () => void) {
  wake = requestRender;
  if (started) return; // the desktop can recreate the 3D engine
  started = true;
  try {
    // Subscribe before reading the initial snapshot. A newer event wins the race.
    await listen<View>('pet-mirror-view', ({payload}) => {
      view = payload;
      serial++;
      next = 0;
      if (payload.active === false) {
        source = null;
        hidden = true;
      }
      wakeIfReady();
    });
    await listen<boolean>('kuro-display-sleep', ({payload}) => {
      sleeping = payload;
      if (sleeping) suspendMirror();
      else {
        next = 0;
        wakeIfReady();
      }
    });
    const initial = await invoke<View | null>('pet_ready');
    if (!initial) return;
    view ??= initial;
    enabled = true;
    wakeIfReady();
  } catch { enabled = false; }
}

export function suspendMirror() {
  serial++;
  if (!hidden && enabled) {
    hidden = true;
    void invoke('pet_blank').catch(() => {});
  }
}

setInterval(() => {
  if (source && (!source.isConnected || source.classList.contains('hidden'))) suspendMirror();
}, 500);

function compose(canvas: HTMLCanvasElement, v: View, g?: HandoverStageGeometry | null) {
  ctx.fillStyle = v.prism ? '#000' : paper;
  ctx.fillRect(0, 0, 480, 640);
  ctx.imageSmoothingQuality = 'high';
  if (!v.prism) {
    const scale = Math.min(480 / canvas.width, 592 / canvas.height);
    const w = canvas.width * scale, h = canvas.height * scale;
    ctx.drawImage(canvas, (480-w)/2, 32+(592-h)/2, w, h);
    return;
  }

  // During a handover the camera frustum can span the whole monitor. Keep the
  // seated desk at its normal size and let cats walk in/out at the edges.
  const sx = g ? canvas.width * g.offsetX / g.width : 0;
  const sy = g ? canvas.height * g.offsetY / g.height : 0;
  const sw = g ? canvas.width * g.baseWidth / g.width : canvas.width;
  const sh = g ? canvas.height * g.baseHeight / g.height : canvas.height;
  const scale = v.size / Math.max(sw, sh);
  const w = sw * scale, h = sh * scale;
  ctx.save();
  try {
    ctx.translate(240 + v.dx, 320 + v.dy);
    // Canvas post-multiplies transforms: rotate clockwise, then mirror on panel axes.
    ctx.scale(v.mirror_x ? -1 : 1, v.mirror_y ? -1 : 1);
    ctx.rotate(v.rotation * Math.PI / 2);
    ctx.drawImage(canvas, sx, sy, sw, sh, -w/2, -h/2, w, h);
  } finally { ctx.restore(); }
}

function encode(canvas: HTMLCanvasElement, v: View, g?: HandoverStageGeometry | null) {
  const ticket = serial;
  busy = true;
  try {
    compose(canvas, v, g);
    stage.toBlob(async blob => {
      try {
        if (ticket !== serial || !blob || blob.size > 131072 || blob.type !== 'image/jpeg') return;
        const frame = await blob.arrayBuffer();
        if (ticket !== serial || canvas !== source || !canvas.isConnected ||
            canvas.classList.contains('hidden')) return;
        hidden = false;
        enabled = await invoke<boolean>('pet_frame', frame, {
          headers: { 'x-pet-epoch': String(v.epoch) },
        });
      } catch { enabled = false; }
      finally {
        busy = false;
        if (ticket !== serial) wakeIfReady();
      }
    }, 'image/jpeg', 0.84);
  } catch {
    busy = false;
    suspendMirror();
  }
}

export function renderPet(renderer: WebGLRenderer, scene: Scene, camera: Camera, hud: Scene,
                          privateMode: boolean, chroma: string | null, g?: HandoverStageGeometry | null) {
  const canvas = renderer.domElement;
  const v = capturing() && canvas.id === 'pet-canvas-3d' ? view : null;
  if (!v) {
    renderer.render(scene, camera);
    return;
  }
  source = canvas;
  const hide = privateMode || !canvas.width || !canvas.height || !canvas.isConnected ||
    canvas.classList.contains('hidden');
  if (hide) suspendMirror();
  const now = performance.now();
  if (hide || busy || now + 1 < next) {
    renderer.render(scene, camera);
    return;
  }
  next = next > 0 && now - next < frameMs ? next + frameMs : now + frameMs;
  if (!v.prism || (!chroma && !hud.children.length)) {
    renderer.render(scene, camera);
    encode(canvas, v, g);
    return;
  }

  // Sample before the desktop-only text/FX sprites are drawn. A transparent
  // desktop renders the cat exactly once, including while typing.
  hud.visible = false;
  try {
    if (chroma) renderer.setClearColor(0, 0);
    renderer.render(scene, camera);
    encode(canvas, v, g);
  } finally {
    hud.visible = true;
    if (chroma) renderer.setClearColor(chroma, 1);
  }
  if (chroma) {
    // The user's opaque chroma background must stay behind the antialiased cat.
    renderer.render(scene, camera);
  } else {
    const autoClear = renderer.autoClear;
    renderer.autoClear = false;
    try { renderer.render(hud, camera); }
    finally { renderer.autoClear = autoClear; }
  }
}
