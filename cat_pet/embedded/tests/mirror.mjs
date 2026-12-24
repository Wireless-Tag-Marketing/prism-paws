// node embedded/tests/mirror.mjs after installing the staged desktop's dependencies.
// Exercise the real TypeScript with a deferred JPEG encoder and an in-memory Tauri link.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { runInNewContext } from 'node:vm';
import ts from '../../.tools/p4-desktop/KuroCat/node_modules/typescript/lib/typescript.js';

const source = readFileSync(new URL('../windows/mirror.ts', import.meta.url), 'utf8');
const js = ts.transpileModule(source, {
  compilerOptions: { module: ts.ModuleKind.CommonJS, target: ts.ScriptTarget.ES2022 },
}).outputText;
const normal = { epoch:0, prism:false, size:416, dx:0, dy:0,
  rotation:0, mirror_x:false, mirror_y:true };
let profile = { ...normal, epoch:1, prism:true };
let onView, onSleep, finish, poll, wakes=0, now=0, reads=0;
const frames=[], draws=[], passes=[];
const gradient = { addColorStop() {} };
const ctx = { createLinearGradient:()=>gradient };
for (const name of ['save','restore','fillRect','translate','scale','rotate','drawImage']) {
  ctx[name] = (...a) => draws.push([name,...a]);
}
const stage = {
  getContext:()=>ctx,
  toBlob(cb, type) {
    assert.equal(type,'image/jpeg');
    assert.equal(finish,undefined,'single in-flight JPEG only');
    finish = async (duringRead) => {
      finish=undefined;
      await cb({type, size:1024, arrayBuffer: async()=>{
        reads++;
        duringRead?.();
        return new ArrayBuffer(1024);
      }});
    };
  },
};
const mirror={};
runInNewContext(js, {
  exports: mirror,
  document: { createElement:()=>stage },
  performance: { now:()=>now },
  setInterval(cb) { poll=cb; },
  require: () => ({
    async listen(event, cb) {
      if (event==='kuro-display-sleep') { onSleep=cb; return; }
      assert.equal(event,'pet-mirror-view');
      onView = cb;
    },
    async invoke(cmd, _data, opts) {
      if (cmd==='pet_ready') {
        onView({payload:profile}); // Race the stale initial snapshot.
        return normal;
      }
      if (cmd==='pet_blank') frames.push('blank');
      else {
        assert.equal(cmd,'pet_frame');
        frames.push(Number(opts.headers['x-pet-epoch']));
      }
      return true;
    },
  }),
});
const canvas={ id:'pet-canvas-3d', width:420, height:440, isConnected:true,
  classList:{contains:()=>false} };
const scene={}, camera={}, hud={visible:true, children:[{}]};
const renderer={
  domElement:canvas, autoClear:true,
  render(s,c) {
    assert.equal(c,camera);
    passes.push([s===scene ? 'scene' : 'hud',hud.visible,this.autoClear]);
  },
  setClearColor(...args) { passes.push(['clear',...args]); },
};
function draw(privateMode=false, chroma=null, geometry=null) {
  passes.length=draws.length=0;
  mirror.renderPet(renderer,scene,camera,hud,privateMode,chroma,geometry);
}
function update(changes) {
  profile = {...profile, epoch:profile.epoch+1, ...changes};
  onView({payload:profile});
}

await mirror.startMirror(()=>wakes++);
assert.deepEqual([stage.width,stage.height],[480,640]);
draw();
assert.equal(ctx.fillStyle,'#000');
assert.deepEqual(passes,[['scene',false,true],['hud',true,false]]);
assert.ok(renderer.autoClear && hud.visible);
assert.deepEqual(draws[3],['scale',1,-1]);
update({rotation:1,mirror_x:true,mirror_y:false,size:320,dx:-80,dy:120});
draw();
assert.deepEqual(passes,[['scene',true,true]]);
assert.equal(draws.length,0);
await finish();
assert.deepEqual(frames,[],'old JPEG must not carry the new view epoch');
assert.equal(wakes,2,'a switch during encoding must wake an idle scene');

canvas.width=1920;
draw(false,null,{baseWidth:420,baseHeight:440,width:1920,height:440,offsetX:957,offsetY:0});
assert.deepEqual(draws.slice(0,5),[
  ['fillRect',0,0,480,640],['save'],['translate',160,440],['scale',-1,1],['rotate',Math.PI/2],
]);
assert.deepEqual(draws[5].slice(0,6),['drawImage',canvas,957,0,420,440]);
assert.equal(draws[5].at(-1),320);
assert.deepEqual(draws[6],['restore']);
await finish();
assert.deepEqual(frames,[2]);

canvas.width=420;
draw();
assert.equal(finish,undefined,'cadence gate');
now=25;
draw(false,'#00ff00');
assert.deepEqual(passes,[['clear',0,0],['scene',false,true],['clear','#00ff00',1],['scene',true,true]]);
draw(true);
await finish();
assert.deepEqual(frames,[2,'blank'],'privacy cancels the pending encode');

update({prism:false});
draw();
assert.deepEqual(passes,[['scene',true,true]]);
assert.equal(ctx.fillStyle,gradient);
assert.equal(draws.length,2);
await finish();
assert.deepEqual(frames,[2,'blank',3]);
canvas.isConnected=false;
poll();
assert.deepEqual(frames,[2,'blank',3,'blank']);

// IDLE also arrives when the pipe closes. Do no work beyond desktop rendering.
canvas.isConnected=true;
now+=25;
draw();
const beforeIdle = { wakes, reads, frames: frames.length };
update({active:false});
await finish();
for (let i=0; i<120; ++i) {
  now+=25;
  draw(false,'#00ff00');
  assert.deepEqual(passes,[['scene',true,true]]);
  assert.equal(draws.length,0);
  assert.equal(finish,undefined);
}
assert.deepEqual({wakes,reads,frames:frames.length},beforeIdle,'idle must cancel pending JPEGs');
update({active:true});
assert.equal(wakes,beforeIdle.wakes+1,'resume must wake the renderer');
draw();
await finish();
assert.equal(frames.at(-1),profile.epoch);

// A fast pause and resume may race the asynchronous Blob read.
const beforePause = frames.length;
now+=25;
draw();
await finish(() => {
  update({active:false});
  update({active:true});
});
assert.equal(frames.length,beforePause);
draw();
await finish();
assert.equal(frames.at(-1),profile.epoch);

// Locking Windows stops animation. Blank once, then refresh immediately on wake.
now+=25;
draw();
const beforeSleep = frames.length;
onSleep({payload:true});
await finish();
draw();
assert.equal(finish,undefined);
assert.deepEqual(frames.slice(beforeSleep),['blank']);
const beforeWake = wakes;
onSleep({payload:false});
assert.equal(wakes,beforeWake+1);
draw();
await finish();
assert.deepEqual(frames.slice(beforeSleep),['blank',profile.epoch]);
update({active:false});
onSleep({payload:true});
onSleep({payload:false});
draw();
assert.equal(finish,undefined,'waking Windows must not resume a paused stream');
console.log('Mirror transform, handover, privacy, idle, resume, sleep and stale-frame checks passed.');
