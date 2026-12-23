// Abre um fluxograma do DWSIM, resolve e devolve as correntes de matéria em JSON.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using DWSIM.Automation;
using DWSIM.Interfaces;
using DWSIM.Thermodynamics.Streams;
using Newtonsoft.Json;

static partial class Motor
{
    static Automation3 _dwsim;

    public static string Iniciar()
    {
        var t = Stopwatch.StartNew();
        System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
        _dwsim ??= new Automation3();
        return JsonConvert.SerializeObject(new
        {
            segundos = t.Elapsed.TotalSeconds,
            compostos = _dwsim.AvailableCompounds.Count,
            pacotes = _dwsim.AvailablePropertyPackages.Keys.ToArray()
        });
    }

    public static string Resolver(string nome, byte[] arquivo)
    {
        var caminho = Path.Combine(Path.GetTempPath(), nome);
        File.WriteAllBytes(caminho, arquivo);
        var t = Stopwatch.StartNew();
        var f = _dwsim.LoadFlowsheet(caminho, null);
        var abrir = t.Elapsed.TotalSeconds;
        // o que veio salvo no arquivo não pode passar por resultado
        foreach (var o in f.SimulationObjects.Values) o.Calculated = false;
        t.Restart();
        List<Exception> erros = _dwsim.CalculateFlowsheet4(f);
        var resolver = t.Elapsed.TotalSeconds;
        var correntes = Correntes(f);
        return JsonConvert.SerializeObject(new
        {
            nome, abrir, resolver, resolvido = f.Solved, objetos = f.SimulationObjects.Count,
            erros = erros.Select(e => e.ToString()).ToArray(), correntes, gravado = Gravado(f), dinamica = Dinamica(nome, f), hidratos = Hidratos(nome, f)
        });
    }

    // formação de hidratos na condição do exemplo (não forma) e em condição de gasoduto submarino
    static object Hidratos(string nome, IFlowsheet f)
    {
        if (!nome.StartsWith("ThreePhaseSeparator")) return null;
        var c = f.SimulationObjects.Values.OfType<MaterialStream>().First(x => x.GraphicObject.Tag == "feed");
        var (T0, P0) = (c.GetTemperature(), c.GetPressure());
        return (from m in Enum.GetValues<DWSIM.Thermodynamics.Utilities.Hydrates.HydrateModel>()
                from x in new[] { (T0, P0), (277.15, 5e6), (280.0, 1e7) }
                select Hidrato(c, m, x.Item1, x.Item2)).ToArray();
    }

    static string Hidrato(MaterialStream c, DWSIM.Thermodynamics.Utilities.Hydrates.HydrateModel m, double T, double P)
    {
        try
        {
            c.SetTemperature(T); c.SetPressure(P);
            var r = DWSIM.Thermodynamics.Utilities.Hydrates.HydrateCalculator.Calculate(c, m, false);
            return FormattableString.Invariant($"{m} {T} K, {P} Pa: forma={r.FormsHydrate} {r.FormedStructure} Pf={r.FormationPressure:G8} Tf={r.FormationTemperature:G8}");
        }
        catch (Exception e) { return FormattableString.Invariant($"{m} {T} K, {P} Pa: {e.Message}"); }
    }

    // os primeiros passos da simulação dinâmica, se o arquivo tiver uma
    static object Dinamica(string nome, IFlowsheet f)
    {
        if (f.DynamicsManager.ScheduleList.Count == 0) return null;
        var t = Stopwatch.StartNew();
        try
        {
            var r = new DWSIM.Automation.DynamicRunner.IntegratorRunner(f).Run(
                new DWSIM.Automation.DynamicRunner.IntegratorRunOptions { MaxSteps = nome.StartsWith("ControleDeNivel") ? 100000 : f.SimulationObjects.Count > 10 ? 10 : 60 });
            return new { segundos = t.Elapsed.TotalSeconds, passos = r.Steps, erros = r.Exceptions.Select(e => e.ToString()).ToArray(), correntes = Correntes(f), gravado = Gravado(f) };
        }
        catch (Exception e) { return new { segundos = 0.0, passos = 0, erros = new[] { e.ToString() }, correntes = Array.Empty<object>() }; }
    }

    // impressão digital do estado que o DWSIM grava a cada passo da dinâmica
    static string Gravado(IFlowsheet f)
    {
        var xml = f.GetSnapshot(DWSIM.Interfaces.Enums.SnapshotType.ObjectData).ToString();
        if (GuardarEm != null) File.WriteAllText(GuardarEm, xml);
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(xml)))[..16];
    }
    public static string GuardarEm;

    static object[] Correntes(IFlowsheet f) => f.SimulationObjects.Values.OfType<MaterialStream>()
        .OrderBy(c => c.GraphicObject.Tag, StringComparer.Ordinal)
        .Select(c => (object)new
        {
            nome = c.GraphicObject.Tag,
            calculada = c.Calculated,
            T = c.GetTemperature(),
            P = c.GetPressure(),
            W = c.GetMassFlow(),
            H = c.GetMassEnthalpy(),
            z = c.GetOverallComposition()
        }).ToArray();
}
