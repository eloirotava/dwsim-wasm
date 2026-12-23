// uso: nativo SAIDA ARQUIVO...   grava SAIDA/<arquivo>.json
using System;
using System.IO;

Console.WriteLine(Motor.Iniciar());
Directory.CreateDirectory(args[0]);
foreach (var a in args[1..])
{
    var nome = Path.GetFileName(a);
    string r;
    try { r = Motor.Resolver(nome, File.ReadAllBytes(a)); }
    catch (Exception e) { r = "{\"falha\":" + Newtonsoft.Json.JsonConvert.ToString(e.ToString()) + "}"; }
    File.WriteAllText(Path.Combine(args[0], nome + ".json"), r);
}
