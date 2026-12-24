// Join native smoke-test frames into PNG contact sheets.
import { readFileSync,writeFileSync } from 'node:fs';
import { deflateSync, crc32 } from 'node:zlib';
const U=n=>{let b=Buffer.alloc(4);b.writeUInt32BE(n);return b};
function chunk(tag,data){
  const payload=Buffer.concat([Buffer.from(tag),data]);
  return Buffer.concat([U(data.length),payload,U(crc32(payload))]);
}
const cats=6;
for(let group=0;group<6;group++) {
  const count=group===5?5:cats,step=group===4?2:1,rows=640/step,w=480*count/step;
  const pixels=Buffer.alloc((3*w+1)*rows);
  for(let id=0;id<count;id++){
    const b=readFileSync(new URL('.check/frame-'+String(group*cats+id).padStart(2,'0')+'.ppm',import.meta.url));
    const offset=b.length-480*640*3;
    for(let y=0;y<rows;y++)for(let x=0;x<480/step;x++){
      const src=offset+3*(y*480+x)*step;
      b.copy(pixels,(3*w+1)*y+1+3*(id*480/step+x),src,src+3);
    }
  }
  writeFileSync(new URL('.check/sheet-'+group+'.png',import.meta.url),Buffer.concat([
    Buffer.from('89504e470d0a1a0a','hex'),
    chunk('IHDR',Buffer.concat([U(w),U(rows),Buffer.from([8,2,0,0,0])])),
    chunk('IDAT',deflateSync(pixels)),chunk('IEND',Buffer.alloc(0))
  ]));
}
