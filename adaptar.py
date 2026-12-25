#!/usr/bin/env python3
"""Adapta o código do dwsim11 para o navegador.  uso: adaptar.py PASTA_DO_DWSIM

O navegador tem uma thread só: esperar por uma tarefa que ainda não rodou falha.
As tarefas que o motor espera passam a rodar na hora, só no navegador.
Cada troca confere quantas vezes aconteceu: se o original mudar, o script para.
"""
import re
import sys
from pathlib import Path

raiz = Path(sys.argv[1])
TH = "Global.DWSIM.SharedClasses.TaskHelper"


def trocar(arquivo, padrao, novo, vezes, regex=False):
    p = raiz / arquivo
    bruto = p.read_bytes()
    bom = bruto.startswith(b"\xef\xbb\xbf")
    texto = bruto.decode("utf-8-sig")
    crlf = "\r\n" in texto
    texto = texto.replace("\r\n", "\n")
    texto, n = re.subn(padrao if regex else re.escape(padrao),
                       novo if regex else (lambda _: novo), texto)
    if n != vezes:
        sys.exit(f"{arquivo}: esperava {vezes} trocas de {padrao!r}, houve {n}")
    if crlf:
        texto = texto.replace("\n", "\r\n")
    p.write_bytes((b"\xef\xbb\xbf" if bom else b"") + texto.encode("utf-8"))


# --- tarefas -----------------------------------------------------------------
(raiz / "engine/DWSIM.SharedClasses/TaskHelper/TaskHelper.vb").write_text("""\
Public Class TaskHelper

    ''' <summary>No navegador a tarefa roda na hora; nas outras plataformas, no pool de threads.</summary>
    Public Shared Function Run(action As Action) As Task
        If Not OperatingSystem.IsBrowser() Then Return Task.Run(action)
        Return Start(New Task(action))
    End Function

    Public Shared Function Run(action As Action, ct As Threading.CancellationToken) As Task
        If Not OperatingSystem.IsBrowser() Then Return Task.Run(action, ct)
        If ct.IsCancellationRequested Then Return Task.FromCanceled(ct)
        Return Start(New Task(action, ct))
    End Function

    ''' <summary>Começa uma tarefa já criada. A exceção, se houver, fica guardada nela.</summary>
    Public Shared Function Start(Of T As Task)(tarefa As T) As T
        If OperatingSystem.IsBrowser() Then
            tarefa.RunSynchronously(TaskScheduler.Default)
        Else
            tarefa.Start(TaskScheduler.Default)
        End If
        Return tarefa
    End Function

End Class
""", encoding="utf-8")

E = "engine/"
FA = E + "DWSIM.Thermodynamics/FlashAlgorithms/"
for f in ("NestedLoops.vb", "NestedLoops_v2.vb"):
    trocar(FA + f, r"(?m)^( +)(t[1-4])\.Start\(\)$", rf"\1{TH}.Start(\2)", 4, True)
trocar(E + "DWSIM.Thermodynamics/PropertyPackages/Base/PropertyPackage.vb",
       "= Task.Run(Sub() lnfug", f"= {TH}.Run(Sub() lnfug", 2)
trocar(E + "DWSIM.SharedClasses.DataRegression/Estimation/ParameterEstimator.vb",
       "= Task.Run(Sub()", f"= {TH}.Run(Sub()", 12)
trocar(E + "DWSIM.SharedClasses.DataRegression/Engine/RegressionEngine.vb",
       "Task.Factory.StartNew(", f"{TH}.Run(", 4)
trocar(E + "DWSIM.UnitOperations/LogicalBlocks/Adjust.vb",
       "Task.Factory.StartNew(", f"{TH}.Run(", 4)
trocar(E + "DWSIM.UnitOperations/LogicalBlocks/Adjust.vb",
       "End Sub).GetAwaiter().GetResult()",
       "End Sub, TaskContinuationOptions.ExecuteSynchronously).GetAwaiter().GetResult()", 4)
for f in ("DWSIM.Automation/Flowsheet2.cs", "DWSIM.Automation.DynamicRunner/Flowsheet.cs"):
    trocar(E + f, "st.Start(TaskScheduler.Default);",
           "global::DWSIM.SharedClasses.TaskHelper.Start(st);", 1)

# --- caminhos: no navegador Assembly.Location é vazio ------------------------
AQUI = 'System.IO.Path.Combine(System.AppContext.BaseDirectory, "DWSIM.dll")'
LOCAL = (r"(?:(?:System\.Reflection\.)?Assembly\.GetExecutingAssembly(?:\(\))?"
         r"|(?:typeof|GetType)\((?:Bootstrap|License|Utility|Reactor_AnaerobicDigester)\)\.Assembly"
         r"|Assembly\.GetAssembly\(New SystemsOfUnits\.SI\(\)\.GetType\(\)\))\.Location")
for f, n in (("DWSIM.FlowsheetBase/FlowsheetBase.vb", 4),
             ("DWSIM.FluentAPI/Bootstrap.cs", 1), ("DWSIM.FluentAPI/License.cs", 1),
             ("DWSIM.Automation/Automation.cs", 9),
             ("DWSIM.SharedClasses/Scripting/IronPythonHost.vb", 1),
             ("DWSIM.UnitOperations/Reactors/AnaerobicDigester.vb", 1),
             ("DWSIM.SharedClasses/Misc/Utilities.vb", 6)):
    trocar(E + f, LOCAL, AQUI, n, True)

# não há pasta de extensões onde procurar DLL
trocar(E + "DWSIM.Automation/Automation.cs",
       "        static Assembly LoadAssembly(object sender, ResolveEventArgs args)\n        {\n",
       "        static Assembly LoadAssembly(object sender, ResolveEventArgs args)\n        {\n"
       "            if (System.OperatingSystem.IsBrowser()) return null;\n", 1)
trocar(E + "DWSIM.FlowsheetBase/FlowsheetBase.vb",
       "        Dim directories = New List(Of String)({\n",
       "        If OperatingSystem.IsBrowser() Then Return Nothing\n\n"
       "        Dim directories = New List(Of String)({\n", 1)

# --- interface ---------------------------------------------------------------
U = "ui/DWSIM.UI.Desktop.Avalonia/"
# vira biblioteca da página; as extensões são DLLs soltas, que aqui não existem
trocar(U + "DWSIM.UI.Desktop.Avalonia.csproj", "<OutputType>WinExe</OutputType>", "<OutputType>Library</OutputType>", 1)
trocar(U + "DWSIM.UI.Desktop.Avalonia.csproj", r'(?s)  <Target Name=.*?</Target>\n', "", 3, True)
for f, n in (("MainWindow.axaml.cs", 2), ("IconHelper.cs", 1)):
    trocar(U + f, LOCAL, AQUI, n, True)
trocar(U + "ExtensionAssemblyResolver.cs", "typeof(ExtensionAssemblyResolver).Assembly.Location", AQUI, 1)
trocar(U + "MainWindow.Welcome.cs", "typeof(DWSIM.SharedClasses.Utility).Assembly.Location", AQUI, 1)
trocar(U + "MainWindow.axaml.cs",
       "    private void InitializeSupport()\n    {\n",
       "    private void InitializeSupport()\n    {\n        if (OperatingSystem.IsBrowser()) return;\n", 1)
# a abertura espera dormindo, o que congelaria a página
trocar(U + "SplashWindow.axaml.cs", "if (remaining > 0)", "if (remaining > 0 && !OperatingSystem.IsBrowser())", 1)
# o WebView (painel do assistente de IA) e a partida de desktop trazem bibliotecas de outros sistemas
trocar(U + "DWSIM.UI.Desktop.Avalonia.csproj",
       r'    <PackageReference Include="(?:Avalonia\.Desktop|WebView\.Avalonia|WebView\.Avalonia\.Desktop)" />\n', "", 3, True)
trocar(U + "DWSIM.UI.Desktop.Avalonia.csproj", "</Project>",
       '  <ItemGroup>\n    <Compile Remove="Program.cs" />\n  </ItemGroup>\n</Project>', 1)
trocar(U + "FlowsheetDockFactory.cs", "host.Child = new global::AvaloniaWebView.WebView { Url = url };",
       "throw new System.NotSupportedException();", 1)
trocar(U + "MainWindow.axaml.cs", "        if (!DWSIM.GlobalSettings.Settings.CheckForUpdates ||",
       "        if (OperatingSystem.IsBrowser() || !DWSIM.GlobalSettings.Settings.CheckForUpdates ||", 1)
# o WebGL, como no Android e no iOS, não aceita imagem BGRA como textura
trocar("ui/DWSIM.UI.Shared.Avalonia/FlowsheetCanvas.cs", "OperatingSystem.IsAndroid() || OperatingSystem.IsIOS()",
       "OperatingSystem.IsAndroid() || OperatingSystem.IsIOS() || OperatingSystem.IsBrowser()", 1)
trocar("ui/DWSIM.UI.Desktop.Editors.Avalonia/UnitOperations/PipeRouteDesigner.cs", r"(PixelFormats|SKColorType)\.Bgra8888",
       r"\1.Rgba8888", 2, True)

# o IronPython lê a codificação do console ao carregar, e o navegador não tem console
trocar(E + "DWSIM.SharedClasses/Scripting/IronPythonHost.vb", "    Public Module IronPythonHost\n", """    Public Module IronPythonHost

        Public Function CreateEngine(Optional opts As IDictionary(Of String, Object) = Nothing) As Microsoft.Scripting.Hosting.ScriptEngine
            If opts Is Nothing Then opts = New Dictionary(Of String, Object)()
            If Not OperatingSystem.IsBrowser() Then Return IronPython.Hosting.Python.CreateEngine(opts)
            Dim runtime = IronPython.Hosting.Python.CreateRuntime(opts)
            runtime.IO.SetInput(New MemoryStream(), System.Text.Encoding.UTF8)
            runtime.IO.SetOutput(Console.OpenStandardOutput(), System.Text.Encoding.UTF8)
            runtime.IO.SetErrorOutput(Console.OpenStandardError(), System.Text.Encoding.UTF8)
            Return IronPython.Hosting.Python.GetEngine(runtime)
        End Function
""", 1)
# e não há biblioteca do Python no disco: a busca por pastas pede "stat", que falha; módulos embutidos e .NET bastam
trocar(E + "DWSIM.SharedClasses/Scripting/IronPythonHost.vb", "            AddStandardLibraryPaths(engine)\n", """            If OperatingSystem.IsBrowser() Then
                engine.SetSearchPaths(New List(Of String)())
                DirectCast(IronPython.Hosting.Python.GetSysModule(engine).GetVariable("path_hooks"), System.Collections.IList).Clear()
            Else
                AddStandardLibraryPaths(engine)
            End If
""", 1)
for f in ("Thermodynamics/PropertyPackages/Base/PropertyPackage.vb", "UnitOperations/Controllers/PythonController.vb",
          "UnitOperations/CAPE-OPEN/CustomUO_CO.vb", "UnitOperations/Reactors/BaseReactor.vb",
          "UnitOperations/Reactors/BioReactor.vb", "UnitOperations/UnitOperations/PythonScriptUO.vb"):
    trocar(E + "DWSIM." + f, "IronPython.Hosting.Python.CreateEngine(", "SharedClasses.Scripting.IronPythonHost.CreateEngine(", 1)

# no navegador a área do desenho só ganha tamanho depois; enquadrar antes joga os objetos para fora da tela
trocar(U + "FlowsheetView.axaml.cs", "            _surface.Center((int)(Canvas.Bounds.Width * GlobalSettings.Settings.DpiScale)",
       """            if (Canvas.Bounds.Width <= 0)
            {
                void Enquadrar(object? s, SizeChangedEventArgs e)
                {
                    if (e.NewSize.Width <= 0) return;
                    Canvas.SizeChanged -= Enquadrar;
                    Dispatcher.UIThread.Post(ZoomFit);
                }
                Canvas.SizeChanged += Enquadrar;
            }
            else _surface.Center((int)(Canvas.Bounds.Width * GlobalSettings.Settings.DpiScale)""", 1)
# código compilado (AOT) não sabe quem o chamou; procura o recurso a partir da classe do objeto
trocar(E + "DWSIM.SharedClasses/BaseClass/SimulationObjectBaseClasses.vb", "            Dim assembly1 = Assembly.GetCallingAssembly()\n",
       """            Dim tipo = Me.GetType()
            Dim assembly1 = tipo.Assembly
            While tipo IsNot Nothing
                If tipo.Assembly.GetManifestResourceNames().Contains(resourcename) Then
                    assembly1 = tipo.Assembly
                    Exit While
                End If
                tipo = tipo.BaseType
            End While
""", 1)

# o integrador dinâmico é um laço só; no navegador ele devolve a vez à página entre os passos, para a tela
# andar, o Parar funcionar e o tempo real não travar
R = E + "DWSIM.Automation.DynamicRunner/IntegratorRunner.cs"
trocar(R, "return RunCore(options);", "return RunCore(options, false).GetAwaiter().GetResult();", 1)
trocar(R, "private IntegratorRunResult RunCore(IntegratorRunOptions options)",
       "private async Task<IntegratorRunResult> RunCore(IntegratorRunOptions options, bool ceder)", 1)
trocar(R, "            return Task.Run(() => Run(options), CancellationToken.None);\n        }\n",
       """            if (OperatingSystem.IsBrowser()) return RunCedendo(options);
            return Task.Run(() => Run(options), CancellationToken.None);
        }

        private async Task<IntegratorRunResult> RunCedendo(IntegratorRunOptions options)
        {
            if (options == null) throw new ArgumentNullException(nameof(options));
            if (!Gate.Wait(0)) throw new IntegratorBusyException();
            Interlocked.Increment(ref _running);
            try { return await RunCore(options, true); }
            finally
            {
                Interlocked.Decrement(ref _running);
                Gate.Release();
            }
        }
""", 1)
trocar(R, "                while (i <= final)\n                {\n",
       """                var vez = Stopwatch.StartNew();
                while (i <= final)
                {
                    if (ceder && vez.ElapsedMilliseconds > 40) { await Task.Delay(1); vez.Restart(); }
""", 1)
for t, c in (("waittime", "options.RealTime"), ("synctime", "options.ClockSync")):
    trocar(R, f"if ({t} > 0 && {c}) Pace({t}, options.CancellationToken);",
           f"if ({t} > 0 && {c}) {{ if (ceder) await Task.Delay((int){t}); else Pace({t}, options.CancellationToken); }}", 1)

# gravar o estado procurava cada propriedade por nome dezenas de vezes: 90% do tempo da simulação dinâmica.
# as buscas passam a ficar guardadas, e o valor é lido uma vez; o XML gravado é o mesmo
X = E + "DWSIM.XMLSerializer/XMLSerializer.vb"
for membro, plural in (("Property", "Properties"), ("Field", "Fields")):
    trocar(X, rf"Dim properties = obj\.GetType\(\)\.Get{plural}\(\)\.Where\(Function\(p\) p\.Name = prop\.Name\)\n( *)Dim attributes As Object\(\) = properties\(0\)\.GetCustomAttributes\(True\)",
           r"Dim attributes As Object() = Memoria.De(obj.GetType).Atributos(prop.Name, Function() obj.GetType().Get" + plural + r"().Where(Function(p) p.Name = prop.Name)(0))", 2, True)
trocar(X, "obj.GetType.GetProperties()", "Memoria.De(obj.GetType).Propriedades", 2)
trocar(X, "obj.GetType.GetFields()", "Memoria.De(obj.GetType).Campos", 2)
p = raiz / X
t = p.read_text(encoding="utf-8-sig").replace("\r\n", "\n")
corte = t.index("Shared Function Serialize(")
lendo, gravando = t[:corte], t[corte:]
for busca, valor in (("obj.GetType.GetProperty(prop.Name).GetValue(obj, Nothing)", "valor"), ("obj.GetType.GetField(prop.Name).GetValue(obj)", "valor")):
    assert gravando.count(busca) > 20, busca
    gravando = gravando.replace(busca, valor)
for antes, linha in (("                        If prop.CanRead Then\n", "                            Dim valor As Object = Memoria.De(obj.GetType).Propriedade(prop.Name).GetValue(obj, Nothing)\n"),
                     ("                    If Not skip Then\n                        If TypeOf valor Is", None)):
    assert gravando.count(antes) == 1, antes
    gravando = gravando.replace(antes, antes + linha if linha else
        "                    If Not skip Then\n                        Dim valor As Object = Memoria.De(obj.GetType).Campo(prop.Name).GetValue(obj)\n                        If TypeOf valor Is")
t = (lendo + gravando).replace("obj.GetType.GetProperty(prop.Name)", "Memoria.De(obj.GetType).Propriedade(prop.Name)") \
    .replace("obj.GetType.GetField(prop.Name)", "Memoria.De(obj.GetType).Campo(prop.Name)")
t += """
' o que a reflexão devolve sobre cada tipo, guardado na primeira consulta
Public Class Memoria
    Private Shared ReadOnly tipos As New Concurrent.ConcurrentDictionary(Of Type, Memoria)
    Private ReadOnly tipo As Type
    Private ReadOnly porNome As New Concurrent.ConcurrentDictionary(Of String, PropertyInfo)
    Private ReadOnly camposPorNome As New Concurrent.ConcurrentDictionary(Of String, FieldInfo)
    Private ReadOnly atributosPorNome As New Concurrent.ConcurrentDictionary(Of String, Object())
    Private todas As PropertyInfo()
    Private todos As FieldInfo()

    Private Sub New(t As Type)
        tipo = t
    End Sub

    Public Shared Function De(t As Type) As Memoria
        Dim m As Memoria = Nothing
        If Not tipos.TryGetValue(t, m) Then m = tipos.GetOrAdd(t, New Memoria(t))
        Return m
    End Function

    Public ReadOnly Property Propriedades As PropertyInfo()
        Get
            If todas Is Nothing Then todas = tipo.GetProperties()
            Return todas
        End Get
    End Property

    Public ReadOnly Property Campos As FieldInfo()
        Get
            If todos Is Nothing Then todos = tipo.GetFields()
            Return todos
        End Get
    End Property

    Public Function Propriedade(nome As String) As PropertyInfo
        Dim p As PropertyInfo = Nothing
        If Not porNome.TryGetValue(nome, p) Then
            p = tipo.GetProperty(nome)
            porNome(nome) = p
        End If
        Return p
    End Function

    Public Function Campo(nome As String) As FieldInfo
        Dim c As FieldInfo = Nothing
        If Not camposPorNome.TryGetValue(nome, c) Then
            c = tipo.GetField(nome)
            camposPorNome(nome) = c
        End If
        Return c
    End Function

    Public Function Atributos(nome As String, membro As Func(Of MemberInfo)) As Object()
        Dim a As Object() = Nothing
        If Not atributosPorNome.TryGetValue(nome, a) Then
            a = membro().GetCustomAttributes(True)
            atributosPorNome(nome) = a
        End If
        Return a
    End Function
End Class
"""
p.write_text(t, encoding="utf-8-sig")
B = E + "DWSIM.Thermodynamics/BaseClasses/ThermodynamicsBase.vb"
trocar(B, "Dim props As PropertyInfo() = Me.GetType.GetProperties()\n                For Each fi As PropertyInfo In props\n                    If TypeOf Me",
       "Dim props As PropertyInfo() = XMLSerializer.Memoria.De(Me.GetType).Propriedades\n                For Each fi As PropertyInfo In props\n                    If TypeOf Me", 1)
trocar(B, "Me.GetType.GetProperty(fi.Name).GetValue(Me, Nothing)", "XMLSerializer.Memoria.De(Me.GetType).Propriedade(fi.Name).GetValue(Me, Nothing)", 3)

# planilha: digitar numa célula selecionada começa a edição, como em qualquer planilha (o original só aceita F2 e duplo clique)
trocar("external/ReoGrid/ReoGrid/Avalonia/AvaloniaControl.cs", "            base.OnTextInput(e);\n        }\n",
       """            base.OnTextInput(e);
            if (e.Handled || this.currentWorksheet.IsEditing || string.IsNullOrEmpty(e.Text) || char.IsControl(e.Text[0])) return;
            this.currentWorksheet.StartEdit();
            if (!this.currentWorksheet.IsEditing) return;
            this.editTextbox.Text = e.Text;
            this.editTextbox.CaretIndex = this.editTextbox.Text.Length;
            e.Handled = true;
        }
""", 1)
# tela de alta densidade: no navegador a escala só é conhecida depois que a janela existe
trocar("ui/DWSIM.UI.Desktop.Avalonia/MainWindow.axaml.cs", "        InitializeComponent();\n        IconHelper.ApplyWindowIcon(this);\n",
       """        InitializeComponent();
        void Escala() => GlobalSettings.Settings.DpiScale = RenderScaling;
        Escala();
        Opened += (_, _) => Escala();
        ScalingChanged += (_, _) => Escala();
        IconHelper.ApplyWindowIcon(this);
""", 1)
trocar("ui/DWSIM.UI.Desktop.Avalonia/FlowsheetView.axaml.cs", "Canvas.Bounds.Width * GlobalSettings.Settings.DpiScale", "Canvas.Bounds.Width * Canvas.DpiScale", 3)
trocar("ui/DWSIM.UI.Desktop.Avalonia/FlowsheetView.axaml.cs", "Canvas.Bounds.Height * GlobalSettings.Settings.DpiScale", "Canvas.Bounds.Height * Canvas.DpiScale", 3)

# --- calcular fora da página, guardar o trabalho (web/) ---------------------
FB = E + "DWSIM.FlowsheetBase/FlowsheetBase.vb"
trocar(FB, "    Public Sub RequestCalculation(Optional sender As", """    Public Shared CalcularFora As Func(Of FlowsheetBase, ISimulationObject, Task(Of List(Of Exception)))

    Public Sub RequestCalculation(Optional sender As""", 1)
trocar(FB, """        If Not sender Is Nothing Then

            'Call function to calculate flowsheet""", """        If Not sender Is Nothing Then

            If CalcularFora IsNot Nothing AndAlso CalcularFora(Me, sender) IsNot Nothing Then Return

            'Call function to calculate flowsheet""", 1)
trocar(FB, """        If Not Wait Then
            Task.Factory""", """        If Not Wait Then
            If CalcularFora IsNot Nothing AndAlso CalcularFora(Me, Nothing) IsNot Nothing Then Return
            Task.Factory""", 1)
(raiz / U / "Navegador.cs").write_text("""\
using System;
using System.Collections.Generic;

namespace DWSIM.UI.Desktop.Avalonia;

/// <summary>O que a página precisa saber da interface, e o contrário. Fora do navegador fica tudo vazio.</summary>
public static class Navegador
{
    /// <summary>Fluxogramas abertos em abas.</summary>
    public static readonly List<FlowsheetView> Abertos = new();
    /// <summary>Se o fluxograma mudou desde a última vez que foi salvo ou copiado.</summary>
    public static Func<DWSIM.FlowsheetBase.FlowsheetBase, bool>? Mudou;
    /// <summary>Chamado depois que uma cópia de segurança foi gravada.</summary>
    public static Action<DWSIM.FlowsheetBase.FlowsheetBase>? Copiado;
    /// <summary>Tira a cópia da pasta de segurança e devolve o caminho com que ela deve ser aberta.</summary>
    public static Func<string, string>? Recuperado;
}
""", encoding="utf-8")
FV = U + "FlowsheetView.axaml.cs"
trocar(FV, """                errors = await Task.Run(() => _flowsheet.RequestCalculationAndWait());
            else
                errors = await Task.Run(() => _flowsheet.RequestCalculationAndWait());""",
       """                errors = await Task.Run(() => _flowsheet.RequestCalculationAndWait());
            else
                errors = await (DWSIM.FlowsheetBase.FlowsheetBase.CalcularFora?.Invoke(_flowsheet, null)
                                ?? Task.Run(() => _flowsheet.RequestCalculationAndWait()));""", 1)
trocar(FV, """Running calculation order. This may take a while for large flowsheets."));
        dlg.Show(HostWindow);""", """Running calculation order. This may take a while for large flowsheets."));
        if (!OperatingSystem.IsBrowser()) dlg.Show(HostWindow);""", 1)
trocar(FV, """        var interval = DWSIM.GlobalSettings.Settings.BackupInterval;
        if (interval <= 0) interval = 5;
""", """        var interval = DWSIM.GlobalSettings.Settings.BackupInterval;
        if (interval <= 0) interval = 5;
        Navegador.Abertos.Add(this);
        if (OperatingSystem.IsBrowser()) interval = 1;
""", 1)
trocar(FV, "        _backupTimer?.Stop();\n", "        Navegador.Abertos.Remove(this);\n        _backupTimer?.Stop();\n", 1)
trocar(FV, """    private void SaveBackupCopy()
    {
        if (_flowsheet == null) return;
""", """    public DWSIM.FlowsheetBase.FlowsheetBase? Fluxograma => _flowsheet;

    public void SaveBackupCopy()
    {
        if (_flowsheet == null) return;
        if (Navegador.Mudou != null && !Navegador.Mudou(_flowsheet)) return;
""", 1)
trocar(FV, """            System.Diagnostics.Debug.WriteLine($"[Backup] Saved {path}");""",
       """            Navegador.Copiado?.Invoke(_flowsheet);""", 1)
trocar(U + "BackupRecoveryWindow.cs", "try { _onRecover(path); } catch { }",
       "try { _onRecover(Navegador.Recuperado?.Invoke(path) ?? path); } catch { }", 1)
# entre um ponto e outro da análise de sensibilidade a página respira: a tabela cresce e o Abortar responde
trocar(U + "SensitivityAnalysisWindow.axaml.cs", """                if (_abort) break;

                double siValue""", """                if (OperatingSystem.IsBrowser()) await Task.Delay(15);
                if (_abort) break;

                double siValue""", 1)
# o otimizador resolve o fluxograma dezenas de vezes sem devolver a página: avisa antes
trocar(U + "OptimizerWindow.axaml.cs", """        TbProgress.Text = "Running...";
""", """        TbProgress.Text = "Running...";
        if (OperatingSystem.IsBrowser())
        {
            TbProgress.Text = "Otimizando: a página fica parada até terminar.";
            await Task.Delay(150);
        }
""", 1)
# --- números com ponto ou vírgula ------------------------------------------------------------------------
# em português, "1.5" virava 15 (o ponto como separador de milhar), sem aviso; em outros campos era "1,5" que virava 15
(raiz / "ui/DWSIM.UI.Shared.Avalonia/Numero.cs").write_text("""\
using System.Globalization;

namespace DWSIM.UI.Shared.Avalonia;

/// <summary>Lê um número digitado com ponto ou com vírgula, qualquer que seja o idioma.</summary>
public static class Numero
{
    public static bool Ler(string? texto, out double valor)
    {
        valor = 0;
        if (string.IsNullOrWhiteSpace(texto)) return false;
        var t = texto.Trim();
        int ponto = t.LastIndexOf('.'), virgula = t.LastIndexOf(',');
        if (ponto >= 0 && virgula >= 0) t = ponto > virgula ? t.Replace(",", "") : t.Replace(".", "");   // o último é o decimal
        else if (t.IndexOf('.') != ponto) t = t.Replace(".", "");                                        // repetido só pode ser milhar
        else if (t.IndexOf(',') != virgula) t = t.Replace(",", "");
        return double.TryParse(t.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out valor);
    }
}
""", encoding="utf-8")
LER = "global::DWSIM.UI.Shared.Avalonia.Numero.Ler"
ED = "ui/DWSIM.UI.Desktop.Editors.Avalonia/"
trocar(U + "TrueCriticalPointWindow.axaml.cs", """        return double.TryParse(text, System.Globalization.NumberStyles.Any,
                   System.Globalization.CultureInfo.CurrentCulture, out value)
            || double.TryParse(text, System.Globalization.NumberStyles.Any,
                   System.Globalization.CultureInfo.InvariantCulture, out value);""",
       f"        return {LER}(text, out value);", 1)
trocar(U + "CompoundFractionList.cs", """if (!double.TryParse(text, NumberStyles.Any, CultureInfo.CurrentCulture, out var pct) &&
                    !double.TryParse(text, NumberStyles.Any, CultureInfo.InvariantCulture, out pct))""",
       f"if (!{LER}(text, out var pct))", 1)
trocar("ui/DWSIM.UI.Shared.Avalonia/AvaloniaEditorExtensions.cs", "double.TryParse(tb.Text, NumberStyles.Any, CultureInfo.InvariantCulture, out var",
       f"{LER}(tb.Text, out var", 2)
trocar(ED + "AvaloniaTabBuilders.cs", """double.TryParse(tb.Text, System.Globalization.NumberStyles.Any,
                                System.Globalization.CultureInfo.InvariantCulture, out var nv)""", f"{LER}(tb.Text, out var nv)", 1)
trocar(ED + "UnitOperations/AttachedUtilitiesEditor.cs", """double.TryParse(text, NumberStyles.Any, CultureInfo.CurrentCulture, out var d) ||
                    double.TryParse(text, NumberStyles.Any, CultureInfo.InvariantCulture, out d))""", f"{LER}(text, out var d))", 1)
trocar(ED + "UnitOperations/GeneralAvalonia.cs", "double.TryParse(tb.Text, NumberStyles.Any, CultureInfo.CurrentCulture, out var v)",
       f"{LER}(tb.Text, out var v)", 1)
# o menu mostra Ctrl+S, mas o atalho não estava ligado a nada
trocar(FV, """            else if (e.Key == Key.N && e.KeyModifiers.HasFlag(KeyModifiers.Control))
            {""", """            else if (e.Key == Key.S && command)
            {
                e.Handled = true;
                MenuSave.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            }
            else if (e.Key == Key.N && e.KeyModifiers.HasFlag(KeyModifiers.Control))
            {""", 1)
print("adaptado")
