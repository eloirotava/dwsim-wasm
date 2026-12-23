// Separador gás-óleo com controle de nível e de pressão, e um degrau na carga.
// Válvulas, vaso e malhas saem do preparo automático da dinâmica do próprio DWSIM.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DWSIM.Automation.DynamicRunner.Setup;
using DWSIM.Automation.FluentAPI;
using DWSIM.Drawing.SkiaSharp.GraphicObjects.Charts;

static class Exemplo
{
    public static void Montar(string arquivo)
    {
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;
        var f = Flowsheet.Create("Controle de nível em separador");
        f.WithCompounds("Methane", "Propane", "N-decane").WithPropertyPackage("Peng-Robinson (PR)");
        var carga = f.AddMaterialStream("Carga").At(310.0.Kelvin(), 20.0.Bar()).WithMassFlow(10.0.KgPerSecond())
            .WithComposition(c => c.Mole("Methane", 0.45).Mole("Propane", 0.1).Mole("N-decane", 0.45)).PositionAt(40, 200);
        var gas = f.AddMaterialStream("Gás").PositionAt(330, 100);
        var oleo = f.AddMaterialStream("Óleo").PositionAt(330, 300);
        var gasSai = f.AddMaterialStream("Gás p/ compressão").PositionAt(530, 100);
        var oleoSai = f.AddMaterialStream("Óleo p/ 2º estágio").PositionAt(530, 300);
        f.AddSeparator("V-01").ConnectFeed(carga).ConnectProduct(gas, 0).ConnectProduct(oleo, 1).PositionAt(180, 180);
        f.AddValve("PV-01").WithOutletPressure(12.0.Bar()).ConnectFeed(gas).ConnectProduct(gasSai).PositionAt(430, 95);
        f.AddValve("LV-01").WithOutletPressure(10.0.Bar()).ConnectFeed(oleo).ConnectProduct(oleoSai).PositionAt(430, 295);
        f.Solve();

        var opcoes = new DynamicsSetupOptions
        {
            IntegrationStep = TimeSpan.FromSeconds(5), Duration = TimeSpan.FromMinutes(40),
            IntegratorName = "Degrau na carga", ScheduleDisplayName = "Degrau na carga"
        };
        // primeiro o dimensionamento (válvulas, contornos, vaso e as duas malhas), depois o que o preparo ainda pedir
        DynamicsSetupPlan.EnsureDynamicProperties(f.Inner);
        var valvulas = ValveDesigner.Propose(f.Inner, opcoes);
        var contornos = BoundaryStreams.Propose(f.Inner);
        BoundaryStreams.TakePressuresFromValves(contornos, valvulas, _ => true);
        foreach (var v in valvulas) { ValveDesigner.Apply(f.Inner, v); Console.WriteLine($"{v.Tag}: Kv {v.Kv:G4}, abertura {v.Opening:G4}%, {v.Characteristic}, {v.P1 / 1e5:G4} -> {v.P2 / 1e5:G4} bar"); }
        foreach (var c in contornos) { BoundaryStreams.Apply(c); Console.WriteLine($"{c.Tag}: {c.Spec} {c.Pressure / 1e5:G4} bar"); }
        foreach (var d in SeparatorDesigner.Propose(f.Inner, valvulas, opcoes))
        {
            d.ChangeGeometry = d.AddLevelControl = d.AddPressureControl = true;
            SeparatorDesigner.ApplyGeometry(d);
            foreach (var pid in SeparatorDesigner.ApplyLoops(f.Inner, d, opcoes.IntegrationStep.TotalSeconds))
                Console.WriteLine($"{pid.GraphicObject.Tag}: Kp {pid.Kp:G4} Ki {pid.Ki:G4} Kd {pid.Kd:G4}, setpoint {pid.AdjustValue:G5}");
            Console.WriteLine($"{d.Tag}: {d.Orientation} D {d.Diameter:G4} L {d.Length:G4} m, nível {d.LevelSetpoint:G4} m, residência {d.LiquidResidenceSeconds:F0} s");
        }
        var feitos = new HashSet<string>();
        for (var volta = 0; volta < 4; volta++)
            foreach (var i in DynamicsSetupPlan.Propose(f.Inner, opcoes))
            {
                var novo = feitos.Add(i.Code + i.ObjectId);
                Console.WriteLine($"{volta} {i.Severity} {i.Code} {i.ObjectTag}: {i.Message} | {i.ValueLabel} {i.SuggestedValue} {(i.CanAutoFix && novo ? "-> aplicado" : "")}");
                if (i.CanAutoFix && novo) DynamicsSetupPlan.Apply(i);
            }

        // PROP_MS_2: vazão mássica; PROP_VA_5: abertura
        f.Dynamics.DefineEventSet("Carga +30% aos 5 min").AddStepChange("Carga", "PROP_MS_2", 13.0, 5.0.Minutes(), "kg/s", "carga de 10 para 13 kg/s");
        f.Dynamics.Integrator("Degrau na carga").ClearMonitoredVariables()
            .Monitor("V-01", "Liquid Level", "m", "Nível V-01").Monitor("V-01", "Operating Pressure", "bar", "Pressão V-01").Monitor("LV-01", "PROP_VA_5", "%", "Abertura LV-01").Monitor("Carga", "PROP_MS_2", "kg/s", "Carga");
        f.Dynamics.Schedule("Degrau na carga").WithEventSet("Carga +30% aos 5 min").MakeCurrent();
        f.Dynamics.EnableDynamicMode(true);
        f.Inner.AddGraphicObject(new OxyPlotGraphic(40, 400, 560, 300)
        {
            OwnerID = "Dynamic Mode Integrators", ModelName = "Degrau na carga", Flowsheet = f.Inner,
            Name = "GO-" + Guid.NewGuid(), Tag = "Tendência"
        });
        foreach (var o in f.Inner.SimulationObjects.Values) Console.WriteLine($"{o.GraphicObject.Tag} {o.GetType().Name} x={o.GraphicObject.X} y={o.GraphicObject.Y}");
        f.Save(arquivo);

        foreach (var t in new[] { "V-01", "LV-01", "PV-01" })
            Console.WriteLine(t + ": " + string.Join(", ", ((IDictionary<string, object>)f.Inner.GetFlowsheetSimulationObject(t).ExtraProperties).Select(k => $"{k.Key}={k.Value}")));
        var r = f.RunDynamics("Degrau na carga").Execute();
        Console.WriteLine($"passos {r.Steps}, {r.WallClock.TotalSeconds:F1} s, erros: {string.Join(" / ", r.Errors.Select(e => e.Message))}");
        foreach (var s in r.Series)
            Console.WriteLine(s.Name + ": " + string.Join(" ", Enumerable.Range(0, s.Count).Where(i => i % 12 == 0).Select(i => $"{s.TimeSeconds[i] / 60:F0}min={s.Values[i]:G5}")));
    }
}
