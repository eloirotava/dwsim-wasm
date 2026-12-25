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

    // o mesmo cálculo pela cópia separada (comum/Fora.cs): tem de dar os mesmos números nos objetos de origem
    public static string IdaEVolta(string nome, byte[] arquivo)
    {
        IFlowsheet Abrir()
        {
            var caminho = Path.Combine(Path.GetTempPath(), nome);
            File.WriteAllBytes(caminho, arquivo);
            var f = _dwsim.LoadFlowsheet(caminho, null);
            foreach (var o in f.SimulationObjects.Values) o.Calculated = false;
            return f;
        }
        var direto = Abrir();
        var errosDireto = _dwsim.CalculateFlowsheet4(direto);
        var f = (DWSIM.FlowsheetBase.FlowsheetBase)Abrir();
        var pode = Fora.Pode(f);
        var t = Stopwatch.StartNew();
        var ida = Fora.Empacotar(f); var t1 = t.Elapsed.TotalSeconds; t.Restart();
        var avisos = 0;
        var volta = Fora.Calcular(_dwsim, ida, new Fora.Pedido(), (_, _) => avisos++); var t2 = t.Elapsed.TotalSeconds; t.Restart();
        var erros = Fora.Aplicar(f, volta, out var conta); var t3 = t.Elapsed.TotalSeconds;
        double maior = 0; string onde = "";
        foreach (var a in direto.SimulationObjects.Values)
        {
            var b = f.SimulationObjects[a.Name];
            if (a.Calculated != b.Calculated) { maior = 9; onde += $" {a.GraphicObject.Tag}:calculado {a.Calculated}/{b.Calculated}"; }
            foreach (var p in a.GetProperties(DWSIM.Interfaces.Enums.PropertyType.ALL))
            {
                object x, y; try { x = a.GetPropertyValue(p); y = b.GetPropertyValue(p); } catch { continue; }
                if (x is not double u || y is not double v || u == v || double.IsNaN(u) && double.IsNaN(v)) continue;
                var d = Math.Abs(u - v) / Math.Max(Math.Max(Math.Abs(u), Math.Abs(v)), 1e-6);
                if (!(d <= maior)) { maior = d; onde = $"{a.GraphicObject.Tag}.{p} {u:G8}/{v:G8}"; }
            }
        }
        var bom = maior < 1e-3 && direto.Solved == f.Solved && errosDireto.Count == erros.Count;
        return FormattableString.Invariant($"{(bom ? "igual" : "DIFERE")} | pode={pode} | dif {maior:E1} {onde} | conta {conta:F2} s, empacotar {t1:F2}, cópia {t2:F2}, aplicar {t3:F2}, {ida.Length / 1024} KB, {avisos} avisos, erros {errosDireto.Count}/{erros.Count}");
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
