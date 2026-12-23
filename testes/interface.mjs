// Abre a interface no Chrome e tira fotos.  uso: node interface.mjs SITE FOTOS EXEMPLO
import { chromium } from 'playwright-core';
import { copyFileSync, mkdirSync } from 'node:fs';
import { basename, dirname, join } from 'node:path';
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
async function assistente(p, fotos) {
    const mostrar = (nome) => (fotos ? estado(p, nome) : null);
    await p.mouse.click(371, 230);            // cartão "Nova Simulação"
    await p.waitForTimeout(12000);
    const avancar = () => p.mouse.click(1076, 735);
    await avancar();
    await p.waitForTimeout(8000);
    for (const c of ['Methane', 'Water', 'N-decane']) {
      await p.mouse.click(673, 240, { clickCount: 3 });
      await p.keyboard.type(c, { delay: 40 });
      await p.waitForTimeout(1500);
      await p.keyboard.press('Enter');
      await p.waitForTimeout(1000);
    }
    await mostrar('nova-componentes');
    await avancar();
    await p.waitForTimeout(3000);
    await p.mouse.click(800, 278);            // Peng-Robinson
    await p.waitForTimeout(2000);
    await mostrar('nova-pacote');
    for (const pagina of ['nova-unidades', 'nova-pronta']) {
      await avancar();
      await p.waitForTimeout(4000);
      await mostrar(pagina);
    }
}
async function arrastar(p, [x, y], [ax, ay]) {
  await p.mouse.move(x, y); await p.mouse.down();
  for (let i = 1; i <= 10; i++) { await p.mouse.move(x + (ax - x) * i / 10, y + (ay - y) * i / 10); await p.waitForTimeout(60); }
  await p.mouse.up();
  await p.waitForTimeout(2500);
}
const tarefas = {
  // o assistente de simulação nova, página por página
  async nova() {
    const p = await abrir('inicio', '', 5000);
    await assistente(p, true);
  },
  // coluna com controle de nível e de pressão, com degrau na carga
  async dinamica() {
    const nome = 'BenzeneTolueneColumnDynamics.dwxmz';
    copyFileSync(join(dirname(exemplo), nome), join(site, nome));
    const p = await abrir('dinamica', '?abrir=' + nome, 12000);
    await p.mouse.click(564, 83);             // modo dinâmico
    await p.waitForTimeout(3000);
    await p.mouse.click(110, 884);            // "Controles do Integrador"
    await p.waitForTimeout(3000);
    await estado(p, 'dinamica-pronta');
    await p.mouse.click(22, 800);             // rodar
    await p.waitForTimeout(10000);
    await estado(p, 'dinamica-rodando');
    await p.mouse.click(102, 800);            // parar
    await p.waitForTimeout(3000);
    await p.mouse.click(18, 884);
    await p.waitForTimeout(2000);
    await estado(p, 'dinamica-parada');
  },
  // do zero: componentes, pacote, três correntes e um vaso, até resolver
  async zero() {
    const p = await abrir('zero', '', 5000);
    await assistente(p);
    await p.mouse.click(1295, 146);
    await p.keyboard.type('sepa', { delay: 60 });
    await p.waitForTimeout(3000);
    await arrastar(p, [1238, 560], [600, 420]);   // vaso separador
    await p.mouse.click(1295, 146, { clickCount: 3 });
    await p.keyboard.press('Delete');
    await p.waitForTimeout(3000);
    for (const destino of [[400, 430], [850, 300], [850, 430], [850, 560]]) await arrastar(p, [1323, 305], destino);
    await estado(p, 'zero-objetos');
    const [vaso, carga, gas, oleo, agua] = [[625, 445], [410, 440], [860, 310], [860, 440], [860, 570]];
    for (const [de, para] of [[carga, vaso], [vaso, gas], [vaso, oleo], [vaso, agua]]) {
      await p.mouse.click(448, 147);
      await p.waitForTimeout(400);
      await p.mouse.click(...de); await p.waitForTimeout(700);
      await p.mouse.click(...para); await p.waitForTimeout(1500);
      await p.keyboard.press('Escape');
      await p.waitForTimeout(400);
    }
    await estado(p, 'zero-ligado');
    await p.mouse.click(...carga);
    await p.waitForTimeout(4000);
    await estado(p, 'zero-carga');
    await p.mouse.click(91, 418);                 // "Quantidades dos Componentes"
    await p.waitForTimeout(2000);
    for (const [y, v] of [[539, '0,5'], [565, '0,2'], [591, '0,3']]) {
      await p.mouse.dblclick(126, y);
      await p.waitForTimeout(500);
      await p.keyboard.press('Control+A');
      await p.keyboard.type(v, { delay: 60 });
      await p.keyboard.press('Enter');
      await p.waitForTimeout(700);
    }
    await estado(p, 'zero-composicao');
    await p.mouse.click(216, 701);                // "Aceitar Alterações"
    await p.waitForTimeout(3000);
    await p.mouse.click(70, 387);                 // "Condições da Corrente"
    await p.waitForTimeout(1500);
    for (const [y, v] of [[530, '310'], [567, '2000000']]) {
      await p.mouse.click(190, y, { clickCount: 3 });
      await p.keyboard.press('Control+A');
      await p.keyboard.type(v, { delay: 60 });
      await p.keyboard.press('Enter');
      await p.waitForTimeout(2500);
    }
    await estado(p, 'zero-condicoes');
    await p.mouse.click(336, 84);                 // resolver
    await p.waitForTimeout(10000);
    await estado(p, 'zero-resolvido');
    await p.mouse.click(525, 114);                // "Correntes de Matéria"
    await p.waitForTimeout(3000);
    await estado(p, 'zero-correntes');
  },
  async exemplos() {
    const p = await abrir('inicio-exemplos', '', 4000);
    await p.mouse.click(107, 215);            // "Exemplos e Casos"
    await p.waitForTimeout(8000);
    await estado(p, 'exemplos');
  },
  // um bloco em Python e um CAPE-OPEN, pela interface
  async python() {
    const nome = 'ChemSepColumnSnapshot.dwxmz';
    copyFileSync(join(dirname(exemplo), nome), join(site, nome));
    const p = await abrir('python', '?abrir=' + nome, 10000);
    await p.mouse.click(1150, 700);
    await p.keyboard.press('F5');
    await p.waitForTimeout(12000);
    await estado(p, 'python-resolvido');
  },
  // resolver, editar, desenhar e salvar
  async desenho() {
    const p = await abrir('exemplo', '?abrir=' + encodeURIComponent(basename(exemplo)), 15000);
    await p.mouse.click(1150, 700);           // área vazia do desenho, para dar o foco
    await p.keyboard.press('F5');
    await p.waitForTimeout(8000);
    await estado(p, 'resolvido');
    for (const [nome, x, y, ax, ay] of [['valvula', 1238, 590, 1050, 300], ['bomba', 1238, 405, 1050, 500]]) {
      await arrastar(p, [x, y], [ax, ay]);
      await estado(p, 'arrastou-' + nome);
    }
    await p.mouse.click(448, 147);            // ligar objetos: origem e destino
    await p.mouse.click(635, 366); await p.waitForTimeout(800);
    await p.mouse.click(1064, 314); await p.waitForTimeout(3000);
    await estado(p, 'ligou');
    await p.keyboard.press('Escape');
    await p.mouse.click(388, 467);            // corrente "feed": abre o editor
    await p.waitForTimeout(6000);
    await estado(p, 'editor');
    const baixou = p.waitForEvent('download', { timeout: 20000 });
    await p.mouse.click(19, 84);              // salvar
    try { console.log('salvou:', (await baixou).suggestedFilename()); } catch (e) { ruins++; console.log('salvar não gerou download'); }
    await estado(p, 'salvo');
    await p.mouse.click(412, 114);            // "Resultados"
    await p.waitForTimeout(2000);
    await p.mouse.click(350, 193);
    await p.waitForTimeout(4000);
    await estado(p, 'resultados');
  },
};
// um passo que falhe não impede os outros
await Promise.all(Object.entries(tarefas).filter(([n]) => !process.env.TAREFAS || process.env.TAREFAS.split(',').includes(n)).map(([, t]) => t().catch((e) => { ruins++; console.log('passo falhou:', String(e).slice(0, 600)); })));
await nav.close();
servidor.close();
process.exit(ruins ? 1 : 0);
