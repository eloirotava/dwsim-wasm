using System;
using System.Runtime.InteropServices.JavaScript;

Console.WriteLine("dwsim-wasm: motor carregado");

partial class Ponte
{
    [JSExport] internal static string Iniciar() => Motor.Iniciar();
    [JSExport] internal static string Resolver(string nome, byte[] arquivo) => Motor.Resolver(nome, arquivo);
}
