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

static class Motor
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
        var correntes = f.SimulationObjects.Values.OfType<MaterialStream>()
            .OrderBy(c => c.GraphicObject.Tag, StringComparer.Ordinal)
            .Select(c => new
            {
                nome = c.GraphicObject.Tag,
                calculada = c.Calculated,
                T = c.GetTemperature(),
                P = c.GetPressure(),
                W = c.GetMassFlow(),
                H = c.GetMassEnthalpy(),
                z = c.GetOverallComposition()
            }).ToArray();
        return JsonConvert.SerializeObject(new
        {
            nome, abrir, resolver, resolvido = f.Solved, objetos = f.SimulationObjects.Count,
            erros = erros.Select(e => e.ToString()).ToArray(), correntes
        });
    }
}
