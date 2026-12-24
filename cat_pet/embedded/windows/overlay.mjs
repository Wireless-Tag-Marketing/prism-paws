// Apply the mirror only to a separate, extracted snapshot, never to the user's desktop checkout.
import fs from 'node:fs';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';
const here=fileURLToPath(new URL('.',import.meta.url));
const root=join(here,'../../.tools/p4-desktop/KuroCat');
const writes = new Map();
function change(name, edits) {
  const path=join(root,name);
  const original=fs.readFileSync(path,'utf8').replaceAll('\r\n','\n');
  let s=original;
  for(const [base, replacement, count=1, previous] of edits) {
    if(s.split(replacement).length === count+1) continue;
    const from = previous && s.includes(previous) ? previous : base;
    if(s.split(from).length !== count+1) throw Error('Unexpected base: '+name+' '+from);
    s=s.replaceAll(from,replacement);
  }
  if(s!==original) writes.set(path,s);
}
change('src-tauri/src/lib.rs',[
  ['mod activity_stats;', 'mod pet_mirror;\nmod activity_stats;'],
  ['pub fn run() {\n    install_panic_crash_log_hook();',
   'pub fn run() {\n    pet_mirror::prepare_portable_launch();\n    install_panic_crash_log_hook();'],
  ['handover_stage::init_main_thread();',
   'handover_stage::init_main_thread();\n            pet_mirror::start(paused_for_setup.clone(), app.handle().clone());',
   1, 'handover_stage::init_main_thread();\n            pet_mirror::start(paused_for_setup.clone());'],
  ['obs::set_privacy_active(active);','obs::set_privacy_active(active);\n                pet_mirror::privacy(active);'],
  ['.invoke_handler(tauri::generate_handler![','.invoke_handler(tauri::generate_handler![\n            pet_mirror::pet_frame, pet_mirror::pet_blank, pet_mirror::pet_ready,'],
]);
change('src/catEngine3d.ts',[
  ["import * as THREE from 'three';","import * as THREE from 'three';\nimport { renderPet } from './mirror';",
   1, "import * as THREE from 'three';\nimport { mirrorPet } from './mirror';"],
  ['private wakeRendering(): void {', 'public wakeRendering(): void {'],
  ['private readonly scene = new THREE.Scene();',
   'private readonly scene = new THREE.Scene();\n  private readonly mirrorHud = new THREE.Scene();'],
  ['this.scene.add(this.catRoot);','this.scene.add(this.catRoot);\n    this.scene.add(this.mirrorHud);'],
  ['this.scene.add(sprite);','this.mirrorHud.add(sprite);',2],
  ['this.scene.remove(popup.sprite);','this.mirrorHud.remove(popup.sprite);',2],
  ...['old','p','fx'].map(id => ['this.scene.remove('+id+'.sprite);','this.mirrorHud.remove('+id+'.sprite);']),
  ['this.renderer.render(this.scene, this.camera);\n\n    if (this.rafId !== frameId)',
   'renderPet(this.renderer, this.scene, this.camera, this.mirrorHud, this.privacyMode,\n' +
   '      this.chromaKeyBg, this.stageViewActive ? this.desktopStage?.geometry : null);\n\n    if (this.rafId !== frameId)',
   1,
   'this.renderer.render(this.scene, this.camera);\n    mirrorPet(this.canvas, this.privacyMode);\n\n    if (this.rafId !== frameId)'],
]);
change('src/main.ts',[
  ['engine3d = created;\n        created.handoverNameTagFor',
   'engine3d = created;\n        void import("./mirror").then(m => m.startMirror(() => engine3d?.wakeRendering()));\n        created.handoverNameTagFor',
   1, 'engine3d = created;\n        void import("./mirror").then(m=>m.startMirror());\n        created.handoverNameTagFor'],
]);
for (const [path, content] of writes) fs.writeFileSync(path,content);
for (const [source, dest] of [['mirror.ts','src'],['pet_mirror.rs','src-tauri/src']]) {
  const path = join(root,dest,source);
  const data = fs.readFileSync(join(here,source));
  if (!fs.existsSync(path) || !data.equals(fs.readFileSync(path))) fs.writeFileSync(path,data);
}
