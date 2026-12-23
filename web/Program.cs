// Parte a interface original do DWSIM dentro da página.
using System;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices.JavaScript;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Browser;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Avalonia.Platform;
using DwsimWasm;

AppDomain.CurrentDomain.UnhandledException += (_, e) => Console.Error.WriteLine("não tratada: " + e.ExceptionObject);
TaskScheduler.UnobservedTaskException += (_, e) => Console.Error.WriteLine("tarefa: " + e.Exception);
System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);

var eu = Assembly.GetExecutingAssembly();
foreach (var nome in eu.GetManifestResourceNames().Where(n => n.StartsWith("locales/") || n.StartsWith("samples/")))
{
    var destino = System.IO.Path.Combine(AppContext.BaseDirectory, nome);
    System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(destino));
    using var de = eu.GetManifestResourceStream(nome);
    using var para = System.IO.File.Create(destino);
    de.CopyTo(para);
}

await JSHost.ImportAsync("janelas", "../janelas.js");

var fontes = "avares://DWSIM.UI.Desktop.Avalonia/Assets/Fonts";
var construtor = AppBuilder.Configure<DWSIM.UI.Desktop.Avalonia.App>()
    .WithInterFont()
    .With(new FontManagerOptions
    {
        DefaultFamilyName = "fonts:Inter#Inter",
        FontFallbacks = new[]
        {
            new FontFallback { FontFamily = new FontFamily(fontes + "#Noto Sans Symbols2") },
            new FontFallback { FontFamily = new FontFamily(fontes + "#Noto Emoji") },
        }
    });

// carrega o avalonia.js e registra a plataforma do navegador, sem criar a tela única
var opcoes = new BrowserPlatformOptions();
var preparar = typeof(BrowserAppBuilder).GetMethod("PreSetupBrowser", BindingFlags.NonPublic | BindingFlags.Static);
construtor = await (Task<AppBuilder>)preparar.Invoke(null, new object[] { construtor, opcoes });
construtor.AfterPlatformServicesSetup(_ => Janelas.Registrar(opcoes));

construtor.SetupWithClassicDesktopLifetime(args);
var vida = (IClassicDesktopStyleApplicationLifetime)Application.Current.ApplicationLifetime;
vida.MainWindow.Show();
Janelas.Pronto();
Arquivos.Comecar();
Console.WriteLine($"dwsim-wasm: janela principal aberta, idioma {DWSIM.GlobalSettings.Settings.UILanguage}, catálogos: {string.Join(" ", DWSIM.Localization.L10n.AvailableLanguages())}");
