#:property PublishAot=false
// Run using the repository SDK: dotnet run --file .github/scripts/CheckCoverage.cs -- <ordinary-dir> <live-dir> <auth-dir>
using System.Xml.Linq;
using System.Globalization;

// Initial floors are rounded DOWN from the verified ordinary 51785103356 artifact.
// Live coverage is additive; never average percentages or sum duplicate lines.
var floors = new Dictionary<string, int>(StringComparer.Ordinal)
{
    ["Arquitectura.Host"] = 70,
    ["BuildingBlocks.Abstractions"] = 94,
    ["BuildingBlocks.AspNetCore"] = 82,
    ["BuildingBlocks.Infrastructure"] = 74,
    ["Modules.Auth"] = 71,
    ["Modules.Auth.Api"] = 100,
    ["Modules.Auth.Infrastructure"] = 27,
    ["Modules.DataTable"] = 96,
    ["Modules.DataTable.Api"] = 100,
    ["Modules.DataTable.Infrastructure"] = 69,
    ["Modules.Weather"] = 57,
    ["Modules.Weather.Api"] = 100,
    ["Modules.Weather.Infrastructure"] = 29,
};

if (args is ["--self-test"])
{
    var merged = Merge([
        new() { [("Module", "a.cs", 1)] = true, [("Module", "a.cs", 2)] = false },
        new() { [("Module", "a.cs", 1)] = true, [("Module", "a.cs", 2)] = true }
    ]);
    if (merged.Count != 2 || merged.Values.Count(hit => hit) != 2)
        throw new Exception("Union must count unique source lines, with hits in either suite.");
    RequireFloor("negative fixture", merged.Values, 100);
    try { RequireFloor("negative fixture", new[] { true, false }, 100); }
    catch (InvalidOperationException) { Console.WriteLine("Negative coverage fixture rejected."); return; }
    throw new Exception("A coverage regression escaped the gate.");
}
if (args.Length != 3) throw new ArgumentException("Supply ordinary, live and auth report directories.");
var reports = args.Select((directory, i) => ReadSuite(directory, live: i > 0)).ToArray();
var ordinary = reports[0];
var combined = Merge(reports);
// Both ordinary and merged coverage must meet the established floor: live hits cannot hide unit regressions.
foreach (var (module, floor) in floors)
{
    RequireFloor($"ordinary {module}", ordinary.Where(line => line.Key.Module == module).Select(line => line.Value), floor);
    RequireFloor($"combined {module}", combined.Where(line => line.Key.Module == module).Select(line => line.Value), floor);
}
RequireFloor("ordinary total", ordinary.Values, 75);
RequireFloor("combined total", combined.Values, 75);
if (reports.Skip(1).Any(report => !report.Values.Any(hit => hit)))
    throw new InvalidOperationException("A live test suite contributed no instrumented coverage.");

static Dictionary<(string Module, string File, int Line), bool> ReadSuite(string directory, bool live)
{
    var testFile = Directory.GetFiles(directory, "*.xunit.xml", SearchOption.AllDirectories).Single();
    var assemblies = XDocument.Load(testFile).Descendants("assembly").ToArray();
    if (assemblies.Length == 0 || assemblies.Sum(a => (int?)a.Attribute("passed") ?? 0) <= 0 ||
        assemblies.Any(a => (int?)a.Attribute("failed") != 0 || (int?)a.Attribute("errors") != 0 || (int?)a.Attribute("not-run") != 0 || (live && (int?)a.Attribute("skipped") != 0)))
        throw new InvalidOperationException($"Missing/failed test evidence, or skipped live tests: {directory}");
    var coverageFile = Directory.GetFiles(directory, "*cobertura*.xml", SearchOption.AllDirectories).Single();
    var coverage = XDocument.Load(coverageFile);
    if (!live && decimal.Parse((string?)coverage.Root?.Attribute("branch-rate") ?? "0", CultureInfo.InvariantCulture) < 0.60m)
        throw new InvalidOperationException("Ordinary branch coverage fell below the verified 60% floor.");
    return Merge(coverage.Descendants("package").Select(package =>
    {
        var lines = new Dictionary<(string Module, string File, int Line), bool>();
        var module = (string)package.Attribute("name")!;
        foreach (var @class in package.Descendants("class"))
        {
            var file = ((string)@class.Attribute("filename")!).Replace('\\', '/');
            // Same workspace, same compiled binaries, same source paths throughout this job.
            foreach (var line in @class.Element("lines")?.Elements("line") ?? [])
            {
                var key = (module, file, (int)line.Attribute("number")!);
                lines[key] = lines.GetValueOrDefault(key) || (int)line.Attribute("hits")! > 0;
            }
        }
        return lines;
    }));
}

static Dictionary<(string Module, string File, int Line), bool> Merge(IEnumerable<Dictionary<(string Module, string File, int Line), bool>> reports)
{
    var merged = new Dictionary<(string Module, string File, int Line), bool>();
    foreach (var report in reports)
        foreach (var (key, hit) in report)
            merged[key] = merged.GetValueOrDefault(key) || hit;
    return merged;
}

static void RequireFloor(string label, IEnumerable<bool> hits, int percent)
{
    var lines = hits.ToArray();
    var covered = lines.Count(hit => hit);
    Console.WriteLine($"{label}: {covered}/{lines.Length} (floor {percent}%)");
    if (lines.Length == 0 || covered * 100L < lines.Length * (long)percent)
        throw new InvalidOperationException($"Coverage regression: {label}");
}
