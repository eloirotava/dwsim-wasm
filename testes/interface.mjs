// Abre a interface no Chrome e tira fotos.  uso: node interface.mjs SITE FOTOS EXEMPLO
import { chromium, firefox, webkit } from 'playwright-core';
import { copyFileSync, mkdirSync, readdirSync } from 'node:fs';
import { basename, dirname, join } from 'node:path';
import { servir } from './servidor.mjs';

const [site, fotos, exemplo] = process.argv.slice(2);
mkdirSync(fotos, { recursive: true });
for (const a of readdirSync(dirname(exemplo)).filter((a) => a.includes('.dwxm'))) copyFileSync(join(dirname(exemplo), a), join(site, a));
for (const a of readdirSync('exemplos')) copyFileSync(join('exemplos', a), join(site, a));
const servidor = servir(site, 8124);
const nav = await chromium.launch({ channel: 'chrome', args: ['--enable-unsafe-swiftshader'] });
let ruins = 0;

async function abrir(nome, endereco, espera, navegador = nav, tela = {}) {
  const contexto = await navegador.newContext({ viewport: { width: 1400, height: 900 }, locale: 'pt-BR', ...tela });
  // o seletor de arquivos do sistema não aparece num teste; quem quer usá-lo passa um de mentira
  await contexto.addInitScript(() => {
    window.showOpenFilePicker = undefined;
    window.showSaveFilePicker = location.search.includes('gravar')
      ? async ({ suggestedName }) => (await navigator.storage.getDirectory()).getFileHandle(suggestedName, { create: true }) : undefined;
  });
  const p = await contexto.newPage();
  p.on('dialog', (d) => { p.avisou = d.type(); console.log(`  [${nome}] diálogo:`, d.type()); d.accept().catch(() => {}); });
  p.linhas = [];
  p.on('console', (m) => p.linhas.push(m.text()));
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
// menu do alto pela posição, item pela ordem
async function menu(p, x, n) {
  await p.mouse.click(x, 14);
  await p.waitForTimeout(700);
  for (let i = 0; i < n; i++) { await p.keyboard.press('ArrowDown'); await p.waitForTimeout(120); }
  await p.keyboard.press('Enter');
  await p.waitForTimeout(4000);
}
const fechar = async (p) => {
  for (let i = 0; i < 4; i++) {
    const x = p.locator('.titulo .fechar').last();
    if (!await x.count()) return;
    await x.click({ timeout: 3000 }).catch(() => {});
    await p.waitForTimeout(700);
  }
};
// abre cada item de um menu e fotografa
async function itens(nome, x, lista) {
  const p = await abrir(nome, '?abrir=' + basename(exemplo), 8000);
  await p.mouse.click(336, 84);
  await p.waitForTimeout(5000);
  for (const [n, rotulo] of lista) {
    await menu(p, x, n);
    await estado(p, `${nome}-${rotulo}`);
    await fechar(p);
    await p.keyboard.press('Escape');
  }
}
const [UTILIDADES, ANALISE, RESULTADOS] = [451, 522, 597];
const tarefas = {
  // o caso da aula: carga sobe 30%, a malha de nível abre a válvula e assenta
  async nivel() {
    const p = await abrir('nivel', '?abrir=ControleDeNivel.dwxmz', 8000);
    await p.mouse.click(564, 83);
    await p.waitForTimeout(1500);
    await p.mouse.click(110, 884);
    await p.waitForTimeout(2000);
    await p.mouse.click(22, 809);
    for (let i = 1; i <= 6; i++) { await p.waitForTimeout(20000); await estado(p, 'nivel-' + i * 20 + 's'); }
  },
  utilidades1: () => itens('util', UTILIDADES, [[1, 'psv'], [2, 'separador'], [4, 'binario'], [6, 'envelope'], [7, 'critico']]),
  utilidades2: () => itens('util2', UTILIDADES, [[8, 'escoamento-frio'], [9, 'curvas'], [10, 'hidratos'], [11, 'mccabe'], [12, 'eos'], [13, 'pacotes']]),
  analise: () => itens('analise', ANALISE, [[1, 'sensibilidade'], [2, 'otimizador'], [3, 'balanco'], [4, 'verificar'], [6, 'cenarios'], [7, 'controles'], [8, 'grafico']]),
  relatorio: () => itens('relatorio', RESULTADOS, [[1, 'resultados'], [2, 'markdown']]),
  async planilha() {
    const p = await abrir('planilha', '?abrir=' + basename(exemplo), 8000);
    await p.mouse.click(629, 114);
    await p.waitForTimeout(3000);
    await p.mouse.click(340, 276);
    for (const t of ['7', '8', '=A2*B2']) { await p.keyboard.press('F2'); await p.waitForTimeout(300); await p.keyboard.type(t, { delay: 50 }); await p.keyboard.press('Tab'); await p.waitForTimeout(300); }
    await estado(p, 'planilha-f2');
    await p.mouse.click(340, 294);
    for (const t of ['12', '30', '=A3+B3']) { await p.keyboard.type(t, { delay: 50 }); await p.keyboard.press('Tab'); await p.waitForTimeout(300); }
    await p.waitForTimeout(1000);
    await estado(p, 'planilha-conta');
  },
  // tempo real: um passo por segundo de relógio
  async temporeal() {
    const p = await abrir('temporeal', '?abrir=VesselDepressurization.dwxml', 8000);
    await p.mouse.click(564, 83);
    await p.waitForTimeout(2000);
    await p.mouse.click(110, 884);
    await p.waitForTimeout(2000);
    await p.mouse.click(58, 809);
    await p.waitForTimeout(6000);
    await estado(p, 'temporeal-rodando');
    await p.waitForTimeout(5000);
    await estado(p, 'temporeal-depois');
    await p.mouse.click(95, 809);
    await p.waitForTimeout(3000);
    await estado(p, 'temporeal-parada');
  },
  // caso pesado: a conta sai da página, que continua viva, e o Parar para
  async fora() {
    const p = await abrir('fora', '?abrir=ColdNaphthaStabiliser.dwxmz', 5000);
    await p.waitForFunction(() => window.motorPronto, null, { timeout: 120000 });
    const calcular = async () => {
      await p.mouse.click(336, 84);
      await p.waitForTimeout(6000);
      return p.evaluate(() => new Promise((ok) => {
        let ultimo = performance.now(), maior = 0; const fim = ultimo + 5000;
        const q = (t) => { maior = Math.max(maior, t - ultimo); ultimo = t; t < fim ? requestAnimationFrame(q) : ok(Math.round(maior)); };
        requestAnimationFrame(q);
      }));
    };
    const parou = await calcular();
    console.log('fora: maior parada da página durante a conta', parou, 'ms');
    await estado(p, 'fora-calculando');
    const t = Date.now();
    while (!p.linhas.some((l) => l.includes('calculado fora da página')) && Date.now() - t < 200000) await p.waitForTimeout(1000);
    console.log('fora:', p.linhas.find((l) => l.includes('calculado fora')) ?? 'NÃO TERMINOU');
    if (parou > 1000 || !p.linhas.some((l) => l.includes('calculado fora'))) ruins++;
    await p.waitForTimeout(3000);
    await estado(p, 'fora-pronto');
    await p.mouse.click(420, 114);
    await p.waitForTimeout(3000);
    await estado(p, 'fora-resultados');
    await p.mouse.click(323, 114);
    await p.waitForTimeout(1000);
    await calcular();
    const j = (await p.evaluate(() => janelasAbertas())).at(-1);
    await p.mouse.click(j.x + j.l - 60, j.y + j.a - 34);
    await p.waitForTimeout(4000);
    const sobrou = (await p.evaluate(() => janelasAbertas())).length;
    console.log('fora: depois de Parar,', sobrou, 'janela(s)');
    if (sobrou !== 1) ruins++;
    await estado(p, 'fora-parado');
  },
  // mexe, esconde a aba, recarrega: pede confirmação e oferece a cópia
  async recuperar() {
    const p = await abrir('recuperar', '?abrir=' + basename(exemplo), 8000);
    await arrastar(p, [1238, 405], [1000, 600]);
    await p.waitForTimeout(3000);
    await estado(p, 'recuperar-mexido');
    await p.evaluate(() => { Object.defineProperty(document, 'hidden', { value: true, configurable: true }); document.dispatchEvent(new Event('visibilitychange')); });
    await p.waitForTimeout(3000);
    await p.goto('http://localhost:8124/?');
    if (p.avisou !== 'beforeunload') { ruins++; console.log('recuperar: não pediu confirmação ao sair'); }
    await p.waitForFunction(() => window.pronto || window.falhou, null, { timeout: 90000 });
    await p.waitForTimeout(6000);
    await estado(p, 'recuperar-oferta');
    await p.keyboard.press('Enter');
    await p.waitForTimeout(8000);
    await estado(p, 'recuperar-aberto');
  },
  // salvar como: grava no arquivo escolhido, e de novo no mesmo
  async gravar() {
    const p = await abrir('gravar', '?gravar&abrir=' + basename(exemplo), 8000);
    await p.mouse.click(33, 14);
    await p.waitForTimeout(1500);
    await estado(p, 'gravar-menu');
    await p.keyboard.press('Escape');
    await p.mouse.click(700, 650);
    await p.keyboard.press('Control+Shift+S');
    await p.waitForTimeout(6000);
    await estado(p, 'gravar-salvo');
    const tamanho = () => p.evaluate(async () => { for await (const h of (await navigator.storage.getDirectory()).values()) return (await h.getFile()).size; });
    const antes = await tamanho();
    await arrastar(p, [1238, 405], [1000, 600]);
    await p.keyboard.press('Control+S');
    await p.waitForTimeout(6000);
    await estado(p, 'gravar-de-novo');
    if (await tamanho() <= antes) { ruins++; console.log('gravar: Ctrl+S FALHOU, o arquivo não mudou'); }
    // F5 tem de ser do DWSIM, não do navegador
    await p.evaluate(() => addEventListener('keydown', (e) => { if (e.key === 'F5') window.f5 = e.defaultPrevented; }));
    await p.keyboard.press('F5');
    if (!await p.evaluate(() => window.f5)) { ruins++; console.log('gravar: F5 FALHOU, iria recarregar a página'); }
    console.log('gravar:', JSON.stringify(await p.evaluate(async () => { const r = []; for await (const [n, h] of (await navigator.storage.getDirectory()).entries()) r.push([n, (await h.getFile()).size]); return r; })));
  },
  // PSV: resolve o caso e dimensiona o orifício; a conta é conferida à mão com os números da foto
  async psv() {
    const p = await abrir('psv', '?abrir=ValvulaDeAlivio.dwxmz', 8000);
    await p.mouse.click(336, 84);
    await p.waitForTimeout(5000);
    await menu(p, UTILIDADES, 10);
    await p.waitForTimeout(1500);
    await p.mouse.click(930, 399, { clickCount: 3 }); await p.keyboard.press('Control+A'); await p.keyboard.type('0.975');
    await p.mouse.click(700, 739);
    await p.waitForTimeout(2500);
    await estado(p, 'psv-janela');
    await p.mouse.move(700, 600); await p.mouse.wheel(0, 3000);
    await p.waitForTimeout(800);
    await estado(p, 'psv-resultado');
  },
  async otimizador() {
    const p = await abrir('otimizador', '?abrir=SeparacaoEmEstagios.dwxmz', 8000);
    await p.mouse.click(336, 84);
    await p.waitForTimeout(25000);
    await estado(p, 'otimizador-caso');
    await menu(p, ANALISE, 2);
    await p.locator('.titulo button').first().click();
    await p.waitForTimeout(1500);
    await estado(p, 'otimizador-janela');
    await p.mouse.click(166, 798);
    await p.waitForTimeout(150000);
    await estado(p, 'otimizador-pronto');
  },
  // as contas de verdade nas janelas de utilitários e de análise
  async contas() {
    const p = await abrir('contas', '?abrir=' + basename(exemplo), 8000);
    await p.mouse.click(336, 84);
    await p.waitForTimeout(5000);
    for (const [n, rotulo, x, y] of [[9, 'envelope', 369, 744], [7, 'hidratos', 700, 719], [13, 'critico', 840, 286], [8, 'escoamento-frio', 700, 719]]) {
      await menu(p, UTILIDADES, n);
      await p.mouse.click(x, y);
      await p.waitForTimeout(12000);
      await estado(p, 'contas-' + rotulo);
      await fechar(p);
    }
  },
  async pdf() {
    const p = await abrir('pdf', '?abrir=' + basename(exemplo), 8000);
    await p.mouse.click(336, 84);
    await p.waitForTimeout(5000);
    await menu(p, RESULTADOS, 1);
    await p.mouse.click(700, 100);
    await p.waitForTimeout(1000);
    const baixou = p.waitForEvent('download', { timeout: 40000 });
    await p.mouse.click(266, 808);
    try { const d = await baixou; await d.saveAs(join(fotos, d.suggestedFilename())); console.log('relatório:', d.suggestedFilename()); }
    catch { ruins++; console.log('o relatório não foi entregue'); }
    await estado(p, 'pdf-exportado');
  },
  async sensibilidade() {
    const p = await abrir('sensibilidade', '?abrir=' + basename(exemplo), 8000);
    await p.mouse.click(336, 84);
    await p.waitForTimeout(5000);
    await menu(p, ANALISE, 1);
    await p.locator('.titulo button').first().click();
    await p.waitForTimeout(1500);
    await estado(p, 'sens-grande');
    await p.mouse.click(170, 360);
    await p.waitForTimeout(1500);
    await p.mouse.click(63, 667);
    for (const [x, v] of [[83, '300'], [240, '360']]) { await p.mouse.click(x, 422, { clickCount: 3 }); await p.keyboard.press('Control+A'); await p.keyboard.type(v); }
    await p.mouse.click(170, 578);
    await p.waitForTimeout(800);
    await p.keyboard.press('ArrowDown'); await p.keyboard.press('Enter');
    await p.waitForTimeout(800);
    await p.mouse.click(170, 635);
    await p.waitForTimeout(800);
    await p.keyboard.press('End'); await p.keyboard.press('Enter');
    await p.waitForTimeout(500);
    await p.mouse.click(170, 672);
    await p.waitForTimeout(500);
    await p.mouse.move(170, 500); await p.mouse.wheel(0, 3000);
    await p.waitForTimeout(800);
    await p.mouse.click(170, 781);
    await p.waitForTimeout(8000);
    await estado(p, 'sens-pronta');
  },
  // tela de alta densidade de verdade, sem a emulação
  async densa() {
    const n = await chromium.launch({ channel: 'chrome', args: ['--enable-unsafe-swiftshader', '--force-device-scale-factor=2', '--window-size=1400,980'] });
    const p = await abrir('densa', '?abrir=' + basename(exemplo), 8000, n, { viewport: null });
    console.log('densa:', JSON.stringify(await p.evaluate(() => [devicePixelRatio, innerWidth, innerHeight, ...[...document.querySelectorAll('canvas')].map((c) => [c.width, c.clientWidth])])));
    await n.close();
  },
  async navegadores() {
    const tentar = async (nome, motor, tela) => {
      const n = motor ? await motor.launch() : nav;
      const p = await abrir(nome, '?abrir=' + basename(exemplo), 8000, n, tela);
      if (!tela) await p.mouse.click(336, 84); else await p.touchscreen.tap(...(tela.viewport.width > 700 ? [336, 84] : [200, 200]));
      await p.waitForTimeout(5000);
      await estado(p, nome + '-resolvido');
      if (motor) await n.close();
    };
    const feitos = await Promise.allSettled([
      tentar('firefox', firefox), tentar('webkit', webkit),
      tentar('celular', null, { viewport: { width: 412, height: 800 }, isMobile: true, hasTouch: true, deviceScaleFactor: 2 }),
      tentar('celular-deitado', null, { viewport: { width: 915, height: 412 }, isMobile: true, hasTouch: true, deviceScaleFactor: 2 }),
      tentar('tablet', null, { viewport: { width: 1180, height: 820 }, isMobile: true, hasTouch: true, deviceScaleFactor: 2 }),
    ]);
    for (const f of feitos) if (f.status === 'rejected') { ruins++; console.log('navegador falhou:', String(f.reason).slice(0, 600)); }
  },
  // o assistente de simulação nova, página por página
  async nova() {
    const p = await abrir('inicio', '', 5000);
    await assistente(p, true);
  },
  // coluna com controle de nível e de pressão, com degrau na carga
  async dinamica() {
    const nome = 'BenzeneTolueneColumnDynamics.dwxmz';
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
// três por vez, para uma tarefa não roubar o processador da outra; uma que falhe não impede as demais
const pedidas = process.env.TAREFAS?.split(',').filter(Boolean) ?? [];
const fila = Object.entries(tarefas).filter(([n]) => !pedidas.length || pedidas.includes(n));
await Promise.all([1, 2, 3].map(async () => {
  for (let t; (t = fila.shift());) await t[1]().catch((e) => { ruins++; console.log(t[0], 'falhou:', String(e).slice(0, 600)); });
}));
await nav.close();
servidor.close();
process.exit(ruins ? 1 : 0);
