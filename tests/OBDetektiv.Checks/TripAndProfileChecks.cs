using OBDetektiv.Core;

internal static class TripAndProfileChecks
{
    internal static void Run(Action<bool,string> check)
    {
        foreach (var (text,expected) in new (string?,double?)[] {
            (null,null),("motor",null),("0.5 l",null),("600 cm³",0.6),("1968 cm³ TDI",1.968),("600 cm³x",null),("0,6 liter",0.6),
            ("1968 ccm",1.968),("8000 cc",8),("8001 cm3",null),("8.1 l",null),("TDI 2,0",2),("2.0",null),
            ("٢.٠ TDI",null),("١٩٦٨ ccm",null),("1٢00 cm3",null) })
            check(VehicleProfileHints.DisplacementLiters(text)==expected,"Displacement input "+text);
        foreach (var (text,expected) in new (string?,EngineKind)[] { (null,EngineKind.Unknown),
            ("TDI / TFSI",EngineKind.Unknown),("diesel",EngineKind.Diesel),("TFSI",EngineKind.Petrol) })
            check(VehicleProfileHints.FromText(text)==expected,"Engine hint "+text);
        check(VehicleProfileHints.Name(EngineKind.Unknown)=="unbekannt" &&
            VehicleProfileHints.TurboExpected(null,EngineKind.Diesel)==true &&
            VehicleProfileHints.TurboExpected("naturally aspirated",EngineKind.Diesel)==false &&
            VehicleProfileHints.TurboExpected("Sauger",EngineKind.Petrol)==false &&
            VehicleProfileHints.TurboExpected(null,EngineKind.Unknown)==null,"No inferred turbo from unknown engine text");

        var data=ElmDataLab.Run("mil-on").Result.Data!;
        var ready=data.Readiness!;
        var petrol=data with { Readiness=ready with { IgnitionType="spark" }, Values=[] };
        var fuelType=data.Values.Single(x=>x.Key=="fuel-type");
        foreach (var (snapshot,expected) in new[] {
            (petrol,EngineKind.Petrol), (petrol with { Values=[fuelType with {Value=1}] },EngineKind.Petrol),
            (petrol with { Values=[fuelType with {Value=4}] },EngineKind.Unknown),
            (data with {Readiness=null},EngineKind.Unknown),
            (data with {Readiness=ready with {IgnitionType="compression"}},EngineKind.Diesel) })
        {
            check(VehicleProfileHints.FromData(snapshot)==expected,"Ignition and fuel evidence "+expected);
            var match=VehicleProfileHints.ProfileMatch("test","TDI",snapshot);
            check(match?.Level==(expected==EngineKind.Unknown ? null :
                expected==EngineKind.Diesel ? FindingLevel.Normal : FindingLevel.Notice),"Profile disagreement "+expected);
        }
        check(VehicleProfileHints.ProfileMatch("test","",petrol)==null,"No matching decision for unknown profile");

        static TelemetryFrame At(int second,double? speed,double? rpm=800,double? fuel=6,double? temperature=80,double? air=5)
        {
            Measurement Metric(string id,double? value) => new(id,id,"",value,value==null?"external-missing":"external-unverified");
            return new(DateTimeOffset.UnixEpoch.AddSeconds(second),[Metric("speed",speed),Metric("rpm",rpm),
                Metric("fuel-rate",fuel),Metric("coolant",temperature),Metric("maf",air)]);
        }
        var frames=Enumerable.Range(0,6).Select(i=>At(i*12,60)).ToArray();
        var trip=TripSummary.Build(frames)!;
        check(Math.Abs(trip.DistanceKm-1)<1e-10 && trip.RuralShare==1 && trip.CityShare==0 &&
            Math.Abs(trip.LitresPer100!.Value-10)<1e-10,"One kilometre, one minute, six litres per hour");
        check(TripSummary.Build(frames[..4])==null && TripSummary.Finding([])==null &&
            TripSummary.Build(frames.Select(x=>x with {CapturedAt=DateTimeOffset.UnixEpoch}).ToArray())==null,
            "No trip without enough distinct moving observations");
        foreach (var (speed,city,rural,motorway) in new[] { (59,1,0,0),(60,0,1,0),(99,0,1,0),(100,0,0,1) })
        {
            var sequence=Enumerable.Range(0,21).Select(i=>At(i*30,speed,temperature:i==20 ? 90 : 82)).ToArray();
            var assessed=TripSummary.Build(sequence)!;
            check(assessed.CityShare==city && assessed.RuralShare==rural && assessed.MotorwayShare==motorway &&
                assessed.Gaps==0 && TripSummary.Finding(sequence)!.Observation.Contains("82–90"),"Trip class boundary "+speed);
        }
        foreach (double? rpm in new double?[] { null,0,499,500,1200,1201 })
        {
            var stopped=TripSummary.Build([..frames,At(70,0,rpm),At(80,0,rpm),At(90,0,rpm)])!;
            check(rpm is >=500 and <=1200 ? stopped.IdleLitresPerHour==6 : stopped.IdleLitresPerHour==null,
                "Idle consumption needs two stationary running intervals at "+rpm);
        }
        foreach(double? fuel in new double?[] { null,-1 })
        {
            var partial=frames.ToArray();
            partial[2]=At(24,60,fuel:fuel,air:null);
            var measured=TripSummary.Build(partial)!;
            check(measured.Total.Intervals==3 && measured.FuelLitres==null && measured.LitresPer100==null &&
                measured.Estimate.Intervals==3,"Missing or invalid fuel observation breaks both intervals");
        }
        var gaps=TripSummary.Build([..frames,At(91,70),At(95,null),At(96,70),At(97,0,null),At(98,0,0)])!;
        check(gaps.Gaps==1 && gaps.Total.Intervals==7 && gaps.IdleLitresPerHour==null,
            "No bridging a long gap, missing speed or stopped engine");
        var unheated=Enumerable.Range(0,7).Select(i=>At(i,30,temperature:null,air:0)).ToArray();
        check(TripSummary.Build(unheated) is { CoolantMinWarm:null,CoolantMax:null,FuelLitres:null,Estimate.Intervals:0 }
            && !TripSummary.Finding(unheated)!.Observation.Contains("Kühlmittel"),"Short trip without temperature or airflow");
        check(!new FuelCoverage(80,1,1,3).Covers(100,1) && !new FuelCoverage(79,1,1,5).Covers(100,1) &&
            !new FuelCoverage(80,0.79,1,5).Covers(100,1) && new FuelCoverage(80,0.8,1,4).Covers(100,1) &&
            new FuelCoverage(80,0,1,4).PerHundred==null,"Fuel coverage requires count, distance and time");
    }
}
