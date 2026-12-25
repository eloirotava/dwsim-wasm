import { dotnet } from './_framework/dotnet.js';
import { ligar, lerDisco, primeiraAba } from './janelas.js';
const etapa = document.getElementById('etapa');
const barra = document.querySelector('#barra i');
// F5 resolve o fluxograma; não pode recarregar a página
addEventListener('keydown', (e) => { if (e.key === 'F5' && !e.ctrlKey) e.preventDefault(); });
try {
  const { getAssemblyExports, getConfig, runMain } = await dotnet
    .withEnvironmentVariable('LC_ALL', navigator.language.replace('-', '_') + '.UTF-8')
    .withModuleConfig({
      onDownloadResourceProgress: (feitos, total) => {
        barra.style.width = `${(100 * feitos) / total}%`;
        if (feitos === total) etapa.textContent = 'Abrindo…';
      },
    })
    .create();
  const nome = getConfig().mainAssemblyName;
  const { Js: net, Guarda, Motor } = (await getAssemblyExports(nome)).DwsimWasm;
  ligar(net, Motor);
  const primeira = await primeiraAba();
  for (const { caminho, dados, hora } of await lerDisco())
    if (primeira || !caminho.includes('/Backup/')) Guarda.Restaurar(caminho, dados, hora);
  // ?abrir=exemplo.dwxmz abre a simulação junto com o DWSIM
  const args = [];
  const abrir = new URLSearchParams(location.search).get('abrir');
  if (abrir) {
    const r = await fetch(abrir);
    if (!r.ok) throw new Error(`${abrir}: ${r.status}`);
    args.push(net.Receber(decodeURIComponent(new URL(abrir, location).pathname.split('/').pop()), new Uint8Array(await r.arrayBuffer())));
  }
  // sair com trabalho por salvar pede confirmação; esconder a aba já deixa uma cópia de segurança
  const seguro = (f) => { try { return window.pronto && f(); } catch (e) { console.error(String(e)); } };
  addEventListener('beforeunload', (e) => { if (seguro(Guarda.PorSalvar)) { e.preventDefault(); e.returnValue = ''; } });
  document.addEventListener('visibilitychange', () => { if (document.hidden) seguro(Guarda.CopiarAgora); });
  // teclas do DWSIM que o navegador também usa: F5 recarregaria a página em vez de calcular
  addEventListener('keydown', (e) => {
    const ctrl = e.ctrlKey || e.metaKey, tecla = e.key.toLowerCase();
    if (!ctrl && ['f1', 'f5', 'f6', 'f8'].includes(tecla) || ctrl && ['s', 'o'].includes(tecla)) e.preventDefault();
  }, true);
  // soltar um arquivo de simulação na página abre
  addEventListener('dragover', (e) => { if (e.dataTransfer?.types.includes('Files')) e.preventDefault(); }, true);
  addEventListener('drop', async (e) => {
    const f = [...(e.dataTransfer?.files ?? [])].filter((x) => /\.dwxml?z?$/i.test(x.name));
    if (!f.length) return;
    e.preventDefault(); e.stopPropagation();
    for (const x of f) Guarda.Abrir(net.Receber(x.name, new Uint8Array(await x.arrayBuffer())));
  }, true);
  await runMain(nome, args);
} catch (e) {
  window.falhou = String(e.stack ?? e);
  console.error(window.falhou);
  const pre = document.createElement('pre');
  pre.textContent = window.falhou;
  etapa.replaceWith('O DWSIM não abriu:', pre);
}
