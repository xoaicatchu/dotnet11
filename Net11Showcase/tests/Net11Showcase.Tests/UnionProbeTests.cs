using System.Text.Json;
using System.Text.Json.Serialization;
using Net11Showcase.Domain;

namespace Net11Showcase.Tests;

// Probe: ghi ra logs/probe.txt cách STJ deserialize union ProductRef(int, string)
// với options Web mặc định (NumberHandling = AllowReadingFromString) và Strict.
public sealed class UnionProbeTests
{
    private static string Try(JsonSerializerOptions o, string json)
    {
        try
        {
            var r = JsonSerializer.Deserialize<AddToCartRequest>(json, o)!;
            return r.Product switch { int i => $"OK int {i}", string s => $"OK string {s}" };
        }
        catch (Exception e) { return "ERR " + e.GetType().Name + ": " + e.Message; }
    }

    [Fact]
    public void Probe_union_number_vs_string()
    {
        var web = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var strict = new JsonSerializerOptions(JsonSerializerDefaults.Web) { NumberHandling = JsonNumberHandling.Strict };
        string[] inputs = ["""{"product":2,"quantity":1}""", """{"product":"LP-001","quantity":1}""", """{"product":"42","quantity":1}"""];
        var lines = new List<string>();
        foreach (var j in inputs)
        {
            lines.Add($"web    {j} => {Try(web, j)}");
            lines.Add($"strict {j} => {Try(strict, j)}");
        }
        var dir = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "logs");
        Directory.CreateDirectory(dir);
        File.WriteAllLines(Path.Combine(dir, "probe.txt"), lines);
    }
}
