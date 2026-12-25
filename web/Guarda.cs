// Não perder trabalho: cópia de segurança, recuperação e aviso ao fechar a página.
// A cópia e a janela de recuperação são as do próprio DWSIM; aqui elas ganham um disco que dura.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices.JavaScript;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using DWSIM.Interfaces.Enums;
using DWSIM.UI.Desktop.Avalonia;
using Base = DWSIM.FlowsheetBase.FlowsheetBase;

namespace DwsimWasm;

static partial class Guarda
{
    [JSImport("guardar", "janelas")] static partial void Guardar(string caminho, byte[] dados, double hora);
    [JSImport("apagar", "janelas")] static partial void Apagar(string caminho);

    const long Maior = 20_000_000;
    static readonly Dictionary<string, (DateTime Hora, long Tamanho)> NoNavegador = new();
    static readonly ConditionalWeakTable<Base, string> Salvos = new(), Copias = new();
    static readonly HashSet<string> Recuperados = new();

    static IEnumerable<string> Pastas()
    {
        yield return DWSIM.GlobalSettings.Settings.GetConfigFileDir();
        yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DWSIM");
        yield return BackupRecoveryWindow.ResolveBackupFolder();
        yield return Arquivos.Pasta;
    }

    [JSExport]
    internal static void Restaurar(string caminho, byte[] dados, double hora)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(caminho));
        File.WriteAllBytes(caminho, dados);
        File.SetLastWriteTimeUtc(caminho, DateTime.UnixEpoch.AddMilliseconds(hora));
        var i = new FileInfo(caminho);
        NoNavegador[caminho] = (i.LastWriteTimeUtc, i.Length);
        if (Path.GetDirectoryName(caminho) == Arquivos.Pasta) Arquivos.Vigiar(caminho);
    }

    public static void Comecar()
    {
        Navegador.Mudou = f => !Copias.TryGetValue(f, out var h) || h != Marca(f);
        Navegador.Copiado = f =>
        {
            Copias.AddOrUpdate(f, Marca(f));
            var nome = "_" + f.Options.SimulationName + ".dwxmz";
            foreach (var velho in BackupRecoveryWindow.FindBackups().Where(b => b.EndsWith(nome)).Skip(1)) File.Delete(velho);
            foreach (var velho in BackupRecoveryWindow.FindBackups().Skip(8)) File.Delete(velho);
        };
        Navegador.Recuperado = copia =>
        {
            // backup_AAAAMMDD_HHMMSS_Nome.dwxmz
            var nome = string.Join("_", Path.GetFileNameWithoutExtension(copia).Split('_').Skip(3));
            var destino = Path.Combine(Arquivos.Pasta, (nome == "" ? "simulacao" : nome) + " (recuperado).dwxmz");
            Directory.CreateDirectory(Arquivos.Pasta);
            File.Move(copia, destino, true);
            Arquivos.Vigiar(destino);
            Recuperados.Add(destino);
            return destino;
        };
    }

    /// <summary>A cada segundo: o que apareceu ou mudou nas pastas vai para o navegador.</summary>
    public static void Conferir()
    {
        foreach (var v in Navegador.Abertos)
            if (v.Fluxograma is { } f && !Salvos.TryGetValue(f, out _))
            {
                // recém-aberto está salvo; recuperado, ainda não
                var marca = Recuperados.Contains(f.FilePath ?? "") ? "" : Marca(f);
                Salvos.AddOrUpdate(f, marca); Copias.AddOrUpdate(f, marca);
            }
        var vistos = new HashSet<string>();
        foreach (var p in Pastas().Where(Directory.Exists))
            foreach (var c in Directory.EnumerateFiles(p, "*", SearchOption.AllDirectories))
            {
                var i = new FileInfo(c);
                if (!vistos.Add(c) || i.Length > Maior) continue;
                if (NoNavegador.TryGetValue(c, out var n) && n == (i.LastWriteTimeUtc, i.Length)) continue;
                NoNavegador[c] = (i.LastWriteTimeUtc, i.Length);
                Guardar(c, File.ReadAllBytes(c), (i.LastWriteTimeUtc - DateTime.UnixEpoch).TotalMilliseconds);
            }
        foreach (var c in NoNavegador.Keys.Where(c => !vistos.Contains(c)).ToArray()) { NoNavegador.Remove(c); Apagar(c); }
    }

    /// <summary>O arquivo foi entregue: o fluxograma dele não tem mais nada por salvar, e a cópia sai.</summary>
    public static void Entregue(string caminho)
    {
        foreach (var f in Navegador.Abertos.Select(v => v.Fluxograma).Where(f => f != null && f.FilePath == caminho))
        {
            var m = Marca(f);
            Salvos.AddOrUpdate(f, m); Copias.AddOrUpdate(f, m);
            foreach (var b in BackupRecoveryWindow.FindBackups().Where(b => b.EndsWith("_" + f.Options.SimulationName + ".dwxmz"))) File.Delete(b);
        }
    }

    /// <summary>Impressão digital do que o usuário montou, sem horários nem registro.</summary>
    static string Marca(Base f)
    {
        var x = f.GetSnapshot(SnapshotType.All);
        x.Descendants().Where(e => e.Name.LocalName is "LastUpdated" or "MessagesLog" or "Results").Remove();
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(x.ToString(SaveOptions.DisableFormatting))));
    }

    [JSExport]
    internal static bool PorSalvar() => Navegador.Abertos.Any(v => v.Fluxograma is { } f && f.SimulationObjects.Count > 0
        && Salvos.TryGetValue(f, out var h) && h != Marca(f));

    [JSExport]
    internal static void CopiarAgora()
    {
        foreach (var v in Navegador.Abertos.ToArray()) if (v.Fluxograma?.SimulationObjects.Count > 0) v.SaveBackupCopy();
        Conferir();
    }

    [JSExport]
    internal static void Abrir(string caminho) =>
        ((MainWindow)((IClassicDesktopStyleApplicationLifetime)Application.Current.ApplicationLifetime).MainWindow).OpenFlowsheetFile(caminho);
}
