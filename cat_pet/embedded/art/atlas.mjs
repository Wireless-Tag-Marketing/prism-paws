// Deterministic sprite compiler for KuroCat's own RGBA8 pose exports.
// Native modules and network downloads are not needed.
import { readFileSync, writeFileSync } from 'node:fs';
import { inflateSync } from 'node:zlib';

function decode(name, dir='../../runtime/portraits/') {
  const b = readFileSync(new URL(dir + name + '.png', import.meta.url));
  const w = b.readUInt32BE(16), h = b.readUInt32BE(20);
  if (w !== 660 || b[24] !== 8 || b[25] !== 6 || b[28] !== 0) throw Error('Expected non-interlaced RGBA8 ' + name);
  const blocks = [];
  for (let i=8; i<b.length;) {
    const n=b.readUInt32BE(i);
    if (b.toString('ascii',i+4,i+8)==='IDAT') blocks.push(b.subarray(i+8,i+8+n));
    i += n+12;
  }
  const bytes=inflateSync(Buffer.concat(blocks));
  const row=4*w, rgba=Buffer.alloc(row*h);
  for (let y=0,p=0,i=0; y<h; y++) {
    const filter=bytes[p++];
    for(let x=0; x<row; x++, i++) {
      const l=x<4?0:rgba[i-4], u=y?rgba[i-row]:0, d=x<4||!y?0:rgba[i-row-4];
      const a=Math.abs(u-d), b=Math.abs(l-d), c=Math.abs(l+u-2*d);
      const paeth=a<=b && a<=c ? l : b<=c ? u : d;
      rgba[i]=bytes[p++]+[0,l,u,(l+u)>>1,paeth][filter];
    }
  }
  const sample=(x,y)=> {
    if (y<0 || y>=h || x<0 || x>=w) return [0,0,0,0];
    const i=y*row+4*x;
    return rgba.subarray(i,i+4);
  };
  return Object.assign(sample,{height:h});
}

const frames=[];
function add(w,h,get) {
  const frame=Buffer.alloc(w*h*2);
  for (let y=0;y<h;y++) for (let x=0;x<w;x++){
    const [r,g,b,a]=get(x,y);
    if (a>=110) frame.writeUInt16LE(((r>>3)<<11|(g>>2)<<5|(b>>3))||1,2*(y*w+x));
  }
  frames.push(frame);
}
const cats=['nannan','orange-tabby','ruyi','jinbao','black','paopao'];
for (const [id,name] of cats.entries()) {
  // Paopao's dark striped forelegs cover a white bib. Render the underlying
  // fur directly so neither stripes nor pupils are baked into the base pose.
  const clean=name==='paopao';
  const raw=clean?decode('paopao-base','./'):decode(name);
  if(clean && raw.height!==610) throw Error('Recalibrate Paopao for the new camera framing');
  // Echo's 614px export starts at row 6 (ear tips). The keyboard and
  // shoulders are 18px lower than on the standard 596px exports.
  const offset=clean?raw.height-596:id===0?16:id===1?18:0;
  add(520,440,(i,j)=>{
    const x=i+120, v=j-12, y=v+offset;
    const px=raw(x,y);
    if (clean || px[3]<100) return px;
    // Leave the coat, neckwear and tag together. Eyes, front paws and the
    // input devices are articulated by the panel compositor at runtime.
    const u=Math.abs(x-309), eyeY=[136,132,139,139,138][id];
    if (id===1) {
      // Reconstruct Echo's cream cheeks and tapered blaze under the
      // tilted eyes, including their dark outlines and glints when shut.
      const du=u-48.5;
      const eye=(du/32)**2+((v-eyeY+.2*du)/26)**2;
      if (eye<1) {
        const edge=13+.21*(v-115)+.06*Math.max(0,v-138)**2;
        const white=Math.max(0,Math.min(1,(edge+6-u)/12));
        const cream=raw(309,y);
        const ginger=raw(x<309?245:373,124);
        return [0,1,2].map(k=>ginger[k]+(cream[k]-ginger[k])*white).concat(255);
      }
      // Follow the outer edge of each foreleg without sampling orange
      // flank stripes into the broad white chest or covering the hind paws.
      if (v>292) {
        const edge=112-.228*(v-302)-.45*Math.max(0,v-399);
        const amount=Math.max(0,Math.min(1,(v-292)/24,(edge-u)/9));
        // Extend the unoccluded 23px centre strip along the rounded belly.
        const chest=raw(309+x%23-11,Math.min(445,y+Math.round(u*u/500)));
        return [0,1,2].map(k=>px[k]+(chest[k]-px[k])*amount).concat(px[3]);
      }
      return px;
    }
    if (((u-50)/36)**2 + ((v-eyeY)/35)**2 < 1.12 ||
        ((id===0||id===2) && v>eyeY-30 && v<eyeY-13 && u>=64 && u<=93)) {
      if (id===0 && px[0]>px[1]+65 && px[0]>175) return px;
      if (id===2 && px[0]>230 && px[1]>225 && px[2]>204 && v>eyeY+9) return px;
      if (id===3 && px[0]>93 && px[0]<126 && px[2]>120) return px;
      if (id===4 && px[0]<57 && px[1]<56) return px;
      return [[195,105,57,255],[246,169,86,255],[127,144,167,255],
        [115,127,148,255],[23,24,28,255]][id];
    }
    // Ink underneath both moving forelegs, preserving the original bib.
    if(v>292 && v<427 && u<97 && (v<397 || u<78)){
      const bib= [1,1,1,0,0][id] && u < 66-(v-292)*.14;
      const sample=raw(bib?309:185,Math.min(y,366));
      const amount=Math.max(0,Math.min(1,(v-292)/46,(96-u)/22));
      return [0,1,2].map(k=>px[k]+(sample[k]-px[k])*amount).concat(255);
    }
    return px;
  });
}
const raw=decode('black');
function keyboardX(y) {
  return y<36?85:y<45?83:y<55?79:y<65?71:63;
}
add(660,172,(x,y)=>x>=keyboardX(y) && y>=8+(x-112)/42 ? raw(x,y+425) : [0,0,0,0]);
add(88,68,(x,y)=>x<keyboardX(y)?raw(x,y+425):[0,0,0,0]);
const atlas=Buffer.concat(frames);
writeFileSync(new URL('../firmware/components/pet_render/pet_atlas.bin',import.meta.url),atlas);
console.log('Compiled',frames.length,'sprites,',atlas.length,'bytes');
