// Resolve os fluxogramas no Chrome e compara com o resultado nativo.
// uso: node motor.mjs PASTA_DO_SITE PASTA_NATIVA ARQUIVO...
import { chromium } from 'playwright-core';
import { readFileSync, writeFileSync } from 'node:fs';
import { basename, join } from 'node:path';
import { servir } from './servidor.mjs';

const LIMITE = 150000;
const [site, nativa, ...arquivos] = process.argv.slice(2);
const servidor = servir(site, 8123);
const nav = await chromium.launch({ channel: 'chrome' });

// uma aba por fluxograma: um que não termine não segura os outros
async function resolver(nome, b64) {
  const pagina = await nav.newPage();
  const erros = [];
  pagina.on('pageerror', (e) => erros.push(String(e.stack ?? e)));
  pagina.on('console', (m) => { erros.push(m.text());
    if (erros.length > 60) erros.splice(20, 1);
    if (m.type() === 'error') for (const a of m.args()) a.evaluate((x) => [x?.name, x?.message, x?.stack, x?.status].join(' | ')).then((t) => erros.push(t)).catch(() => {});
  });
  const trabalho = (async () => {
    await pagina.goto('http://localhost:8123/?teste' + (process.env.DETALHE ? '=detalhe' : ''));
    await pagina.waitForFunction(() => window.pronto || window.falhou, null, { timeout: 60000 });
    return await pagina.evaluate(({ nome, b64 }) => {
      if (window.falhou) return { falha: window.falhou };
      try {
        const ini = motor.iniciar();
        return { ...motor.resolver(nome, Uint8Array.from(atob(b64), (c) => c.charCodeAt(0))), iniciar: ini.segundos };
      } catch (e) { 
        const partes = [e?.constructor?.name, e?.name, e?.message, e?.stack, String(e), JSON.stringify(e)];
        for (const k of e && typeof e === 'object' ? Reflect.ownKeys(e) : []) try { partes.push(`${String(k)}=${String(e[k])}`); } catch {}
        return { falha: partes.filter(Boolean).join(' | ') };
      }
    }, { nome, b64 });
  })().catch((e) => ({ falha: String(e) }));
  const r = await Promise.race([trabalho, new Promise((ok) => setTimeout(ok, LIMITE, { falha: `não terminou em ${LIMITE / 1000} s` }))]);
  if (r.falha) r.falha += '\n' + erros.join('\n');
  pagina.close().catch(() => {});
  return r;
}
const resultados = new Map();
const fila = [...arquivos];
await Promise.all([1, 2, 3].map(async () => {
  for (let a; (a = fila.shift());) resultados.set(a, await resolver(basename(a), readFileSync(a).toString('base64')));
}));

const difere = (a, b) => (a === b ? 0 : Math.abs(a - b) / Math.max(Math.abs(a), Math.abs(b), 1e-6));
let ruins = 0;
const linhas = ['| Fluxograma | Nativo | Wasm | Maior diferença | Resultado |', '|---|---|---|---|---|'];
for (const a of arquivos) {
  const nome = basename(a);
  const n = JSON.parse(readFileSync(join(nativa, nome + '.json')));
  const w = resultados.get(a);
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
  if (w.falha) console.log('  wasm:', w.falha.slice(0, process.env.DETALHE ? 12000 : 1200));
  else if (!ok) console.log('  erros wasm:', w.erros.join('\n').slice(0, 1200), '\n  erros nativo:', n.erros?.join('\n').slice(0, 800));
}
if (process.env.GITHUB_STEP_SUMMARY) writeFileSync(process.env.GITHUB_STEP_SUMMARY, linhas.join('\n') + '\n', { flag: 'a' });
await Promise.race([nav.close(), new Promise((ok) => setTimeout(ok, 5000))]);
servidor.close();
console.log(ruins ? `${ruins} de ${arquivos.length} com problema` : `todos os ${arquivos.length} iguais ao nativo`);
process.exit(ruins ? 1 : 0);
