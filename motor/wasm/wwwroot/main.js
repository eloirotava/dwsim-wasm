import { dotnet } from './_framework/dotnet.js';
const saida = document.getElementById('saida');
const campo = document.getElementById('arquivo');
try {
  const { getAssemblyExports, getConfig, runMain } = await dotnet.withDiagnosticTracing(location.search.includes('teste=detalhe')).create();
  await runMain();
  const { Ponte } = await getAssemblyExports(getConfig().mainAssemblyName);
  window.motor = {
    iniciar: () => JSON.parse(Ponte.Iniciar()),
    resolver: (nome, bytes) => JSON.parse(Ponte.Resolver(nome, bytes)),
  };
  if (!location.search.includes('teste')) {
    await new Promise((ok) => setTimeout(ok, 50));
    const r = motor.iniciar();
    saida.textContent = `Pronto: ${r.compostos} compostos, ${r.pacotes.length} pacotes termodinâmicos (${r.segundos.toFixed(1)} s)`;
    campo.disabled = false;
    campo.onchange = async () => {
      const a = campo.files[0];
      const bytes = new Uint8Array(await a.arrayBuffer());
      saida.textContent = 'Resolvendo…';
      await new Promise((ok) => setTimeout(ok, 50));
      try { saida.textContent = JSON.stringify(motor.resolver(a.name, bytes), null, 1); }
      catch (e) { saida.textContent = String(e.stack ?? e); }
    };
  }
  window.pronto = true;
} catch (e) {
  saida.textContent = window.falhou = [e?.name, e?.message, e?.stack, JSON.stringify(e), String(e)].filter(Boolean).join(' | ');
}
