// Abrir e salvar: o DWSIM trabalha com caminhos no disco. Aqui o disco é o virtual da página.
// O arquivo escolhido é copiado para lá; o que o DWSIM grava é entregue como download.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Avalonia.Platform.Storage;
using Avalonia.Threading;

namespace DwsimWasm;

sealed class Arquivos : IStorageProvider
{
    public const string Pasta = "/arquivos";
    static readonly Dictionary<string, (DateTime Hora, long Tamanho, bool Mudou)> Vigiados = new();
    static DispatcherTimer _relogio;

    readonly IStorageProvider _navegador;
    public Arquivos(IStorageProvider navegador) => _navegador = navegador;

    static IStorageFile NoDisco(string caminho) => (IStorageFile)Activator.CreateInstance(
        typeof(IStorageProvider).Assembly.GetType("Avalonia.Platform.Storage.FileIO.BclStorageFile", true),
        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance, null,
        new object[] { new FileInfo(caminho) }, null);

    public static string Receber(string nome, byte[] dados)
    {
        Directory.CreateDirectory(Pasta);
        var caminho = Path.Combine(Pasta, Path.GetFileName(nome));
        File.WriteAllBytes(caminho, dados);
        Vigiados[caminho] = Ler(caminho, false);
        return caminho;
    }

    static (DateTime, long, bool) Ler(string caminho, bool mudou)
    {
        var i = new FileInfo(caminho);
        return i.Exists ? (i.LastWriteTimeUtc, i.Length, mudou) : (default, -1, mudou);
    }

    public static void Vigiar(string caminho)
    {
        Vigiados[caminho] = Ler(caminho, false);
    }

    public static void Comecar()
    {
        _relogio = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _relogio.Tick += (_, _) => { Conferir(); try { Guarda.Conferir(); } catch (Exception e) { Console.Error.WriteLine("guardar: " + e); } };
        _relogio.Start();
    }

    // só entrega depois de um segundo sem mudança, para não pegar o arquivo pela metade
    static void Conferir()
    {
        foreach (var (caminho, antes) in Vigiados.ToArray())
        {
            var agora = Ler(caminho, antes.Mudou);
            if (agora.Item1 != antes.Hora || agora.Item2 != antes.Tamanho)
                Vigiados[caminho] = (agora.Item1, agora.Item2, true);
            else if (antes.Mudou && antes.Tamanho > 0)
            {
                Vigiados[caminho] = (antes.Hora, antes.Tamanho, false);
                Js.Baixar(Path.GetFileName(caminho), File.ReadAllBytes(caminho));
                Guarda.Entregue(caminho);
            }
        }
    }

    public bool CanOpen => true;
    public bool CanSave => true;
    public bool CanPickFolder => false;

    public async Task<IReadOnlyList<IStorageFile>> OpenFilePickerAsync(FilePickerOpenOptions options)
    {
        // quando o navegador deixa, o arquivo do computador fica ligado ao da página: salvar grava nele
        var caminhos = await Js.EscolherAbrir(options.AllowMultiple);
        if (caminhos != null) return caminhos.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(NoDisco).ToList();
        // o navegador só entende filtros no formato dele; mostra todos os arquivos
        var escolhidos = await _navegador.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = options.Title,
            AllowMultiple = options.AllowMultiple
        });
        Directory.CreateDirectory(Pasta);
        var r = new List<IStorageFile>();
        foreach (var e in escolhidos)
        {
            var caminho = Path.Combine(Pasta, e.Name);
            await using (var de = await e.OpenReadAsync())
            await using (var para = File.Create(caminho))
                await de.CopyToAsync(para);
            e.Dispose();
            Vigiar(caminho);
            r.Add(NoDisco(caminho));
        }
        return r;
    }

    public async Task<IStorageFile> SaveFilePickerAsync(FilePickerSaveOptions options)
    {
        Directory.CreateDirectory(Pasta);
        var nome = string.IsNullOrWhiteSpace(options.SuggestedFileName) ? "simulacao" : Path.GetFileName(options.SuggestedFileName);
        var ext = options.DefaultExtension?.TrimStart('*', '.');
        if (string.IsNullOrEmpty(ext))
            ext = options.FileTypeChoices?.SelectMany(t => t.Patterns ?? Array.Empty<string>())
                .Select(p => p.TrimStart('*', '.')).FirstOrDefault(p => p.Length > 0 && !p.Contains('*'));
        if (!string.IsNullOrEmpty(ext) && !nome.EndsWith("." + ext, StringComparison.OrdinalIgnoreCase)) nome += "." + ext;
        var escolhido = await Js.EscolherSalvar(nome);
        if (escolhido == "") return null;
        var caminho = Path.Combine(Pasta, escolhido ?? nome);
        Vigiar(caminho);
        return NoDisco(caminho);
    }

    public async Task<SaveFilePickerResult> SaveFilePickerWithResultAsync(FilePickerSaveOptions options) =>
        new() { File = await SaveFilePickerAsync(options) };

    public Task<IReadOnlyList<IStorageFolder>> OpenFolderPickerAsync(FolderPickerOpenOptions options) =>
        Task.FromResult<IReadOnlyList<IStorageFolder>>(Array.Empty<IStorageFolder>());
    public Task<IStorageBookmarkFile> OpenFileBookmarkAsync(string bookmark) => Task.FromResult<IStorageBookmarkFile>(null);
    public Task<IStorageBookmarkFolder> OpenFolderBookmarkAsync(string bookmark) => Task.FromResult<IStorageBookmarkFolder>(null);
    public Task<IStorageFile> TryGetFileFromPathAsync(Uri filePath) =>
        Task.FromResult(File.Exists(filePath.LocalPath) ? NoDisco(filePath.LocalPath) : null);
    public Task<IStorageFolder> TryGetFolderFromPathAsync(Uri folderPath) => Task.FromResult<IStorageFolder>(null);
    public Task<IStorageFolder> TryGetWellKnownFolderAsync(WellKnownFolder wellKnownFolder) => Task.FromResult<IStorageFolder>(null);
}
