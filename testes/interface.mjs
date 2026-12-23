// Abre a interface no Chrome e tira fotos.  uso: node interface.mjs SITE FOTOS EXEMPLO
import { chromium } from 'playwright-core';
import { copyFileSync, mkdirSync } from 'node:fs';
import { basename, join } from 'node:path';
import { servir } from './servidor.mjs';

const [site, fotos, exemplo] = process.argv.slice(2);
mkdirSync(fotos, { recursive: true });
copyFileSync(exemplo, join(site, basename(exemplo)));
const servidor = servir(site, 8124);
const nav = await chromium.launch({ channel: 'chrome', args: ['--enable-unsafe-swiftshader'] });
let ruins = 0;

async function abrir(nome, endereco, espera) {
  const contexto = await nav.newContext({ viewport: { width: 1400, height: 900 }, locale: 'pt-BR' });
  const p = await contexto.newPage();
  const vistos = new Map();
  const dizer = (t) => { const n = (vistos.get(t) ?? 0) + 1; vistos.set(t, n); if (n < 3) console.log(`  [${nome}]`, t.slice(0, 2500)); };
  p.on('console', (m) => dizer(`${m.type()}: ${m.text()}`));
  p.on('pageerror', (e) => dizer('erro: ' + (e.stack ?? e)));
  const t = Date.now();
  await p.goto('http://localhost:8124/' + endereco);
  try {
    await p.waitForFunction(() => window.pronto || window.falhou, null, { timeout: 90000 });
    if (await p.evaluate(() => window.falhou)) throw new Error('não abriu');
    console.log(`${nome}: aberta em ${((Date.now() - t) / 1000).toFixed(1)} s`);
    await p.waitForTimeout(espera);
    console.log(nome, 'janelas:', JSON.stringify(await p.evaluate(() => janelasAbertas())));
  } catch (e) { ruins++; console.log(nome, 'FALHOU:', String(e).slice(0, 500)); }
  await p.screenshot({ path: join(fotos, nome + '.png'), timeout: 60000 }).catch((e) => { ruins++; console.log('sem foto:', String(e).slice(0, 200)); });
  return p;
}

const foto = (p, nome) => p.screenshot({ path: join(fotos, nome + '.png'), timeout: 60000 });
const estado = async (p, nome) => { console.log(nome, 'janelas:', JSON.stringify(await p.evaluate(() => janelasAbertas()))); await foto(p, nome); };

// passos.  um que falhe não impede os outros
await Promise.all([
  (async () => {
    const p = await abrir('inicio', '', 5000);
    await p.mouse.click(371, 230);            // cartão "New Simulation"
    await p.waitForTimeout(8000);
    await estado(p, 'nova');
  })(),
  (async () => {
    const p = await abrir('exemplo', '?abrir=' + encodeURIComponent(basename(exemplo)), 20000);
    await p.mouse.click(700, 650);            // área vazia do desenho, para dar o foco
    await p.keyboard.press('F5');
    await p.waitForTimeout(10000);
    await estado(p, 'resolvido');
    await p.mouse.click(395, 114);            // aba "Results"
    await p.waitForTimeout(4000);
    await estado(p, 'resultados');
  })(),
].map((t) => t.catch((e) => { ruins++; console.log('passo falhou:', String(e).slice(0, 600)); })));
await nav.close();
servidor.close();
process.exit(ruins ? 1 : 0);
