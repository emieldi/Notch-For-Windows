using System.Management;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Notch.Core;

namespace Notch.Infrastructure.Windows;

public sealed class PerformanceSampler : IPerformanceSampler
{
    private nint query;
    private nint cpu, disk, network, gpu;
    private bool primed;
    private DateTimeOffset previous;
    private readonly TemperatureProvider temperatures = new();
    public PerformanceSampler() => Create();
    private void Create()
    {
        if (query != 0) PdhCloseQuery(query);
        cpu = disk = network = gpu = query = 0; primed = false;
        if (PdhOpenQueryW(null, 0, out query) != 0) return;
        Add(@"\Processor(_Total)\% Processor Time", out cpu);
        Add(@"\PhysicalDisk(_Total)\Disk Bytes/sec", out disk);
        Add(@"\Network Interface(*)\Bytes Total/sec", out network);
        Add(@"\GPU Engine(*)\Utilization Percentage", out gpu);
    }
    private void Add(string path, out nint counter) { if (PdhAddEnglishCounterW(query, path, 0, out counter) != 0) counter = 0; }
    public MetricSample Sample()
    {
        var now = DateTimeOffset.UtcNow;
        if (previous != default && (now - previous > TimeSpan.FromSeconds(4) || now < previous)) Create();
        previous = now;
        if (query != 0 && PdhCollectQueryData(query) != 0) { Create(); }
        var ready = primed; primed = true;
        var memory = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
        var ram = GlobalMemoryStatusEx(ref memory);
        return new(now, ready ? Read(cpu) : null, ram ? memory.MemoryLoad : null,
            ram ? (memory.TotalPhysical - memory.AvailablePhysical) / 1073741824d : null, ram ? memory.TotalPhysical / 1073741824d : null,
            ready ? Gpu(Array(gpu)) : null, ready ? Read(disk) : null, ready ? Sum(Array(network)) : null, temperatures.Read());
    }
    private static double? Read(nint counter)
    {
        if (counter == 0 || PdhGetFormattedCounterValue(counter, 0x200, out _, out var value) != 0 || value.Status > 1 || !double.IsFinite(value.Value) || value.Value < 0) return null;
        return value.Value;
    }
    private static List<(string Name, double Value)> Array(nint counter)
    {
        var result = new List<(string, double)>();
        if (counter == 0) return result;
        uint bytes = 0;
        PdhGetFormattedCounterArrayW(counter, 0x200 | 0x8000, ref bytes, out _, 0);
        if (bytes == 0 || bytes > 32 * 1024 * 1024) return result;
        var buffer = Marshal.AllocHGlobal((int)bytes);
        try
        {
            if (PdhGetFormattedCounterArrayW(counter, 0x200 | 0x8000, ref bytes, out var count, buffer) != 0) return result;
            var size = Marshal.SizeOf<CounterItem>();
            for (var i = 0; i < count; i++)
            {
                var item = Marshal.PtrToStructure<CounterItem>(buffer + i * size);
                if (item.Value.Status <= 1 && double.IsFinite(item.Value.Value) && item.Value.Value >= 0) result.Add((Marshal.PtrToStringUni(item.Name) ?? "", item.Value.Value));
            }
        }
        finally { Marshal.FreeHGlobal(buffer); }
        return result;
    }
    public static double? Gpu(IReadOnlyList<(string Name, double Value)> values)
    {
        var groups = values.Select(x => (Match: Regex.Match(x.Name, @"luid_(?<adapter>[^_]+_[^_]+)_phys_(?<physical>\d+)_eng_(?<engine>\d+)_"), x.Value)).Where(x => x.Match.Success)
            .GroupBy(x => x.Match.Groups["adapter"].Value + "/" + x.Match.Groups["physical"].Value + "/" + x.Match.Groups["engine"].Value).Select(g => g.Sum(x => x.Value)).ToArray();
        return groups.Length == 0 ? null : Math.Clamp(groups.Max(), 0, 100);
    }
    private static double? Sum(List<(string Name, double Value)> values) => values.Count == 0 ? null : values.Sum(x => x.Value);
    public void Dispose() { if (query != 0) PdhCloseQuery(query); query = 0; temperatures.Dispose(); }
    [StructLayout(LayoutKind.Sequential)] private struct CounterValue { public uint Status; public double Value; }
    [StructLayout(LayoutKind.Sequential)] private struct CounterItem { public nint Name; public CounterValue Value; }
    [StructLayout(LayoutKind.Sequential)] private struct MemoryStatus { public uint Length, MemoryLoad; public ulong TotalPhysical, AvailablePhysical, TotalPageFile, AvailablePageFile, TotalVirtual, AvailableVirtual, AvailableExtendedVirtual; }
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] private static extern uint PdhOpenQueryW(string? file, nuint data, out nint query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] private static extern uint PdhAddEnglishCounterW(nint query, string path, nuint data, out nint counter);
    [DllImport("pdh.dll")] private static extern uint PdhCollectQueryData(nint query);
    [DllImport("pdh.dll")] private static extern uint PdhGetFormattedCounterValue(nint counter, uint format, out uint type, out CounterValue value);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] private static extern uint PdhGetFormattedCounterArrayW(nint counter, uint format, ref uint size, out uint count, nint buffer);
    [DllImport("pdh.dll")] private static extern uint PdhCloseQuery(nint query);
    [DllImport("kernel32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
}

public sealed class TemperatureProvider : ITemperatureProvider, IDisposable
{
    private Temperature[] cached = [];
    private DateTimeOffset lastRead;
    private nint nvml;
    private bool nvmlInitialized;
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Init();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Count(out uint count);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Handle(uint index, out nint device);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Temp(nint device, uint sensor, out uint temperature);
    public Temperature[] Read()
    {
        if (DateTimeOffset.UtcNow - lastRead < TimeSpan.FromSeconds(5)) return cached;
        lastRead = DateTimeOffset.UtcNow;
        var result = new List<Temperature>();
        try
        {
            using var search = new ManagementObjectSearcher(new ManagementScope(@"\\.\root\LibreHardwareMonitor"), new ObjectQuery("SELECT Name,Value FROM Sensor WHERE SensorType='Temperature'"), new System.Management.EnumerationOptions { Timeout = TimeSpan.FromMilliseconds(700), ReturnImmediately = true });
            using var rows = search.Get();
            foreach (ManagementObject row in rows) using (row)
                if (row["Value"] is not null && double.TryParse(Convert.ToString(row["Value"], System.Globalization.CultureInfo.InvariantCulture), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var value) && value is > -50 and < 150)
                    result.Add(new(Convert.ToString(row["Name"]) ?? "Temperature", value, "LibreHardwareMonitor WMI"));
        }
        catch (Exception ex) when (ex is ManagementException or UnauthorizedAccessException or COMException) { }
        if (result.Count == 0)
        {
            try
            {
                if (nvml == 0)
                    foreach (var path in new[] { Path.Combine(Environment.SystemDirectory, "nvml.dll"), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "NVIDIA Corporation", "NVSMI", "nvml.dll") })
                        if (File.Exists(path) && NativeLibrary.TryLoad(path, out nvml)) break;
                if (nvml != 0)
                {
                    T Function<T>(string name) where T : Delegate => Marshal.GetDelegateForFunctionPointer<T>(NativeLibrary.GetExport(nvml, name));
                    if (!nvmlInitialized) nvmlInitialized = Function<Init>("nvmlInit_v2")() == 0;
                    if (nvmlInitialized && Function<Count>("nvmlDeviceGetCount_v2")(out var count) == 0)
                        for (uint i = 0; i < Math.Min(count, 16); i++)
                            if (Function<Handle>("nvmlDeviceGetHandleByIndex_v2")(i, out var device) == 0 && Function<Temp>("nvmlDeviceGetTemperature")(device, 0, out var temp) == 0)
                                result.Add(new($"NVIDIA GPU {i + 1}", temp, "Installed NVIDIA NVML"));
                }
            }
            catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException or ArgumentException) { }
        }
        return cached = result.ToArray();
    }
    public void Dispose()
    {
        if (nvml == 0) return;
        if (nvmlInitialized && NativeLibrary.TryGetExport(nvml, "nvmlShutdown", out var shutdown)) Marshal.GetDelegateForFunctionPointer<Init>(shutdown)();
        NativeLibrary.Free(nvml); nvml = 0;
    }
}
