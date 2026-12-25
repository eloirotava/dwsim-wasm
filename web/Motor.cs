// O cálculo pesado roda numa segunda cópia do motor (motor.js, em outra linha de execução do navegador).
// Aqui estão os dois lados: na página, quem decide e mostra o andamento; na cópia, quem atende.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices.JavaScript;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using DWSIM.Automation;
using DWSIM.GlobalSettings;
using DWSIM.Interfaces;
using Newtonsoft.Json;
using Base = DWSIM.FlowsheetBase.FlowsheetBase;
using Solver = DWSIM.FlowsheetSolver.FlowsheetSolver;

namespace DwsimWasm;

static partial class Motor
{
    // --- na página ---------------------------------------------------------------------------------------------
    [JSImport("motorLigar", "janelas")] static partial void Ligar();
    [JSImport("motorExiste", "janelas")] internal static partial bool Existe();
    [JSImport("motorCalcular", "janelas")]
    [return: JSMarshalAs<JSType.Promise<JSType.String>>]
    internal static partial Task<string> Calcular(byte[] xml, string pedido);
    [JSImport("motorParar", "janelas")] static partial void Parar();

    const int Pequeno = 8;          // até aqui, sem saber o tempo, resolve na própria página
    const double Lento = 0.8;       // segundos; acima disto vai para a cópia
    static readonly ConditionalWeakTable<Base, Medida> Tempos = new();
    class Medida { public double Segundos; public int Objetos; }
    static void Anotar(Base f, double segundos) => Tempos.AddOrUpdate(f, new Medida { Segundos = segundos, Objetos = f.SimulationObjects.Count });
    static readonly Stopwatch Relogio = new();
    static Task<List<Exception>> _atual;
    static Base _de;
    static TextBlock _andamento;
    static int _feitos;

    public static void Comecar()
    {
        Solver.FlowsheetCalculationStarted += (_, _, _) => Relogio.Restart();
        Solver.FlowsheetCalculationFinished += (f, _, _) => { if (f is Base b) Anotar(b, Relogio.Elapsed.TotalSeconds); };
        Base.CalcularFora = Talvez;
        Ligar();
    }

    static Task<List<Exception>> Talvez(Base f, ISimulationObject de)
    {
        if (_atual != null) return _atual;
        if (!Existe() || !Fora.Pode(f)) return null;
        // uma coluna sozinha pode levar um minuto: contar objetos só serve para vasos, válvulas, bombas e correntes
        var rapido = Tempos.TryGetValue(f, out var t) && t.Objetos == f.SimulationObjects.Count ? t.Segundos <= Lento
            : f.SimulationObjects.Count <= Pequeno && f.SimulationObjects.Values.All(o => o.ObjectClass <= DWSIM.Interfaces.Enums.SimulationObjectClass.MixersSplitters);
        if (rapido) return null;
        _atual = Rodar(f, de);
        return _atual;
    }

    static async Task<List<Exception>> Rodar(Base f, ISimulationObject de)
    {
        _de = f; _feitos = 0;
        var dono = ((IClassicDesktopStyleApplicationLifetime)Application.Current.ApplicationLifetime).MainWindow;
        var tempo = Stopwatch.StartNew();
        var janela = Aviso(tempo, f.SimulationObjects.Count, out var relogio);
        _ = janela.ShowDialog(dono);
        try
        {
            await Task.Delay(60);           // deixa a janela aparecer antes de empacotar
            var pedido = JsonConvert.SerializeObject(new Fora.Pedido
            { Objeto = de?.Name, PararNoErro = Settings.SolverBreakOnException, Idioma = Settings.UILanguage });
            string resposta;
            try { resposta = await Calcular(Fora.Empacotar(f), pedido); }
            catch (Exception e) when (e.Message.Contains("motor-parado"))
            {
                f.ShowMessage("Cálculo interrompido. O fluxograma ficou como estava antes.", IFlowsheet.MessageType.Warning);
                return new List<Exception>();
            }
            catch (Exception e)
            {
                Console.Error.WriteLine("cópia do motor: " + e);
                f.ShowMessage("A cópia do motor falhou; calculando na própria página.", IFlowsheet.MessageType.Warning);
                await Task.Delay(100);
                return f.RequestCalculationAndWait();
            }
            var erros = Fora.Aplicar(f, resposta, out var segundos);
            Anotar(f, segundos);
            Console.WriteLine(FormattableString.Invariant($"dwsim-wasm: calculado fora da página em {segundos:F2} s, {tempo.Elapsed.TotalSeconds:F2} s ao todo"));
            return erros;
        }
        finally
        {
            relogio.Stop();
            _andamento = null; _atual = null; _de = null;
            janela.Close();
        }
    }

    static Window Aviso(Stopwatch tempo, int total, out DispatcherTimer relogio)
    {
        var titulo = new TextBlock { Text = "Calculando o fluxograma…", FontWeight = FontWeight.SemiBold };
        var andamento = _andamento = new TextBlock { Text = "Preparando…", TextTrimming = TextTrimming.CharacterEllipsis };
        var segundos = new TextBlock { Opacity = 0.7, VerticalAlignment = VerticalAlignment.Center };
        var parar = new Button { Content = "Parar", MinWidth = 90, HorizontalAlignment = HorizontalAlignment.Right, IsCancel = true };
        parar.Click += (_, _) => { parar.IsEnabled = false; andamento.Text = "Parando…"; Parar(); };
        var pe = new DockPanel();
        DockPanel.SetDock(parar, Avalonia.Controls.Dock.Right);
        pe.Children.Add(parar); pe.Children.Add(segundos);
        relogio = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        relogio.Tick += (_, _) => segundos.Text = $"{tempo.Elapsed.TotalSeconds:F0} s";
        relogio.Start();
        return new Window
        {
            Title = "DWSIM", Width = 400, Height = 142, CanResize = false, SystemDecorations = SystemDecorations.BorderOnly,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel
            {
                Margin = new Thickness(20), Spacing = 12,
                Children = { titulo, andamento, new ProgressBar { IsIndeterminate = true, Height = 8 }, pe }
            }
        };
    }

    [JSExport]
    internal static void AoAvisar(string tipo, string texto)
    {
        if (_de == null) return;
        if (tipo == "objeto") { _feitos++; if (_andamento != null) _andamento.Text = $"{texto}   ({_feitos})"; return; }
        var corte = texto.IndexOf('|');
        _de.ShowMessage(texto[(corte + 1)..], (IFlowsheet.MessageType)int.Parse(texto[..corte]));
    }

    // --- na cópia ----------------------------------------------------------------------------------------------
    [JSImport("avisar", "motor")] static partial void Avisar(string tipo, string texto);
    static Automation3 _dwsim;

    [JSExport]
    internal static void Preparar(string idioma)
    {
        System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
        Textos.Extrair("locales/");
        _dwsim = new Automation3();
    }

    [JSExport]
    internal static string Atender(byte[] xml, string pedido)
    {
        var p = JsonConvert.DeserializeObject<Fora.Pedido>(pedido);
        if (!string.IsNullOrEmpty(p.Idioma)) DWSIM.UI.Shared.Avalonia.Localization.SetCulture(p.Idioma);
        return Fora.Calcular(_dwsim, xml, p, Avisar);
    }
}
