// Molduras das janelas: título, mover, redimensionar, pilha e bloqueio (janela modal).
const TITULO = 30;
const js = new Map();
let topo = 10;
let net, contas;
export const ligar = (exportado, motorNet) => { net = exportado; contas = motorNet; };
export * from './disco.js';

const dentro = (v, min, max) => Math.max(min, Math.min(v, Math.max(min, max)));

function elemento(classe, pai) {
  const e = document.createElement('div');
  e.className = classe;
  pai.append(e);
  return e;
}

function arrasto(alvo, j, ao) {
  alvo.addEventListener('pointerdown', (e) => {
    if (e.button || e.target.tagName === 'BUTTON' || j.max) return;
    e.preventDefault();
    alvo.setPointerCapture(e.pointerId);
    const ini = { x: e.clientX, y: e.clientY, jx: j.x, jy: j.y, l: j.l, a: j.a };
    const mexe = (m) => ao(ini, m.clientX - ini.x, m.clientY - ini.y);
    const solta = () => {
      alvo.removeEventListener('pointermove', mexe);
      alvo.removeEventListener('pointerup', solta);
      alvo.removeEventListener('pointercancel', solta);
    };
    alvo.addEventListener('pointermove', mexe);
    alvo.addEventListener('pointerup', solta);
    alvo.addEventListener('pointercancel', solta);
  });
}

function colocar(j) {
  if (j.principal) return;
  const s = j.moldura.style;
  const t = j.semTitulo ? 0 : TITULO;
  if (j.max) {
    s.left = s.top = '0px'; s.width = '100%'; s.height = '100%';
    j.corpo.style.width = '100%'; j.corpo.style.height = `calc(100% - ${t}px)`;
  } else {
    // a posição que o Avalonia conhece é a do conteúdo; o título fica acima dela
    s.left = `${j.x}px`; s.top = `${j.y - t}px`; s.width = s.height = 'auto';
    j.corpo.style.width = `${j.l}px`; j.corpo.style.height = `${j.a}px`;
  }
}

function mover(j, x, y) {
  j.x = dentro(x, 40 - j.l, innerWidth - 40);
  j.y = dentro(y, j.semTitulo ? 0 : TITULO, innerHeight - 10);
  colocar(j);
}

function maximizar(j, sim) { j.max = sim; colocar(j); }

export function criar(id, principal) {
  const j = { id, principal, x: 60, y: 60, l: 640, a: 480, ml: 120, ma: 40, dono: 0 };
  js.set(id, j);
  j.moldura = elemento(principal ? 'janela principal' : 'janela', document.body);
  if (!principal) {
    j.barra = elemento('titulo', j.moldura);
    j.nome = document.createElement('span');
    const max = document.createElement('button');
    max.textContent = '▢'; max.title = 'Maximizar';
    const x = document.createElement('button');
    x.textContent = '✕'; x.title = 'Fechar'; x.className = 'fechar';
    j.barra.append(j.nome, max, x);
    j.botaoMax = max;
    const alternar = () => { if (j.fixa) return; maximizar(j, !j.max); net.AoMaximizar(id, j.max); };
    max.onclick = alternar;
    j.barra.ondblclick = (e) => { if (e.target.tagName !== 'BUTTON') alternar(); };
    x.onclick = () => net.AoFechar(id);
    arrasto(j.barra, j, (i, dx, dy) => { mover(j, i.jx + dx, i.jy + dy); net.AoMover(id, j.x, j.y); });
  }
  j.corpo = elemento('corpo', j.moldura);
  j.veu = elemento('veu', j.moldura);
  j.veu.addEventListener('pointerdown', (e) => { e.preventDefault(); net.AoTocarBloqueada(id); });
  if (!principal) {
    j.canto = elemento('canto', j.moldura);
    arrasto(j.canto, j, (i, dx, dy) => {
      j.l = Math.max(j.ml, i.l + dx); j.a = Math.max(j.ma, i.a + dy); colocar(j);
    });
    colocar(j);
  }
  j.moldura.addEventListener('pointerdown', () => { if (!j.presa) { subir(j); net.AoAtivar(id); } }, true);
  return j.corpo;
}

// as janelas filhas ficam sempre acima da dona
function subir(j) {
  j.moldura.style.zIndex = j.principal ? 1 : ++topo;
  for (const f of js.values()) if (f.dono === j.id && !f.principal && !j.principal) subir(f);
}

export function mostrar(id, dono) {
  const j = js.get(id);
  j.dono = dono;
  j.moldura.classList.add('visivel');
  subir(j);
}
export function esconder(id) { js.get(id)?.moldura.classList.remove('visivel'); }
export function remover(id) { js.get(id)?.moldura.remove(); js.delete(id); }
export function ativar(id) {
  const j = js.get(id);
  if (!j) return;
  subir(j);
  j.corpo.focus({ preventScroll: true });
}
export function habilitar(id, sim) { const j = js.get(id); if (j) { j.presa = !sim; j.moldura.classList.toggle('presa', !sim); } }
export function titulo(id, texto) {
  const j = js.get(id);
  if (j.principal) document.title = texto || 'DWSIM'; else j.nome.textContent = texto;
  j.texto = texto;
}
export function moldura(id, sim) { const j = js.get(id); if (j.principal) return; j.semTitulo = !sim; j.moldura.classList.toggle('lisa', !sim); colocar(j); }
export function redimensionavel(id, sim) { const j = js.get(id); if (j.principal) return; j.fixa = !sim; j.moldura.classList.toggle('fixa', !sim); }
export function tamanho(id, l, a) { const j = js.get(id); j.l = l; j.a = a; colocar(j); }
export function limites(id, l, a) { const j = js.get(id); j.ml = Math.max(120, l); j.ma = Math.max(40, a); }
export function maximizarJanela(id, sim) { maximizar(js.get(id), sim); }
export { maximizarJanela as maximizar };
export function moverJanela(id, x, y) { mover(js.get(id), x, y); }
export { moverJanela as mover };
export function arrastar() { /* as janelas sem moldura do DWSIM não precisam ser arrastadas */ }
export function tela() { return [innerWidth, innerHeight, devicePixelRatio]; }
export function pronto() { document.getElementById('carregando')?.remove(); window.pronto = true; }

// arquivos do computador ligados aos da página, quando o navegador permite (Chrome e Edge)
const ligados = new Map();
export async function escolherAbrir(varios) {
  if (!window.showOpenFilePicker) return null;
  try {
    const caminhos = [];
    for (const h of await showOpenFilePicker({ multiple: varios })) {
      const f = await h.getFile();
      caminhos.push(net.Receber(f.name, new Uint8Array(await f.arrayBuffer())));
      ligados.set(f.name, h);
    }
    return caminhos.join('\n');
  } catch (e) { if (e.name === 'AbortError') return ''; console.warn(String(e)); return null; }
}
export async function escolherSalvar(nome) {
  if (!window.showSaveFilePicker) return null;
  try {
    const h = await showSaveFilePicker({ suggestedName: nome });
    const final = /\.\w+$/.test(h.name) ? h.name : h.name + (nome.match(/\.\w+$/)?.[0] ?? '');
    ligados.set(final, h);
    return final;
  } catch (e) { if (e.name === 'AbortError') return ''; console.warn(String(e)); return null; }
}
function recado(texto) {
  const e = elemento('recado', document.body);
  e.textContent = texto;
  setTimeout(() => e.remove(), 3500);
}
export async function baixar(nome, dados) {
  const h = ligados.get(nome);
  if (h) try {
    const modo = { mode: 'readwrite' };
    if (await h.queryPermission?.(modo) !== 'granted' && await h.requestPermission(modo) !== 'granted') throw new Error('sem permissão de gravar');
    const w = await h.createWritable();
    await w.write(dados);
    await w.close();
    return recado(`Salvo em ${h.name}`);
  } catch (e) { console.warn(String(e)); ligados.delete(nome); }
  const a = document.createElement('a');
  a.href = URL.createObjectURL(new Blob([dados]));
  a.download = nome;
  a.click();
  setTimeout(() => URL.revokeObjectURL(a.href), 60000);
  recado(`${nome} foi para os downloads`);
}

// --- a segunda cópia do motor (motor.js) --------------------------------------------------------------------
let motor;
export function motorLigar() {
  // aparelho com pouca memória fica com uma cópia só
  if (motor || !window.Worker || (navigator.deviceMemory ?? 8) < 4) return;
  const w = new Worker(new URL('./motor.js', import.meta.url), { type: 'module' });
  const m = motor = { w, espera: null };
  m.pronto = new Promise((ok, erro) => {
    const morrer = (texto) => {
      console.error('cópia do motor:', texto);
      erro(new Error(texto)); m.espera?.erro(new Error(texto));
      w.terminate();
      if (motor === m) motor = null;
    };
    w.onerror = (e) => morrer(String(e.message ?? e));
    w.onmessage = ({ data }) => {
      if (data.pronto) { window.motorPronto = true; ok(); }
      else if (data.morto) morrer(data.morto);
      else if (data.tipo) contas.AoAvisar(data.tipo, data.texto);
      else { const { ok: certo, erro: errado } = m.espera; m.espera = null; data.falha ? errado(new Error(data.falha)) : certo(data.resposta); }
    };
  });
  m.pronto.catch(() => {});
}
export const motorExiste = () => !!motor;
export function motorCalcular(xml, pedido) {
  const m = motor;
  return new Promise((ok, erro) => {
    if (!m) return erro(new Error('sem cópia do motor'));
    m.espera = { ok, erro };
    m.pronto.then(() => m.espera && m.w.postMessage({ xml, pedido }), erro);
  });
}
/** Parar de verdade: a cópia é encerrada no meio da conta, e outra é aberta para a próxima. */
export function motorParar() {
  const m = motor;
  if (!m?.espera) return;
  m.w.terminate();
  motor = null; window.motorPronto = false;
  m.espera.erro(new Error('motor-parado'));
  motorLigar();
}
// para os testes: o que está aberto e onde
window.janelasAbertas = () => [...js.values()].filter((j) => j.moldura.classList.contains('visivel'))
  .map((j) => ({ id: j.id, titulo: j.texto, x: j.x, y: j.y, l: j.l, a: j.a, presa: !!j.presa }));
