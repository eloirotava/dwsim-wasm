using System;
using System.IO;
using System.Linq;
using System.Reflection;

namespace DwsimWasm;

/// <summary>Os textos traduzidos e os exemplos viajam dentro da página e vão para o disco virtual.</summary>
static class Textos
{
    public static void Extrair(params string[] pastas)
    {
        var eu = Assembly.GetExecutingAssembly();
        foreach (var nome in eu.GetManifestResourceNames().Where(n => pastas.Any(n.StartsWith)))
        {
            var destino = Path.Combine(AppContext.BaseDirectory, nome);
            Directory.CreateDirectory(Path.GetDirectoryName(destino));
            using var de = eu.GetManifestResourceStream(nome);
            using var para = File.Create(destino);
            de.CopyTo(para);
        }
    }
}
