using System.Diagnostics.Eventing.Reader;
using System.ServiceProcess;

namespace MemOptimizer.Core.Probes;

public static class SysMainProbe
{
    public const string ServiceName = "SysMain";

    public static ServiceState Collect()
    {
        try
        {
            using var service = new ServiceController(ServiceName);
            if (service.StartType == ServiceStartMode.Disabled)
                return ServiceState.Disabled;
            return service.Status == ServiceControllerStatus.Running ? ServiceState.Running : ServiceState.Stopped;
        }
        catch (InvalidOperationException)
        {
            return ServiceState.Missing;
        }
    }
}

public static class MemoryTestProbe
{
    public const string Provider = "Microsoft-Windows-MemoryDiagnostics-Results";

    // 1101/1201: no errors; 1102/1202: hardware errors detected.
    private static readonly int[] ErrorIds = [1102, 1202];

    public static MemoryTestResult? Collect()
    {
        var query = new EventLogQuery("System", PathType.LogName,
            $"*[System[Provider[@Name='{Provider}'] and (EventID=1101 or EventID=1102 or EventID=1201 or EventID=1202)]]")
        {
            ReverseDirection = true,
        };
        try
        {
            using var reader = new EventLogReader(query);
            using var record = reader.ReadEvent();
            if (record?.TimeCreated is not { } when)
                return null;
            return new MemoryTestResult(when, ErrorIds.Contains(record.Id));
        }
        catch (EventLogException)
        {
            return null;
        }
    }
}
