// A segunda cópia do motor: abre o DWSIM sem interface e resolve o que a página mandar.
import { dotnet } from './_framework/dotnet.js';
try {
  const { getAssemblyExports, getConfig, setModuleImports } = await dotnet
    .withEnvironmentVariable('LC_ALL', navigator.language.replace('-', '_') + '.UTF-8')
    .create();
  setModuleImports('motor', { avisar: (tipo, texto) => postMessage({ tipo, texto }) });
  const { Motor } = (await getAssemblyExports(getConfig().mainAssemblyName)).DwsimWasm;
  Motor.Preparar(navigator.language);
  addEventListener('message', ({ data }) => {
    try { postMessage({ resposta: Motor.Atender(data.xml, data.pedido) }); }
    catch (e) { postMessage({ falha: String(e?.stack ?? e) }); }
  });
  postMessage({ pronto: true });
} catch (e) { postMessage({ morto: String(e?.stack ?? e) }); }
