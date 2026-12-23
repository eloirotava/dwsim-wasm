import { dotnet } from './_framework/dotnet.js';
import { ligar } from './janelas.js';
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
  const net = (await getAssemblyExports(nome)).DwsimWasm.Js;
  ligar(net);
  // ?abrir=exemplo.dwxmz abre a simulação junto com o DWSIM
  const args = [];
  const abrir = new URLSearchParams(location.search).get('abrir');
  if (abrir) {
    const r = await fetch(abrir);
    if (!r.ok) throw new Error(`${abrir}: ${r.status}`);
    args.push(net.Receber(decodeURIComponent(new URL(abrir, location).pathname.split('/').pop()), new Uint8Array(await r.arrayBuffer())));
  }
  await runMain(nome, args);
} catch (e) {
  window.falhou = String(e.stack ?? e);
  console.error(window.falhou);
  const pre = document.createElement('pre');
  pre.textContent = window.falhou;
  etapa.replaceWith('O DWSIM não abriu:', pre);
}
