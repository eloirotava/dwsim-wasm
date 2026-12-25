// Casos de aula de processamento primário, montados pela API do próprio DWSIM.
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using DWSIM.Automation.FluentAPI;
using DWSIM.Automation.FluentAPI.Builders;
using DWSIM.Thermodynamics.Streams;

static class Casos
{
    public static void Montar(string pasta)
    {
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;
        Guardar(Estagios, Path.Combine(pasta, "SeparacaoEmEstagios.dwxmz"));
        Guardar(Psv, Path.Combine(pasta, "ValvulaDeAlivio.dwxmz"));
        Guardar(Hidrato, Path.Combine(pasta, "HidratoEmLinhaDeGas.dwxmz"));
        Varrer();
    }

    // o resfriador entrega calor; compressor e aquecedor recebem, na segunda entrada
    static T Energia<TObj, T>(this UnitOpBuilder<TObj, T> b, EnergyStreamBuilder q)
        where TObj : class, DWSIM.Interfaces.ISimulationObject where T : UnitOpBuilder<TObj, T>
    {
        if (b.Object is DWSIM.UnitOperations.UnitOperations.Cooler) b.Object.ConnectProductEnergyStream(q.Object, 0);
        else b.Object.ConnectFeedEnergyStream(q.Object, 1);
        return (T)b;
    }

    static void Guardar(Func<Flowsheet> montar, string arquivo)
    {
        Flowsheet f = null;
        try { f = montar(); f.Solve(); }
        catch (Exception e) { Environment.ExitCode = 1; Console.WriteLine($"error: {Path.GetFileName(arquivo)}: {e.Message}"); if (f == null) return; }
        var u = f.Inner.AvailableSystemsOfUnits.FirstOrDefault(x => x.Name == "C5");
        Console.WriteLine($"== {Path.GetFileName(arquivo)}: resolvido {f.Inner.Solved}, unidades: {string.Join(", ", f.Inner.AvailableSystemsOfUnits.Select(x => x.Name))}");
        if (u != null) f.Inner.FlowsheetOptions.SelectedUnitSystem = u;
        foreach (var c in f.Inner.SimulationObjects.Values.OfType<MaterialStream>())
            Console.WriteLine(FormattableString.Invariant($"  {c.GraphicObject.Tag}: {c.GetTemperature() - 273.15:F1} C, {c.GetPressure() / 1e5:F2} bar, {c.GetMassFlow():F3} kg/s, vapor {c.Phases[2].Properties.molarfraction:F3}, M {c.Phases[0].Properties.molecularWeight:F1}"));
        f.Save(arquivo);
    }

    static Flowsheet Estagios()
    {
        var f = Flowsheet.Create("Separação em três estágios");
        f.WithCompounds("Carbon dioxide", "Methane", "Ethane", "Propane", "N-butane", "N-pentane", "N-hexane", "N-heptane", "N-decane", "N-hexadecane", "N-eicosane", "Water")
         .WithPropertyPackage("Peng-Robinson (PR)");
        var poco = f.AddMaterialStream("Poço").At(333.15.Kelvin(), 60.0.Bar()).WithMassFlow(100.0.KgPerSecond())
            .WithComposition(c => c.Mole("Carbon dioxide", 0.02).Mole("Methane", 0.42).Mole("Ethane", 0.06).Mole("Propane", 0.05).Mole("N-butane", 0.04)
                .Mole("N-pentane", 0.03).Mole("N-hexane", 0.03).Mole("N-heptane", 0.05).Mole("N-decane", 0.08).Mole("N-hexadecane", 0.07).Mole("N-eicosane", 0.05).Mole("Water", 0.10)).PositionAt(20, 300);
        MaterialStreamBuilder M(string t, int x, int y) => f.AddMaterialStream(t).PositionAt(x, y);
        EnergyStreamBuilder Q(string t, int x, int y) => f.AddEnergyStream(t).PositionAt(x, y);

        var g1 = M("Gás AP", 200, 200); var o1 = M("Óleo 1", 200, 300); var a1 = M("Água 1", 200, 380);
        f.AddSeparator("V-01").ConnectFeed(poco).ConnectProduct(g1, 0).ConnectProduct(o1, 1).ConnectProduct(a1, 2).PositionAt(110, 285);
        var o1b = M("Óleo 1b", 330, 300);
        f.AddValve("LV-01").WithOutletPressure(15.0.Bar()).ConnectFeed(o1).ConnectProduct(o1b).PositionAt(270, 300);
        var o1c = M("Óleo aquecido", 460, 300);
        f.AddHeater("P-01").WithOutletTemperature(353.15.Kelvin()).ConnectFeed(o1b).ConnectProduct(o1c).Energia(Q("Calor", 390, 370)).PositionAt(400, 300);

        var g2 = M("Gás MP", 620, 230); var o2 = M("Óleo 2", 620, 300); var a2 = M("Água 2", 620, 380);
        f.AddSeparator("V-02").ConnectFeed(o1c).ConnectProduct(g2, 0).ConnectProduct(o2, 1).ConnectProduct(a2, 2).PositionAt(540, 285);
        var o2b = M("Óleo 2b", 750, 300);
        f.AddValve("LV-02").WithOutletPressure(2.0.Bar()).ConnectFeed(o2).ConnectProduct(o2b).PositionAt(690, 300);
        var g3 = M("Gás BP", 910, 230); var o3 = M("Óleo tratado", 910, 320); var a3 = M("Água 3", 910, 380);
        f.AddSeparator("V-03").ConnectFeed(o2b).ConnectProduct(g3, 0).ConnectProduct(o3, 1).ConnectProduct(a3, 2).PositionAt(830, 285);

        MaterialStreamBuilder ME(string t, int x, int y) => M(t, x, y).FlipHorizontal();

        // recompressão: 2 -> 15 bar, junta com o gás de média, 15 -> 60 bar, junta com o de alta
        var c1 = ME("BP comprimido", 910, 130); var c1f = ME("BP resfriado", 780, 130);
        f.AddCompressor("C-01").WithOutletPressure(15.0.Bar()).WithAdiabaticEfficiencyPercent(75).ConnectFeed(g3).ConnectProduct(c1).Energia(Q("W C-01", 1010, 230)).FlipHorizontal().PositionAt(980, 170);
        f.AddCooler("P-02").WithOutletTemperature(313.15.Kelvin()).ConnectFeed(c1).ConnectProduct(c1f).Energia(Q("Q P-02", 850, 70)).FlipHorizontal().PositionAt(845, 130);
        var mp = ME("MP reunido", 650, 130);
        f.AddMixer("M-01").ConnectFeed(c1f, 0).ConnectFeed(g2, 1).ConnectProduct(mp).FlipHorizontal().PositionAt(710, 130);
        var mpg = ME("MP gás", 520, 100); var cond1 = M("Condensado MP", 520, 180);
        f.AddSeparator("V-04").ConnectFeed(mp).ConnectProduct(mpg, 0).ConnectProduct(cond1, 1).ConnectProduct(M("Água MP", 590, 200), 2).FlipHorizontal().PositionAt(580, 115);
        var c2 = ME("MP comprimido", 390, 100); var c2f = ME("MP resfriado", 260, 100);
        f.AddCompressor("C-02").WithOutletPressure(60.0.Bar()).WithAdiabaticEfficiencyPercent(75).ConnectFeed(mpg).ConnectProduct(c2).Energia(Q("W C-02", 450, 170)).FlipHorizontal().PositionAt(450, 100);
        f.AddCooler("P-03").WithOutletTemperature(313.15.Kelvin()).ConnectFeed(c2).ConnectProduct(c2f).Energia(Q("Q P-03", 320, 40)).FlipHorizontal().PositionAt(325, 100);
        var total = ME("Gás total", 130, 100);
        f.AddMixer("M-02").ConnectFeed(c2f, 0).ConnectFeed(g1, 1).ConnectProduct(total).FlipHorizontal().PositionAt(195, 100);
        var exp = ME("Gás exportação", 20, 50); var cond2 = M("Condensado AP", 20, 160);
        f.AddSeparator("V-05").ConnectFeed(total).ConnectProduct(exp, 0).ConnectProduct(cond2, 1).ConnectProduct(M("Água AP", 90, 180), 2).FlipHorizontal().PositionAt(70, 100);
        f.AddMasterTable("Produtos", 20, 470).Including("Poço", "Óleo tratado", "Gás exportação", "Água 1").WithProperties("PROP_MS_0", "PROP_MS_1", "PROP_MS_2").WithHeader("Produtos");
        Otimizacao(f);
        f.AddMarkdownText("Roteiro", "**Para fazer**\n\n1. Mude a pressão do 2º estágio (LV-01 e C-01) entre 6 e 30 bar e anote óleo tratado, gás e potência total.\n2. Repita com o óleo a 60 °C e a 90 °C (P-01).\n3. Existe uma pressão que dá mais óleo? Quanto custa em compressão?\n4. Confira em *Análise*, *Otimizador*: o caso já está montado.", 480, 470, 460);
        return f;
    }

    // deixa montada a busca da pressão do 2º estágio que dá mais óleo
    static void Otimizacao(Flowsheet f)
    {
        DWSIM.SharedClasses.Flowsheet.Optimization.OPTVariable V(string nome, string tag, string prop, string un, DWSIM.SharedClasses.Flowsheet.Optimization.OPTVariableType tipo) =>
            new() { id = Guid.NewGuid().ToString(), name = nome, objectTAG = tag, objectID = f.Inner.SimulationObjects.Values.First(o => o.GraphicObject.Tag == tag).Name, propID = prop, unit = un, type = tipo };
        var p = V("P2", "LV-01", "PROP_VA_2", "bar", DWSIM.SharedClasses.Flowsheet.Optimization.OPTVariableType.Independent);
        p.initialvalue = p.currentvalue = 15; p.lowerlimit = 6; p.upperlimit = 40;
        var o = V("Oleo", "Óleo tratado", "PROP_MS_2", "kg/s", DWSIM.SharedClasses.Flowsheet.Optimization.OPTVariableType.Dependent);
        var c = new DWSIM.SharedClasses.Flowsheet.Optimization.OptimizationCase
        {
            name = "Mais óleo", description = "Pressão do 2º estágio", type = DWSIM.SharedClasses.Flowsheet.Optimization.OPTType.Maximization,
            solvm = DWSIM.SharedClasses.Flowsheet.Optimization.OptimizationCase.SolvingMethod.DN_NELDERMEAD_SIMPLEX_B, maxits = 30, tolerance = 0.001
        };
        c.variables.Add(p.id, p); c.variables.Add(o.id, o);
        ((DWSIM.FlowsheetBase.FlowsheetBase)f.Inner).OptimizationCollection.Add(c);
    }

    // a mesma busca, por varredura, para conferir o otimizador
    static void Varrer()
    {
        var f = Estagios();
        var v = (DWSIM.UnitOperations.UnitOperations.Valve)f.Inner.SimulationObjects.Values.First(o => o.GraphicObject.Tag == "LV-01");
        var oleo = (MaterialStream)f.Inner.SimulationObjects.Values.First(o => o.GraphicObject.Tag == "Óleo tratado");
        foreach (var bar in new[] { 6, 8, 10, 11, 12, 13, 14, 15, 17, 20, 25, 30, 40 })
            try { v.OutletPressure = bar * 1e5; f.Solve(); Console.WriteLine(FormattableString.Invariant($"  P2 {bar} bar, óleo {oleo.GetMassFlow():F4} kg/s")); }
            catch (Exception e) { Console.WriteLine($"  P2 {bar} bar, {e.Message}"); }
    }

    static Flowsheet Psv()
    {
        var f = Flowsheet.Create("Válvula de alívio em separador");
        f.WithCompounds("Methane", "Ethane", "Propane").WithPropertyPackage("Peng-Robinson (PR)");
        var gas = f.AddMaterialStream("Gás na PSV").At(320.0.Kelvin(), 30.0.Bar()).WithMassFlow(10.0.KgPerSecond())
            .WithComposition(c => c.Mole("Methane", 0.85).Mole("Ethane", 0.1).Mole("Propane", 0.05)).PositionAt(60, 120);
        var tocha = f.AddMaterialStream("Para a tocha").PositionAt(320, 120);
        f.AddValve("PSV-01").WithOutletPressure(3.0.Bar()).ConnectFeed(gas).ConnectProduct(tocha).PositionAt(190, 120);
        f.AddMarkdownText("Roteiro", "**Para fazer**\n\n1. Resolva (F5) e veja a temperatura depois da válvula.\n2. Abra *Utilitários*, *Dimensionamento de PSV*, fluido vapor, e calcule o orifício (API RP 520).\n3. Confira à mão com a equação de gás em escoamento crítico.\n4. Dobre a contrapressão até a designação do orifício mudar.", 60, 220, 420);
        return f;
    }

    static Flowsheet Hidrato()
    {
        var f = Flowsheet.Create("Hidrato em linha submarina de gás");
        f.WithCompounds("Methane", "Ethane", "Propane", "Water").WithPropertyPackage("Peng-Robinson (PR)");
        var poco = f.AddMaterialStream("Cabeça do poço").At(333.15.Kelvin(), 100.0.Bar()).WithMassFlow(20.0.KgPerSecond())
            .WithComposition(c => c.Mole("Methane", 0.94).Mole("Ethane", 0.03).Mole("Propane", 0.01).Mole("Water", 0.02)).PositionAt(60, 120);
        var chega = f.AddMaterialStream("Chegada").PositionAt(320, 120);
        f.AddCooler("Linha submarina").WithOutletTemperature(277.15.Kelvin()).WithPressureDrop(20.0.Bar()).ConnectFeed(poco).ConnectProduct(chega)
            .Energia(f.AddEnergyStream("Calor para o mar").PositionAt(190, 40)).PositionAt(190, 120);
        f.AddMarkdownText("Roteiro", "**Para fazer**\n\n1. Resolva (F5): quanto de água condensa até a chegada?\n2. *Utilitários*, *Hidratos de Gás Natural*, corrente Chegada, modelo **Chen-Guo**. Os outros modelos erram muito a pressão de formação.\n3. Quantos graus a linha está dentro da região de hidrato?\n4. Em que pressão a linha parada a 4 °C sai do risco?", 60, 220, 420);
        return f;
    }
}
