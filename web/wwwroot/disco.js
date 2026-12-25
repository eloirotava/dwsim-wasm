// O disco virtual some quando a página fecha. O que importa (configurações, arquivos abertos e salvos, cópias de
// segurança) fica também no IndexedDB, neste navegador, e volta na próxima abertura.
const pedido = (r) => new Promise((ok, erro) => { r.onsuccess = () => ok(r.result); r.onerror = () => erro(r.error); });
let banco;
async function loja(modo) {
  banco ??= (() => { const r = indexedDB.open('dwsim', 1); r.onupgradeneeded = () => r.result.createObjectStore('disco', { keyPath: 'caminho' }); return pedido(r); })();
  return (await banco).transaction('disco', modo).objectStore('disco');
}
const queixa = (e) => console.warn('disco do navegador:', String(e));
export const lerDisco = async () => { try { return await pedido((await loja('readonly')).getAll()); } catch (e) { queixa(e); return []; } };
export const guardar = (caminho, dados, hora) => { loja('readwrite').then((l) => pedido(l.put({ caminho, dados, hora }))).catch(queixa); };
export const apagar = (caminho) => { loja('readwrite').then((l) => pedido(l.delete(caminho))).catch(queixa); };
/** Só a primeira aba oferece a recuperação: as cópias podem ser de outra aba que continua aberta. */
export const primeiraAba = () => new Promise((ok) => {
  if (!navigator.locks) return ok(true);
  navigator.locks.request('dwsim-aba', { ifAvailable: true }, (trava) => { ok(!!trava); return trava && new Promise(() => {}); }).catch(() => ok(true));
});
