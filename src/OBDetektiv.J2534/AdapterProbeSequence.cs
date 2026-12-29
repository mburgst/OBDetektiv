namespace OBDetektiv.J2534;

internal delegate (int Status,uint Millivolts) ReadProbeVoltage(uint device);
internal readonly record struct ProbeVersionReading(int Status,string Firmware,string DllVersion,string ApiVersion);

// The adapter probe has no channel operations. Native and synthetic bindings share this sequence.
internal static class AdapterProbeSequence
{
    internal static ProbeResult Run(string source,string driverId,Func<(int Status,uint Device)> open,Func<uint,int> close,
        Func<uint,ProbeVersionReading> version,Func<ReadProbeVoltage?> voltageExport,Action<WorkerStage,StageState> record)
    {
        T Phase<T>(WorkerStage stage,Func<T> action)=>WorkerStageJournal.Run(stage,action,record);
        uint OpenDevice()
        {
            var (status,device)=open();
            Check(status,"PassThruOpen");
            return device;
        }
        return DriverLifecycle.Resource(
            ()=>Phase(WorkerStage.Open, OpenDevice),
            device=>Phase(WorkerStage.Close,()=>
            {
                Check(close(device),"PassThruClose");
                return true;
            }),
            device=>
            {
                var versions=Phase(WorkerStage.Version,()=>
                {
                    var reading=version(device);
                    Check(reading.Status,"PassThruReadVersion");
                    return reading;
                });
                double? volts=null;
                DateTimeOffset? voltageUtc=null;
                string status="READ_VBATT nicht exportiert";
                if(voltageExport() is {} read)
                {
                    var (code,millivolts)=Phase(WorkerStage.Voltage,()=>read(device));
                    if(code==0&&millivolts<=40000)
                    {
                        volts=millivolts/1000.0;
                        if(source=="hardware-probe")voltageUtc=DateTimeOffset.UtcNow;
                        status="ok";
                    }
                    else status=code==0?"unplausibler Messwert":$"J2534-Status 0x{code:X8}";
                }
                return new ProbeResult(source,driverId,versions.Firmware,versions.DllVersion,versions.ApiVersion,
                    "Adapterversion gelesen; keine ECU-Diagnose",volts,status){VoltageUtc=voltageUtc};
            });
    }

    private static void Check(int code,string call)
    {
        if(code!=0)throw new InvalidOperationException($"{call}: J2534-Status 0x{code:X8}");
    }
}
