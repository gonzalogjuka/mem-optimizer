namespace MemOptimizer.Core.Probes;

public static class HardwareProbe
{
    private const uint SystemMemoryUse = 3;   // Win32_PhysicalMemoryArray.Use
    private const uint PcSystemTypeMobile = 2; // Win32_ComputerSystem.PCSystemType

    public static HardwareInfo Collect()
    {
        var modules = Wmi.Query("SELECT * FROM Win32_PhysicalMemory")
            .Select(r => new MemoryModule(
                BankLabel: r.Str("BankLabel"),
                DeviceLocator: r.Str("DeviceLocator"),
                CapacityBytes: r.U64("Capacity"),
                RatedSpeedMts: r.U32("Speed"),
                ConfiguredSpeedMts: r.U32("ConfiguredClockSpeed"),
                SmbiosMemoryType: r.U32("SMBIOSMemoryType"),
                Manufacturer: r.Str("Manufacturer"),
                PartNumber: r.Str("PartNumber")))
            .ToList();

        int slots = 0;
        ulong maxKb = 0;
        foreach (var array in Wmi.Query("SELECT * FROM Win32_PhysicalMemoryArray"))
        {
            if (array.U32("Use") != SystemMemoryUse)
                continue;
            slots += (int)array.U32("MemoryDevices");
            ulong kb = array.U64("MaxCapacityEx");
            maxKb += kb != 0 ? kb : array.U64("MaxCapacity");
        }

        var cs = Wmi.Query("SELECT TotalPhysicalMemory, PCSystemType FROM Win32_ComputerSystem").FirstOrDefault();
        return new HardwareInfo(
            modules,
            TotalSlots: slots,
            MaxCapacityBytes: maxKb * 1024,
            VisibleBytes: cs?.U64("TotalPhysicalMemory") ?? 0,
            IsLaptop: cs?.U32("PCSystemType") == PcSystemTypeMobile);
    }
}
