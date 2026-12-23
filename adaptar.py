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
print("adaptado")
