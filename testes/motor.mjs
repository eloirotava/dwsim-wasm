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
// PERFIL=arquivo: onde o tempo vai
async function perfil(arquivo) {
  const pagina = await nav.newPage();
  await pagina.goto('http://localhost:8123/?teste');
  await pagina.waitForFunction(() => window.pronto || window.falhou, null, { timeout: 60000 });
  const cdp = await pagina.context().newCDPSession(pagina);
  await cdp.send('Profiler.enable');
  await cdp.send('Profiler.setSamplingInterval', { interval: 2000 });
  await pagina.evaluate(() => { motor.iniciar(); });
  await cdp.send('Profiler.start');
  await pagina.evaluate(({ nome, b64 }) => { motor.resolver(nome, Uint8Array.from(atob(b64), (c) => c.charCodeAt(0))); }, { nome: basename(arquivo), b64: readFileSync(arquivo).toString('base64') });
  const { profile } = await cdp.send('Profiler.stop');
  const proprio = new Map();
  for (const n of profile.nodes) proprio.set(n.callFrame.functionName, (proprio.get(n.callFrame.functionName) ?? 0) + n.hitCount);
  const total = [...proprio.values()].reduce((a, b) => a + b, 0);
  console.log(`perfil de ${basename(arquivo)}, tempo próprio:`);
  for (const [f, n] of [...proprio].sort((a, b) => b[1] - a[1]).slice(0, 70)) console.log(`  perfil ${(100 * n / total).toFixed(1)}% ${f.slice(0, 160)}`);
  // tempo com tudo o que cada função chama (sem contar recursão duas vezes)
  const porId = new Map(profile.nodes.map((n) => [n.id, n])), junto = new Map();
  (function desce(n, pilha) {
    let soma = n.hitCount;
    const f = n.callFrame.functionName, novo = !pilha.has(f);
    if (novo) pilha.add(f);
    for (const c of n.children ?? []) soma += desce(porId.get(c), pilha);
    if (novo) { pilha.delete(f); junto.set(f, (junto.get(f) ?? 0) + soma); }
    return soma;
  })(profile.nodes[0], new Set());
  console.log('com o que chama:');
  for (const [f, n] of [...junto].sort((a, b) => b[1] - a[1]).slice(0, 110)) console.log(`  junto ${(100 * n / total).toFixed(1)}% ${f.slice(0, 160)}`);
  await pagina.close();
}
if (process.env.PERFIL) for (const a of arquivos.filter((a) => a.includes(process.env.PERFIL))) await perfil(a).catch((e) => console.log('perfil falhou:', String(e).slice(0, 500)));
const resultados = new Map();
const fila = [...arquivos];
await Promise.all([1, 2, 3].map(async () => {
  for (let a; (a = fila.shift());) resultados.set(a, await resolver(basename(a), readFileSync(a).toString('base64')));
}));

const difere = (a, b) => (a === b ? 0 : Math.abs(a - b) / Math.max(Math.abs(a), Math.abs(b), 1e-6));
// maior diferença entre duas listas de correntes
function comparar(n, w) {
  let maior = 0, onde = '';
  for (const [i, c] of n.entries()) {
    const d = w[i];
    for (const k of ['T', 'P', 'W', 'H']) {
      const e = difere(c[k], d?.[k]);
      if (!(e <= maior)) { maior = e; onde = `${c.nome}.${k}`; }
    }
    c.z.forEach((x, j) => { const e = Math.abs(x - d?.z[j]); if (!(e <= maior)) { maior = e; onde = `${c.nome}.z${j}`; } });
  }
  return [maior, onde];
}
let ruins = 0;
const linhas = ['| Fluxograma | Nativo | Wasm | Maior diferença | Resultado |', '|---|---|---|---|---|'];
for (const a of arquivos) {
  const nome = basename(a);
  const n = JSON.parse(readFileSync(join(nativa, nome + '.json')));
  const w = resultados.get(a);
  const [maior, onde] = w.falha || n.falha ? [0, ''] : comparar(n.correntes, w.correntes);
  const ok = !w.falha && !n.falha && w.resolvido === n.resolvido && maior < 1e-3;
  if (!ok) ruins++;
  const situacao = n.falha ? 'nativo falhou' : w.falha ? 'wasm falhou' : ok ? (n.resolvido ? 'igual' : 'igual (não resolve em nenhum)') : 'difere';
  linhas.push(`| ${nome} | ${n.resolver?.toFixed(2) ?? '-'} s | ${w.resolver?.toFixed(2) ?? '-'} s | ${maior.toExponential(1)} ${onde} | ${situacao} |`);
  console.log(linhas.at(-1));
  if (n.falha) console.log('  nativo:', n.falha.slice(0, 1500));
  if (w.falha) console.log('  wasm:', w.falha.slice(0, process.env.DETALHE ? 12000 : 1200));
  else if (!ok) console.log('  erros wasm:', w.erros.join('\n').slice(0, 1200), '\n  erros nativo:', n.erros?.join('\n').slice(0, 800));
  if (n.hidratos && !w.falha) {
    n.hidratos.forEach((h, i) => console.log(`  hidratos nativo: ${h}\n  hidratos wasm:   ${w.hidratos[i]}`));
    // o texto traz 8 algarismos; compara os números com folga
    const nums = (l) => l.join(' ').match(/-?\d+(\.\d+)?(E[+-]?\d+)?/gi).map(Number), [a, b] = [nums(n.hidratos), nums(w.hidratos)];
    const bom = a.length === b.length && a.every((x, i) => difere(x, b[i]) < 1e-3);
    if (!bom) ruins++;
    linhas.push(`| ${nome}, hidratos | | | | ${bom ? 'igual' : 'difere'} |`);
    console.log(linhas.at(-1));
  }
  if (n.dinamica && !w.falha) {
    const [dn, dw] = [n.dinamica, w.dinamica], [m, o] = comparar(dn.correntes, dw.correntes);
    const bom = dn.passos > 0 && dn.passos === dw.passos && !dn.erros.length && !dw.erros.length && m < 1e-3;
    if (!bom) ruins++;
    linhas.push(`| ${nome}, dinâmica (${dw.passos} de ${dn.passos} passos) | ${dn.segundos.toFixed(2)} s | ${dw.segundos.toFixed(2)} s | ${m.toExponential(1)} ${o} | ${bom ? 'igual' : 'difere'} |`);
    console.log(linhas.at(-1));
    if (!bom) console.log('  erros wasm:', dw.erros.join('\n').slice(0, 1500), '\n  erros nativo:', dn.erros.join('\n').slice(0, 1500));
  }
}
if (process.env.GITHUB_STEP_SUMMARY) writeFileSync(process.env.GITHUB_STEP_SUMMARY, linhas.join('\n') + '\n', { flag: 'a' });
await Promise.race([nav.close(), new Promise((ok) => setTimeout(ok, 5000))]);
servidor.close();
console.log(ruins ? `${ruins} comparações com problema` : `todos os ${arquivos.length} iguais ao nativo`);
process.exit(ruins ? 1 : 0);
