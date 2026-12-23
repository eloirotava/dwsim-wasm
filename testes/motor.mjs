// Resolve os fluxogramas no Chrome e compara com o resultado nativo.
// uso: node motor.mjs PASTA_DO_SITE PASTA_NATIVA ARQUIVO...
import { chromium } from 'playwright-core';
import { createServer } from 'node:http';
import { readFileSync, writeFileSync, existsSync } from 'node:fs';
import { basename, extname, join } from 'node:path';

const [site, nativa, ...arquivos] = process.argv.slice(2);
const tipos = { '.html': 'text/html', '.js': 'text/javascript', '.wasm': 'application/wasm', '.json': 'application/json' };
const servidor = createServer((q, r) => {
  const c = join(site, decodeURIComponent(new URL(q.url, 'http://x').pathname));
  const alvo = c.endsWith('/') ? c + 'index.html' : c;
  if (!existsSync(alvo)) { r.writeHead(404); return r.end(); }
  r.writeHead(200, { 'content-type': tipos[extname(alvo)] ?? 'application/octet-stream' });
  r.end(readFileSync(alvo));
}).listen(8123);

const nav = await chromium.launch({ channel: 'chrome' });
const pagina = await nav.newPage();
pagina.on('console', (m) => console.log('  console:', m.text().slice(0, 1500)));
pagina.on('pageerror', (e) => console.log('  erro da página:', String(e.stack ?? e).slice(0, 1500)));
await pagina.goto('http://localhost:8123/?teste');
await pagina.waitForFunction(() => window.pronto || window.falhou, null, { timeout: 180000 });
const falhou = await pagina.evaluate(() => window.falhou);
if (falhou) { console.log(falhou); process.exit(1); }
const ini = await pagina.evaluate(() => { try { return motor.iniciar(); } catch (e) { return { falha: String(e.stack ?? e) }; } });
if (ini.falha) { console.log('iniciar:', ini.falha); process.exit(1); }
console.log(`iniciar: ${ini.segundos.toFixed(1)} s, ${ini.compostos} compostos, ${ini.pacotes.length} pacotes`);

const difere = (a, b) => (a === b ? 0 : Math.abs(a - b) / Math.max(Math.abs(a), Math.abs(b), 1e-6));
let ruins = 0;
const linhas = ['| Fluxograma | Nativo | Wasm | Maior diferença | Resultado |', '|---|---|---|---|---|'];
for (const a of arquivos) {
  const nome = basename(a);
  const n = JSON.parse(readFileSync(join(nativa, nome + '.json')));
  const b64 = readFileSync(a).toString('base64');
  const w = await pagina.evaluate(({ nome, b64 }) => {
    try { return motor.resolver(nome, Uint8Array.from(atob(b64), (c) => c.charCodeAt(0))); }
    catch (e) { return { falha: String(e.stack ?? e) }; }
  }, { nome, b64 });
  let maior = 0, onde = '';
  if (!w.falha && !n.falha) {
    for (const [i, c] of n.correntes.entries()) {
      const d = w.correntes[i];
      for (const k of ['T', 'P', 'W', 'H']) {
        const e = difere(c[k], d?.[k]);
        if (!(e <= maior)) { maior = e; onde = `${c.nome}.${k}`; }
      }
      c.z.forEach((x, j) => { const e = Math.abs(x - d?.z[j]); if (!(e <= maior)) { maior = e; onde = `${c.nome}.z${j}`; } });
    }
  }
  const ok = !w.falha && !n.falha && w.resolvido === n.resolvido && maior < 1e-3;
  if (!ok) ruins++;
  const situacao = n.falha ? 'nativo falhou' : w.falha ? 'wasm falhou' : ok ? (n.resolvido ? 'igual' : 'igual (não resolve em nenhum)') : 'difere';
  linhas.push(`| ${nome} | ${n.resolver?.toFixed(2) ?? '-'} s | ${w.resolver?.toFixed(2) ?? '-'} s | ${maior.toExponential(1)} ${onde} | ${situacao} |`);
  console.log(linhas.at(-1));
  if (n.falha) console.log('  nativo:', n.falha.slice(0, 1500));
  if (w.falha) console.log('  wasm:', w.falha.slice(0, 2500));
  else if (!ok) console.log('  erros wasm:', w.erros.join('\n').slice(0, 2500), '\n  erros nativo:', n.erros?.join('\n').slice(0, 800));
}
if (process.env.GITHUB_STEP_SUMMARY) writeFileSync(process.env.GITHUB_STEP_SUMMARY, linhas.join('\n') + '\n', { flag: 'a' });
await nav.close();
servidor.close();
console.log(ruins ? `${ruins} de ${arquivos.length} com problema` : `todos os ${arquivos.length} iguais ao nativo`);
process.exit(ruins ? 1 : 0);
