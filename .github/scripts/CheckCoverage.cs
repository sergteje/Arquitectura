#:property PublishAot=false
// Run using the repository SDK: dotnet run --file .github/scripts/CheckCoverage.cs -- <ordinary-dir> <live-dir> <auth-dir>
using System.Xml.Linq;
using System.Globalization;

// Ordinary floors: verified 51785103356 artifact. Combined floors: verified 51805293376
// artifact 17856413867, after the first real ordinary/SQL/Redis/auth run. Round down measured rates.
// Live coverage is additive; never average percentages or sum duplicate lines.
var floors = new Dictionary<string, (int Ordinary, int Combined)>(StringComparer.Ordinal)
{
    ["Arquitectura.Host"] = (70, 76),
    ["BuildingBlocks.Abstractions"] = (94, 96),
    ["BuildingBlocks.AspNetCore"] = (82, 82),
    ["BuildingBlocks.Infrastructure"] = (74, 77),
    ["Modules.Auth"] = (71, 93),
    ["Modules.Auth.Api"] = (100, 100),
    ["Modules.Auth.Infrastructure"] = (27, 79),
    ["Modules.DataTable"] = (96, 96),
    ["Modules.DataTable.Api"] = (100, 100),
    ["Modules.DataTable.Infrastructure"] = (69, 70),
    // LAB-10 ordinary diagnostics: Documents/Api 100%, Infrastructure 78.75%;
    // combined floor incorporates the independent live SQL/JWT/files lifecycle suite.
    ["Modules.Documents"] = (100, 100),
    ["Modules.Documents.Api"] = (100, 100),
    ["Modules.Documents.Infrastructure"] = (78, 85),
    // LAB-01: integration-diagnostics artifact 17887416524, run 51884807632,
    // ordinary + actual SQL/Redis/auth line union: 21/21, 17/17 and 28/28.
    // LAB-06: integration-diagnostics artifact 17889653804, run 51891060678
    // ordinary and combined live line union: 66/66, 20/20 and 56/56.
    ["Modules.LabRequests"] = (100, 100),
    ["Modules.LabRequests.Api"] = (100, 100),
    ["Modules.LabRequests.Infrastructure"] = (100, 100),
    // LAB-13 local ordinary Coverlet diagnostics: Notifications 48/48,
    // Api 81/81 and Infrastructure 77/77. Exact PR CI revalidates the
    // ordinary and combined live line union; existing floors are unchanged.
    ["Modules.Notifications"] = (100, 100),
    ["Modules.Notifications.Api"] = (100, 100),
    ["Modules.Notifications.Infrastructure"] = (100, 100),
    ["Modules.Organizations"] = (100, 100),
    ["Modules.Organizations.Api"] = (100, 100),
    ["Modules.Organizations.Infrastructure"] = (100, 100),
    ["Modules.Weather"] = (57, 100),
    ["Modules.Weather.Api"] = (100, 100),
    ["Modules.Weather.Infrastructure"] = (29, 87),
};

if (args is ["--self-test"])
{
    var merged = Merge([
        new() { [("Module", "a.cs", 1)] = true, [("Module", "a.cs", 2)] = false },
        new() { [("Module", "a.cs", 1)] = true, [("Module", "a.cs", 2)] = true }
    ]);
    if (SourcePath("/checkout/", "Modules/a.cs") != SourcePath("/checkout/Modules/", "a.cs"))
        throw new Exception("Coverage from the same source must have one canonical path.");
    if (merged.Count != 2 || merged.Values.Count(hit => hit) != 2)
        throw new Exception("Union must count unique source lines, with hits in either suite.");
    RequireFloor("positive union fixture", merged.Values, 100);
    var fixture = Directory.CreateTempSubdirectory("coverage-gate-");
    try
    {
        var tests = Path.Combine(fixture.FullName, "fixture.xunit.xml");
        File.WriteAllText(tests, """
            <assemblies><assembly passed="1" failed="0" errors="0" not-run="0" skipped="0" /></assemblies>
            """);
        File.WriteAllText(Path.Combine(fixture.FullName, "coverage.cobertura.xml"), """
            <coverage branch-rate="1"><sources><source>/checkout/</source></sources><packages><package name="Module">
              <classes><class filename="a.cs"><lines><line number="1" hits="1" /><line number="2" hits="0" /></lines></class></classes>
            </package></packages></coverage>
            """);
        var parsed = ReadSuite(fixture.FullName, live: false);
        var rejected = false;
        try { RequireFloor("negative XML fixture", parsed.Values, 100); }
        catch (InvalidOperationException) { rejected = true; }
        if (!rejected) throw new Exception("A coverage regression escaped the gate.");
        File.WriteAllText(tests, """
            <assemblies><assembly passed="1" failed="0" errors="0" not-run="0" skipped="1" /></assemblies>
            """);
        rejected = false;
        try { ReadSuite(fixture.FullName, live: true); }
        catch (InvalidOperationException) { rejected = true; }
        if (!rejected) throw new Exception("A skipped live test escaped the gate.");
        Console.WriteLine("Negative XML regression and skipped-live fixtures rejected.");
        return;
    }
    finally { fixture.Delete(recursive: true); }
}
if (args.Length != 3) throw new ArgumentException("Supply ordinary, live and auth report directories.");
var reports = args.Select((directory, i) => ReadSuite(directory, live: i > 0)).ToArray();
var ordinary = reports[0];
var combined = Merge(reports);
// Both ordinary and merged coverage must meet the established floor: live hits cannot hide unit regressions.
foreach (var (module, floor) in floors)
{
    RequireFloor($"ordinary {module}", ordinary.Where(line => line.Key.Module == module).Select(line => line.Value), floor.Ordinary);
    RequireFloor($"combined {module}", combined.Where(line => line.Key.Module == module).Select(line => line.Value), floor.Combined);
}
RequireFloor("ordinary total", ordinary.Values, 75);
RequireFloor("combined total", combined.Values, 82);
foreach (var (report, index) in reports.Skip(1).Select((report, index) => (report, index)))
{
    var additional = report.Count(line => line.Value && !ordinary.GetValueOrDefault(line.Key));
    Console.WriteLine($"Live suite {index + 1} additional lines beyond ordinary: {additional}");
    if (additional == 0) throw new InvalidOperationException("A live suite contributed no unique coverage beyond ordinary tests.");
}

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
    var sources = coverage.Root?.Element("sources")?.Elements("source").Select(source => source.Value).Distinct().ToArray() ?? [];
    if (sources.Length != 1) throw new InvalidOperationException($"Ambiguous source roots in {coverageFile}");
    return Merge(coverage.Descendants("package").Select(package =>
    {
        var lines = new Dictionary<(string Module, string File, int Line), bool>();
        var module = (string)package.Attribute("name")!;
        foreach (var @class in package.Descendants("class"))
        {
            var file = SourcePath(sources[0], (string)@class.Attribute("filename")!);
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

static string SourcePath(string root, string filename)
{
    var file = filename.Replace('\\', '/');
    if (file.StartsWith('/') || (file.Length > 1 && file[1] == ':')) return file;
    return root.Replace('\\', '/').TrimEnd('/') + "/" + file;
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
