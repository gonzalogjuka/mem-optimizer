using System.Text.Json;
using System.Text.Json.Serialization;

namespace MemOptimizer.Core;

public static class ReportJson
{
    private const int MaxProcesses = 20;

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public static string Serialize(SystemSnapshot snapshot, IReadOnlyList<Finding> findings, IReadOnlyList<LeakSuspect>? leaks) =>
        JsonSerializer.Serialize(new
        {
            snapshot = snapshot with { Processes = snapshot.Processes.Take(MaxProcesses).ToList() },
            findings,
            leaks,
        }, Options);
}
