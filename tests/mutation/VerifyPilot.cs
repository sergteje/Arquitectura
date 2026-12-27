#:property PublishAot=false
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

const string testClass = "Arquitectura.Tests.Numerics.ScaledNumberTests";
string[] files = ["Currency.cs", "Money.cs", "Quantity.cs", "ScaledInteger.cs"];
string[] statuses = ["Killed", "Survived", "Timeout", "NoCoverage", "CompileError", "Ignored"];
if (args.Length != 1) throw new ArgumentException("Expected report directory");
var output = Path.GetFullPath(args[0]);

// Run the unmutated test class with the unchanged xUnit/MTP runner first.
var xml = Directory.GetFiles(Path.Combine(output, "baseline"), "*.xml", SearchOption.AllDirectories);
var tests = xml.SelectMany(path => XDocument.Load(path).Descendants("test")).ToArray();
if (tests.Length == 0 || tests.Any(test =>
    (string?)test.Attribute("type") != testClass || (string?)test.Attribute("result") != "Pass"))
    throw new InvalidDataException("Baseline did not run only passing ScaledNumberTests");

// 5.2.0 logs the Stryker-side filter applied to xUnit v3 discovered tests.
// Do not claim focused execution if the runner silently selected all tests or none.
var log = File.ReadAllText(Path.Combine(output, "stryker-run.log"));
var selected = Regex.Matches(log, @"test-case-filter selected (?<selected>\d+) of (?<total>\d+) tests in .*Arquitectura\.Tests\.dll");
if (selected.Count == 0 || selected.Any(match =>
    int.Parse(match.Groups["selected"].Value) != tests.Length ||
    int.Parse(match.Groups["total"].Value) <= tests.Length))
    throw new InvalidDataException($"Cannot verify Stryker selected exactly {tests.Length} baseline test cases");

var reportPath = Directory.GetFiles(Path.Combine(output, "mutations"), "mutation-report.json", SearchOption.AllDirectories).Single();
using var report = JsonDocument.Parse(File.ReadAllText(reportPath));
var counts = statuses.ToDictionary(status => status, _ => 0);
var perFile = files.ToDictionary(file => file, _ => statuses.ToDictionary(status => status, _ => 0));
var examples = new Dictionary<string, object>();
foreach (var entry in report.RootElement.GetProperty("files").EnumerateObject())
{
    if (!entry.Value.TryGetProperty("mutants", out var mutants) || mutants.ValueKind != JsonValueKind.Array)
        continue;
    var file = Path.GetFileName(entry.Name.Replace('\\', '/'));
    foreach (var mutant in mutants.EnumerateArray())
    {
        var status = mutant.GetProperty("status").GetString() ?? "";
        if (!counts.ContainsKey(status)) throw new InvalidDataException("Unexpected or unfinished mutant status: " + status);
        if (!perFile.TryGetValue(file, out var fileCounts))
        {
            if (status != "Ignored") throw new InvalidDataException("Mutation escaped scoped numerics files: " + entry.Name);
            continue;
        }
        counts[status]++;
        fileCounts[status]++;
        if (status is "Killed" or "Survived")
        {
            examples.TryAdd(status + ":" + file, new
            {
                file,
                id = mutant.GetProperty("id").GetString(),
                line = mutant.GetProperty("location").GetProperty("start").GetProperty("line").GetInt32(),
                replacement = mutant.GetProperty("replacement").GetString(),
                mutator = mutant.GetProperty("mutatorName").GetString()
            });
        }
    }
}
if (perFile.Values.Any(file => file.Where(kv => kv.Key is not "Ignored").Sum(kv => kv.Value) == 0)
    || counts["Killed"] == 0)
    throw new InvalidDataException("No real killed mutant or one of four files did not participate");

var detected = counts["Killed"] + counts["Timeout"];
var total = detected + counts["Survived"] + counts["NoCoverage"];
var summary = new
{
    source = File.ReadAllText(Path.Combine(output, "checkout.sha")).Trim(),
    tool = "dotnet-stryker 5.2.0",
    baselineTests = tests.Length,
    strykerSelected = selected.Select(match => new
    {
        testCases = int.Parse(match.Groups["selected"].Value),
        discovered = int.Parse(match.Groups["total"].Value)
    }).Distinct().ToArray(),
    counts,
    perFile,
    score = 100d * detected / total,
    examples
};
var json = JsonSerializer.Serialize(summary, new JsonSerializerOptions { WriteIndented = true });
File.WriteAllText(Path.Combine(output, "mutation-summary.json"), json + Environment.NewLine);
Console.WriteLine(json);
