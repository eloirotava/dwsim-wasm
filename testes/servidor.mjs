import { createServer } from 'node:http';
import { existsSync, readFileSync, statSync } from 'node:fs';
import { extname, join } from 'node:path';
const tipos = { '.html': 'text/html', '.js': 'text/javascript', '.wasm': 'application/wasm', '.json': 'application/json' };
export const servir = (pasta, porta) => createServer((q, r) => {
  const c = join(pasta, decodeURIComponent(new URL(q.url, 'http://x').pathname));
  const alvo = c.endsWith('/') ? c + 'index.html' : c;
  if (!existsSync(alvo) || statSync(alvo).isDirectory()) { r.writeHead(404); return r.end(); }
  r.writeHead(200, { 'content-type': tipos[extname(alvo)] ?? 'application/octet-stream' });
  r.end(readFileSync(alvo));
}).listen(porta);
