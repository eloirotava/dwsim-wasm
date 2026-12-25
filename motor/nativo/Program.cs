// uso: nativo SAIDA ARQUIVO...   grava SAIDA/<arquivo>.json
//      nativo --exemplo ARQUIVO  monta o exemplo de controle de nível
using System;
using System.IO;

if (args[0] == "--casos") { Casos.Montar(args[1]); return; }
if (args[0] == "--exemplo") { Exemplo.Montar(args[1]); return; }
Console.WriteLine(Motor.Iniciar());
Directory.CreateDirectory(args[0]);
foreach (var a in args[1..])
{
    var nome = Path.GetFileName(a);
    string r;
    Motor.GuardarEm = Path.Combine(args[0], nome + ".xml");
    try { r = Motor.Resolver(nome, File.ReadAllBytes(a)); }
    catch (Exception e) { r = "{\"falha\":" + Newtonsoft.Json.JsonConvert.ToString(e.ToString()) + "}"; }
    File.WriteAllText(Path.Combine(args[0], nome + ".json"), r);
    try { Console.WriteLine($"ida e volta | {nome} | {Motor.IdaEVolta(nome, File.ReadAllBytes(a))}"); }
    catch (Exception e) { Console.WriteLine($"ida e volta | {nome} | FALHOU {e}"); }
}
