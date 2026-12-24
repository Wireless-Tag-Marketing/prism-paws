// Use KuroCat's own WebGL export so the Windows chooser shows the actual skins.
// Run from the project root using Node, then visit the printed loopback address.
import { createServer } from '../KuroCat/node_modules/vite/dist/node/index.js';
import { mkdir, readFile, writeFile } from 'node:fs/promises';
import { fileURLToPath } from 'node:url';
import { randomUUID } from 'node:crypto';
import { join } from 'node:path';

const root = fileURLToPath(new URL('../', import.meta.url));
const output = join(root, 'runtime', 'portraits');
const read = async file => JSON.parse(await readFile(join(root, 'runtime', file), 'utf8'));
const config = await read('defaults.json');
const cats = await read('cats.json');
const ids = Object.keys(config.catNameTags);
if (ids.some(id => !/^[a-z0-9-]+$/.test(id))) throw Error('Invalid cat id');
const nonce = randomUUID();
const origin = 'http://127.0.0.1:1421';
await mkdir(output, {recursive:true});
const pages = new Map(await Promise.all(['portraits', 'handover'].map(async name =>
  ['/' + name, await readFile(join(root, 'tools', name + '.html'), 'utf8')])));
const server = await createServer({
  root: join(root, 'KuroCat'),
  server: { host: '127.0.0.1', port: 1421, strictPort: true, cors: false },
  plugins: [{
    name: 'portrait-export',
    configureServer(vite) {
      vite.middlewares.use(async (req, res, next) => {
        if (pages.has(req.url)) {
          res.setHeader('Content-Type', 'text/html; charset=utf-8');
          return res.end(pages.get(req.url));
        }
        if (req.url === '/profiles.json') {
          res.setHeader('Content-Type', 'application/json');
          return res.end(JSON.stringify({config, cats, nonce}));
        }
        if (!req.url.startsWith('/export/')) return next();
        const id = req.url.slice('/export/'.length);
        const base = id === 'paopao-base' && ids.includes('paopao');
        if ((!ids.includes(id) && !base) || req.method !== 'POST' || req.headers.origin !== origin ||
            req.headers['x-portrait'] !== nonce || !(Number(req.headers['content-length']) <= 2000000)) {
          res.writeHead(403); return res.end();
        }
        try {
          const parts = [];
          for await (const chunk of req) parts.push(chunk);
          const png = Buffer.concat(parts);
          if (png.length < 4000 || png.readUInt32BE(0) !== 0x89504e47) throw Error('Invalid PNG');
          const file = base ? join(root, 'embedded', 'art', 'paopao-base.png') : join(output, id + '.png');
          await writeFile(file, png);
          console.log('Saved', id);
          res.writeHead(204); res.end();
        } catch (e) { next(e); }
      });
    }
  }]
});
await server.listen();
for (const path of pages.keys()) console.log(origin + path);
for (const cat of ['echo', 'paopao']) console.log(origin + '/portraits#' + cat);
process.stdin.setEncoding('utf8');
process.stdin.on('data', async value => {
  if (value.trim() === 'q') { await server.close(); process.exit(0); }
});
