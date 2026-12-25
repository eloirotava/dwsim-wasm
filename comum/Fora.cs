// Calcular fora da página: o fluxograma vai em XML para outra cópia do motor, é resolvido lá, e os resultados
// voltam para os mesmos objetos. Usa a gravação e a restauração do próprio DWSIM (as do desfazer).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Collections;
using System.Xml.Linq;
using DWSIM.Automation;
using DWSIM.GlobalSettings;
using DWSIM.Interfaces;
using DWSIM.Interfaces.Enums;
using DWSIM.Interfaces.Enums.GraphicObjects;
using DWSIM.SharedClasses;
using Newtonsoft.Json;
using Base = DWSIM.FlowsheetBase.FlowsheetBase;
using Solver = DWSIM.FlowsheetSolver.FlowsheetSolver;

public static class Fora
{
    public class Pedido { public string Objeto; public bool PararNoErro; public string Idioma; }
    public class Estado { public string Nome; public bool Calculado; public int Situacao; public string Erro; public Dictionary<string, string> Extras; }
    public class Resposta
    {
        public bool Resolvido;
        public double Segundos;
        public List<string[]> Erros = new();
        public List<Estado> Estados = new();
        public string Dados;
    }

    /// <summary>Objetos que dependem de outros arquivos do disco da página, que a cópia não tem.</summary>
    static readonly string[] Presos = { "Flowsheet", "FileUO", "ExcelUO", "SpreadsheetUO", "CapeOpenUO", "ExternalUnitOperation" };

    public static bool Pode(IFlowsheet f) =>
        !f.DynamicMode && f.MasterFlowsheet == null && !Settings.InspectorEnabled && Settings.CalculatorActivated
        && f.PropertyPackages.Count > 0 && f.SelectedCompounds.Count > 0
        && !f.SimulationObjects.Values.Any(o => o.DebugMode || Presos.Contains(o.GetType().Name) || o is IExternalUnitOperation);

    // Resultados que o DWSIM mostra mas não grava no arquivo: erro do reciclo, extensão das reações, perfis.
    static readonly Type[] Simples =
    {
        typeof(double), typeof(double?), typeof(double[]), typeof(List<double>), typeof(Dictionary<string, double>),
        typeof(DWSIM.Interfaces.IRecycleConvergenceHistory)
    };

    static IEnumerable<(string Nome, FieldInfo Campo)> Campos(ISimulationObject o)
    {
        for (var c = o.GetType(); c != null && c != typeof(object); c = c.BaseType)
            foreach (var x in c.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                if (!x.IsInitOnly && (Simples.Contains(x.FieldType) || x.FieldType == typeof(ArrayList) && x.Name == "points"))
                    yield return (c.Name + "." + x.Name, x);
    }

    static Dictionary<string, string> Extras(ISimulationObject o)
    {
        var r = new Dictionary<string, string>();
        foreach (var (nome, campo) in Campos(o))
            if (campo.GetValue(o) is { } v) r[nome] = JsonConvert.SerializeObject(v);
        return r;
    }

    static void PorExtras(ISimulationObject o, Dictionary<string, string> extras)
    {
        if (extras == null) return;
        foreach (var (nome, campo) in Campos(o))
        {
            if (!extras.TryGetValue(nome, out var texto)) continue;
            var velho = campo.GetValue(o);
            if (campo.FieldType == typeof(ArrayList))
                campo.SetValue(o, new ArrayList(JsonConvert.DeserializeObject<List<double[]>>(texto)));
            else if (campo.FieldType == typeof(DWSIM.Interfaces.IRecycleConvergenceHistory))
            { if (velho != null) JsonConvert.PopulateObject(texto, velho); }
            else campo.SetValue(o, JsonConvert.DeserializeObject(texto, campo.FieldType));
        }
    }

    static byte[] Bytes(XDocument x)
    {
        using var m = new MemoryStream();
        x.Save(m, SaveOptions.DisableFormatting);
        return m.ToArray();
    }

    public static byte[] Empacotar(Base f)
    {
        // valores que a planilha escreve no fluxograma antes de resolver
        f.UpdateSpreadsheet(null);
        f.WriteSpreadsheetVariables(null);
        return Bytes(f.SaveToXML());
    }

    /// <summary>Na cópia: abre, resolve e devolve os dados dos objetos.</summary>
    public static string Calcular(Automation3 dwsim, byte[] xml, Pedido p, Action<string, string> aviso)
    {
        var caminho = Path.Combine(Path.GetTempPath(), "fora.dwxml");
        File.WriteAllBytes(caminho, xml);
        var f = (Base)dwsim.LoadFlowsheet(caminho, null);
        Settings.SolverBreakOnException = p.PararNoErro;
        Settings.CalculatorBusy = false;
        f.SetMessageListener((texto, tipo) => aviso("mensagem", ((int)tipo) + "|" + texto));

        var feitos = new HashSet<string>();
        DWSIM.FlowsheetSolver.CustomEvent2 ao = i => { feitos.Add(i.Name); aviso("objeto", i.Tag); };
        Solver.CalculatingObject += ao;
        var t = Stopwatch.StartNew();
        List<Exception> erros;
        try
        {
            if (p.Objeto == null)
            {
                foreach (var o in f.SimulationObjects.Values) feitos.Add(o.Name);
                erros = Solver.SolveFlowsheet(f, Settings.SolverMode);
            }
            else
            {
                var o = f.SimulationObjects[p.Objeto];
                f.CalculationQueue ??= new Queue<ICalculationArgs>();
                f.CalculationQueue.Enqueue(new DWSIM.FlowsheetSolver.CalculationArgs
                {
                    Calculated = false, Tag = o.GraphicObject.Tag, Name = o.Name,
                    ObjectType = o.GraphicObject.ObjectType, Sender = "PropertyGrid"
                });
                erros = Solver.SolveFlowsheet(f, Settings.SolverMode, null, true);
            }
        }
        finally { Solver.CalculatingObject -= ao; }

        var r = new Resposta { Resolvido = f.Solved, Segundos = t.Elapsed.TotalSeconds };
        foreach (var e in erros) r.Erros.Add(new[] { e.Message, e.Source ?? "" });
        foreach (var o in f.SimulationObjects.Values.Where(o => feitos.Contains(o.Name)))
            r.Estados.Add(new Estado { Nome = o.Name, Calculado = o.Calculated, Situacao = (int)o.GraphicObject.Status, Erro = o.ErrorMessage, Extras = Extras(o) });
        r.Dados = f.GetSnapshot(SnapshotType.ObjectData).ToString(SaveOptions.DisableFormatting);
        return JsonConvert.SerializeObject(r);
    }

    /// <summary>Na página: põe os resultados nos objetos abertos.</summary>
    public static List<Exception> Aplicar(Base f, string resposta, out double segundos)
    {
        var r = JsonConvert.DeserializeObject<Resposta>(resposta);
        segundos = r.Segundos;
        // a restauração marca tudo como não calculado; quem não entrou nesta conta fica como estava
        var antes = f.SimulationObjects.Values.ToDictionary(o => o.Name, o => new Estado
        { Calculado = o.Calculated, Situacao = (int)o.GraphicObject.Status, Erro = o.ErrorMessage });
        // o DWSIM acrescenta as conversões às que já estão no reator, e com nome repetido desiste e deixa as velhas
        foreach (var reator in f.SimulationObjects.Values.OfType<DWSIM.UnitOperations.Reactors.Reactor>())
        {
            reator.Conversions?.Clear();
            reator.ComponentConversions?.Clear();
        }
        f.RestoreSnapshot(XDocument.Parse(r.Dados), SnapshotType.ObjectData);
        foreach (var e in r.Estados) antes[e.Nome] = e;
        foreach (var o in f.SimulationObjects.Values)
        {
            var e = antes[o.Name];
            PorExtras(o, e.Extras);
            o.Calculated = e.Calculado;
            o.SetDirtyStatus(!e.Calculado);
            o.ErrorMessage = e.Erro ?? "";
            o.GraphicObject.Calculated = e.Calculado;
            o.GraphicObject.Status = (Status)e.Situacao;
        }
        var erros = r.Erros.Select(e => new Exception(e[0]) { Source = e[1] }).ToList();
        f.ErrorMessages ??= new List<Exception>();
        f.ErrorMessages.Clear();
        f.ErrorMessages.AddRange(erros);
        f.ErrorMessage = erros.FirstOrDefault()?.Message ?? "";
        f.Solved = r.Resolvido;
        foreach (var o in f.SimulationObjects.Values)
            foreach (var u in o.AttachedUtilities.Where(u => u.AutoUpdate))
                try { u.Update(); } catch { }
        f.UpdateSpreadsheet(null);
        f.UpdateInformation();
        f.UpdateOpenEditForms();
        f.UpdateInterface();
        return erros;
    }
}
