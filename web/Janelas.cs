// As janelas do Avalonia no navegador: cada Window ganha um <div> próprio na página.
// Desenho, teclado, mouse e área de transferência continuam com o Avalonia.Browser;
// aqui só entra o que ele não tem: posição, título, pilha, modalidade e fechamento.
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices.JavaScript;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Browser;
using Avalonia.Controls;
using Avalonia.Controls.Platform;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Rendering.Composition;
using Avalonia.Threading;

namespace DwsimWasm;

static partial class Js
{
    [JSImport("criar", "janelas")] internal static partial JSObject Criar(int id, bool principal);
    [JSImport("mostrar", "janelas")] internal static partial void Mostrar(int id, int dono);
    [JSImport("esconder", "janelas")] internal static partial void Esconder(int id);
    [JSImport("remover", "janelas")] internal static partial void Remover(int id);
    [JSImport("ativar", "janelas")] internal static partial void Ativar(int id);
    [JSImport("habilitar", "janelas")] internal static partial void Habilitar(int id, bool sim);
    [JSImport("titulo", "janelas")] internal static partial void Titulo(int id, string texto);
    [JSImport("moldura", "janelas")] internal static partial void Moldura(int id, bool sim);
    [JSImport("redimensionavel", "janelas")] internal static partial void Redimensionavel(int id, bool sim);
    [JSImport("tamanho", "janelas")] internal static partial void Tamanho(int id, double l, double a);
    [JSImport("limites", "janelas")] internal static partial void Limites(int id, double l, double a);
    [JSImport("mover", "janelas")] internal static partial void Mover(int id, double x, double y);
    [JSImport("maximizar", "janelas")] internal static partial void Maximizar(int id, bool sim);
    [JSImport("arrastar", "janelas")] internal static partial void Arrastar(int id);
    [JSImport("tela", "janelas")] internal static partial double[] Tela();
    [JSImport("baixar", "janelas")] internal static partial void Baixar(string nome, byte[] dados);
    [JSImport("escolherAbrir", "janelas")]
    [return: JSMarshalAs<JSType.Promise<JSType.String>>]
    internal static partial Task<string> EscolherAbrir(bool varios);
    [JSImport("escolherSalvar", "janelas")]
    [return: JSMarshalAs<JSType.Promise<JSType.String>>]
    internal static partial Task<string> EscolherSalvar(string nome);
    [JSImport("pronto", "janelas")] internal static partial void Pronto();

    [JSExport] internal static void AoFechar(int id) => Janela.Achar(id)?.PedirFechamento();
    [JSExport] internal static void AoAtivar(int id) => Janela.Achar(id)?.Ativada();
    [JSExport] internal static void AoMover(int id, double x, double y) => Janela.Achar(id)?.Movida(x, y);
    [JSExport] internal static void AoMaximizar(int id, bool sim) => Janela.Achar(id)?.Maximizada(sim);
    /// <summary>Guarda um arquivo vindo da página e devolve o caminho dele no disco virtual.</summary>
    [JSExport] internal static string Receber(string nome, byte[] dados) => Arquivos.Receber(nome, dados);
    [JSExport] internal static void AoTocarBloqueada(int id) => Janela.Achar(id)?.GotInputWhenDisabled?.Invoke();
}

sealed class Janelas : IWindowingPlatform
{
    static BrowserPlatformOptions _opcoes;

    public static void Registrar(BrowserPlatformOptions opcoes)
    {
        _opcoes = opcoes;
        AvaloniaLocator.CurrentMutable
            .Bind<IWindowingPlatform>().ToConstant(new Janelas())
            .Bind<IScreenImpl>().ToConstant(new Tela());
    }

    public static void Pronto() => Js.Pronto();

    public IWindowImpl CreateWindow()
    {
        var j = new Janela();
        // o navegador limita os contextos WebGL; só a janela principal usa um
        _opcoes.RenderingMode = new[] { BrowserRenderingMode.Software2D };
        return j;
    }

    public IWindowImpl CreateEmbeddableWindow() => throw new NotSupportedException();
    public ITopLevelImpl CreateEmbeddableTopLevel() => throw new NotSupportedException();
    public ITrayIconImpl CreateTrayIcon() => null;
}

/// <summary>A tela é a área da página, não o monitor.</summary>
sealed class Tela : IScreenImpl
{
    static Screen Atual()
    {
        var t = Js.Tela();
        var r = new PixelRect(0, 0, (int)(t[0] * t[2]), (int)(t[1] * t[2]));
        return new Screen(t[2], r, r, true);
    }

    public int ScreenCount => 1;
    public IReadOnlyList<Screen> AllScreens => new[] { Atual() };
    public Action Changed { get; set; }
    public Screen ScreenFromWindow(IWindowBaseImpl window) => Atual();
    public Screen ScreenFromTopLevel(ITopLevelImpl topLevel) => Atual();
    public Screen ScreenFromPoint(PixelPoint point) => Atual();
    public Screen ScreenFromRect(PixelRect rect) => Atual();
    public Task<bool> RequestScreenDetails() => Task.FromResult(true);
}

sealed class Janela : IWindowImpl
{
    static readonly Dictionary<int, Janela> Abertas = new();
    static readonly List<int> Pilha = new();
    static int _ultimo;
    static Janela _ativa;

    readonly int _id = ++_ultimo;
    readonly bool _principal;
    readonly ITopLevelImpl _dentro;
    readonly Arquivos _arquivos;
    Janela _dona;
    Size _tamanho = new(640, 480);
    WindowState _estado;
    bool _visivel, _fechada;

    public static Janela Achar(int id) => Abertas.GetValueOrDefault(id);

    public Janela()
    {
        _principal = _id == 1;
        _estado = _principal ? WindowState.Maximized : WindowState.Normal;
        var div = Js.Criar(_id, _principal);
        _dentro = CriarDentro(div);
        _arquivos = new Arquivos((IStorageProvider)_dentro.TryGetFeature(typeof(IStorageProvider)));
        if (_principal) _tamanho = _dentro.ClientSize;
        _dentro.Resized = (t, motivo) =>
        {
            if (_fechada || t.Width < 2 || t.Height < 2) return;
            _tamanho = t;
            Resized?.Invoke(t, motivo);
        };
        Abertas[_id] = this;
    }

    static ITopLevelImpl CriarDentro(JSObject div)
    {
        const BindingFlags tudo = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
        var a = typeof(AvaloniaView).Assembly;
        var partes = (JSObject)a.GetType("Avalonia.Browser.Interop.DomHelper", true)
            .GetMethod("CreateAvaloniaHost", tudo).Invoke(null, new object[] { div });
        return (ITopLevelImpl)Activator.CreateInstance(
            a.GetType("Avalonia.Browser.BrowserTopLevelImpl", true), tudo, null,
            new object[] { div, partes.GetPropertyAsJSObject("nativeHost"), partes.GetPropertyAsJSObject("inputElement") }, null);
    }

    // --- vindo da página ---
    public void PedirFechamento()
    {
        if (Closing?.Invoke(WindowCloseReason.WindowClosing) != true) Dispose();
    }

    public void Ativada()
    {
        if (_ativa == this || _fechada) return;
        var antes = _ativa;
        _ativa = this;
        Pilha.Remove(_id);
        Pilha.Add(_id);
        antes?.Deactivated?.Invoke();
        Activated?.Invoke();
    }

    public void Movida(double x, double y)
    {
        Position = new PixelPoint((int)(x * RenderScaling), (int)(y * RenderScaling));
        PositionChanged?.Invoke(Position);
    }

    public void Maximizada(bool sim)
    {
        _estado = sim ? WindowState.Maximized : WindowState.Normal;
        WindowStateChanged?.Invoke(_estado);
    }

    // --- IWindowBaseImpl ---
    public void Show(bool activate, bool isDialog)
    {
        _visivel = true;
        Js.Mostrar(_id, _dona?._id ?? 0);
        if (activate) Dispatcher.UIThread.Post(Activate, DispatcherPriority.Input);
    }

    public void Hide()
    {
        _visivel = false;
        Js.Esconder(_id);
        SairDeCena();
    }

    void SairDeCena()
    {
        Pilha.Remove(_id);
        if (_ativa != this) return;
        _ativa = null;
        Deactivated?.Invoke();
        if (Pilha.Count > 0) Achar(Pilha[^1])?.Activate();
    }

    public void Activate()
    {
        if (_fechada || !_visivel) return;
        Js.Ativar(_id);
        Ativada();
    }

    public PixelPoint Position { get; private set; }
    public Action<PixelPoint> PositionChanged { get; set; }
    public Action Deactivated { get; set; }
    public Action Activated { get; set; }
    public Size MaxAutoSizeHint { get { var t = Js.Tela(); return new Size(t[0] - 24, t[1] - 48); } }
    public Size? FrameSize => null;
    public void SetTopmost(bool value) { }

    // --- IWindowImpl ---
    public WindowState WindowState
    {
        get => _estado;
        set
        {
            if (_principal || value == _estado || value == WindowState.Minimized) return;
            _estado = value;
            Js.Maximizar(_id, value != WindowState.Normal);
        }
    }
    public Action<WindowState> WindowStateChanged { get; set; }
    public void SetTitle(string title) => Js.Titulo(_id, title ?? "");
    public void SetParent(IWindowImpl parent) => _dona = parent as Janela;
    public void SetEnabled(bool enable) => Js.Habilitar(_id, enable);
    public Action GotInputWhenDisabled { get; set; }
    public void SetSystemDecorations(SystemDecorations enabled) => Js.Moldura(_id, enabled == SystemDecorations.Full);
    public void SetIcon(IWindowIconImpl icon) { }
    public void ShowTaskbarIcon(bool value) { }
    public void CanResize(bool value) => Js.Redimensionavel(_id, value);
    public void SetCanMinimize(bool value) { }
    public void SetCanMaximize(bool value) { }
    public Func<WindowCloseReason, bool> Closing { get; set; }
    public bool IsClientAreaExtendedToDecorations => false;
    public Action<bool> ExtendClientAreaToDecorationsChanged { get; set; }
    public bool NeedsManagedDecorations => false;
    public Thickness ExtendedMargins => default;
    public Thickness OffScreenMargin => default;
    public void BeginMoveDrag(PointerPressedEventArgs e) => Js.Arrastar(_id);
    public void BeginResizeDrag(WindowEdge edge, PointerPressedEventArgs e) { }

    public void Resize(Size clientSize, WindowResizeReason reason = WindowResizeReason.Application)
    {
        if (_principal || _estado != WindowState.Normal || _fechada) return;
        if (clientSize.Width < 1 || clientSize.Height < 1 || clientSize == _tamanho) return;
        _tamanho = clientSize;
        Js.Tamanho(_id, clientSize.Width, clientSize.Height);
        Resized?.Invoke(clientSize, reason);
    }

    public void Move(PixelPoint point)
    {
        if (_principal || _fechada) return;
        Position = point;
        Js.Mover(_id, point.X / RenderScaling, point.Y / RenderScaling);
        PositionChanged?.Invoke(point);
    }

    public void SetMinMaxSize(Size minSize, Size maxSize) => Js.Limites(_id, minSize.Width, minSize.Height);
    public void SetExtendClientAreaToDecorationsHint(bool extendIntoClientAreaHint) { }
    public void SetExtendClientAreaChromeHints(ExtendClientAreaChromeHints hints) { }
    public void SetExtendClientAreaTitleBarHeightHint(double titleBarHeight) { }

    public void GetWindowsZOrder(Span<Window> windows, Span<long> zOrder)
    {
        for (var i = 0; i < windows.Length; i++)
            zOrder[i] = windows[i].PlatformImpl is Janela j ? Pilha.IndexOf(j._id) : -1;
    }

    // --- ITopLevelImpl: quase tudo é do Avalonia.Browser ---
    public double DesktopScaling => 1;
    public IPlatformHandle Handle => _dentro.Handle;
    public Size ClientSize => _tamanho;
    public double RenderScaling => _dentro.RenderScaling;
    public IEnumerable<object> Surfaces => _dentro.Surfaces;
    public Action<RawInputEventArgs> Input { get => _dentro.Input; set => _dentro.Input = value; }
    public Action<Rect> Paint { get => _dentro.Paint; set => _dentro.Paint = value; }
    public Action<Size, WindowResizeReason> Resized { get; set; }
    public Action<double> ScalingChanged { get => _dentro.ScalingChanged; set => _dentro.ScalingChanged = value; }
    public Action<WindowTransparencyLevel> TransparencyLevelChanged { get; set; }
    public Compositor Compositor => _dentro.Compositor;
    public void SetInputRoot(IInputRoot inputRoot) => _dentro.SetInputRoot(inputRoot);
    public Point PointToClient(PixelPoint point) =>
        new((point.X - Position.X) / RenderScaling, (point.Y - Position.Y) / RenderScaling);
    public PixelPoint PointToScreen(Point point) =>
        new(Position.X + (int)(point.X * RenderScaling), Position.Y + (int)(point.Y * RenderScaling));
    public void SetCursor(ICursorImpl cursor) => _dentro.SetCursor(cursor);
    public Action Closed { get; set; }
    public Action LostFocus { get; set; }
    public IPopupImpl CreatePopup() => null;
    public void SetTransparencyLevelHint(IReadOnlyList<WindowTransparencyLevel> transparencyLevels) { }
    public WindowTransparencyLevel TransparencyLevel => WindowTransparencyLevel.None;
    public AcrylicPlatformCompensationLevels AcrylicCompensationLevels => _dentro.AcrylicCompensationLevels;
    public void SetFrameThemeVariant(PlatformThemeVariant themeVariant) { }

    public object TryGetFeature(Type featureType) =>
        featureType == typeof(IStorageProvider) ? _arquivos
        : featureType == typeof(IScreenImpl) ? AvaloniaLocator.Current.GetService(typeof(IScreenImpl))
        : _dentro.TryGetFeature(featureType);

    public void Dispose()
    {
        if (_fechada) return;
        _fechada = true;
        _visivel = false;
        Closed?.Invoke();
        Abertas.Remove(_id);
        SairDeCena();
        _dentro.Dispose();
        Js.Remover(_id);
    }
}
