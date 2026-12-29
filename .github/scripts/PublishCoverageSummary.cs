#:property PublishAot=false
// Publication guard for the public repository. CheckCoverage.cs remains the authoritative gate.
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

if (args.Length != 8)
    throw new ArgumentException("Supply commit, coverage provenance directory, module gate text, three Cobertura XML files, raw summary directory and publication directory.");
var (commit, provenance, gateFile, raw, output) = (args[0], args[1], args[2], args[6], args[7]);
if (Directory.Exists(output))
    throw new InvalidOperationException("Publication directory must be new.");
if (!Regex.IsMatch(commit, "^[0-9a-f]{40}$") || File.ReadAllText(Path.Combine(provenance, "commit.txt")).Trim() != commit)
    throw new InvalidOperationException("Coverage checkout provenance mismatch.");
var gate = File.ReadAllLines(gateFile);
var gateRow = new Regex(@"^(ordinary|combined) (?:total|[A-Za-z][A-Za-z0-9.]*): ([0-9]+)/([0-9]+) \(floor [0-9]+%\)$");
var safeGate = gate.Where(line => gateRow.IsMatch(line) || Regex.IsMatch(line, @"^Live suite [12] additional lines beyond ordinary: [0-9]+$")).ToArray();
if (safeGate.Length != gate.Length || safeGate.Length == 0)
    throw new InvalidOperationException("Unexpected coverage gate output; not publishing.");
var names = new[] { "ordinary", "combined" };
var counts = new Dictionary<string, object>();
foreach (var name in names)
{
    var rawDir = Path.Combine(raw, name);
    var rawHtml = Path.Combine(rawDir, "summary.html");
    var rawText = Path.Combine(rawDir, "Summary.txt");
    var aliases = new[] { Path.Combine(rawDir, "summary.htm"), Path.Combine(rawDir, "index.html") };
    var files = Directory.GetFiles(rawDir, "*", SearchOption.AllDirectories);
    // ReportGenerator 5.6.5 HtmlSummary emits two aliases of summary.html.
    // Require exact names and byte identity; never publish the raw generator directory.
    if (!files.Order().SequenceEqual(aliases.Concat([rawHtml, rawText]).Order()) ||
        aliases.Any(alias => Hash(alias) != Hash(rawHtml)))
        throw new InvalidOperationException("Unexpected report output or nonidentical summary alias.");
    var dir = Path.Combine(output, name);
    Directory.CreateDirectory(dir);
    var html = Path.Combine(dir, "summary.html");
    var text = Path.Combine(dir, "Summary.txt");

    var document = File.ReadAllText(rawHtml);
    var summary = File.ReadAllText(rawText);
    VerifySafeContent(document);
    VerifySafeContent(summary);
    // Links to ReportGenerator documentation are navigational, not loaded resources.
    // Inline scripts and CSS are part of the upstream standalone summary. Deny network
    // and external resource loading even if bundled JavaScript tries it at runtime.
    foreach (Match tag in Regex.Matches(document, @"<(?:script|img|link|iframe|object|embed|form|source|video|audio)\b[^>]*>", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1)))
    {
        if (Regex.IsMatch(tag.Value, @"^<(?:iframe|object|embed|form)\b", RegexOptions.IgnoreCase))
            throw new InvalidOperationException("Unexpected active report content.");
        foreach (Match attribute in Regex.Matches(tag.Value, @"\b(?:src|href|srcset|poster)\s*=\s*[""']([^""']*)[""']", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1)))
            if (!attribute.Groups[1].Value.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Report has an external resource.");
    }
    if (Regex.IsMatch(document, @"(?:url\(\s*[""']?|@import\s+[""'])(?:https?:|//)", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1)))
        throw new InvalidOperationException("Report has an external CSS resource.");
    var head = Regex.Match(document, @"<head\b[^>]*>", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1));
    if (!head.Success || Regex.IsMatch(document, @"http-equiv\s*=\s*[""']?Content-Security-Policy", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1)))
        throw new InvalidOperationException("Unexpected standalone HTML structure.");
    const string policy = """<meta http-equiv="Content-Security-Policy" content="default-src 'none'; script-src 'unsafe-inline'; style-src 'unsafe-inline'; img-src data:; font-src data:; connect-src 'none'; base-uri 'none'; form-action 'none'">""";
    File.WriteAllText(html, document.Insert(head.Index + head.Length, policy));
    File.Copy(rawText, text);

    int Count(string key)
    {
        var match = Regex.Match(summary, $@"(?m)^\s*{Regex.Escape(key)}:\s*([0-9,]+)\s*$", RegexOptions.None, TimeSpan.FromSeconds(1));
        return match.Success ? int.Parse(match.Groups[1].Value.Replace(",", ""), System.Globalization.CultureInfo.InvariantCulture)
            : throw new InvalidOperationException("Missing ReportGenerator line count.");
    }
    var covered = Count("Covered lines");
    var coverable = Count("Coverable lines");
    if (covered < 0 || coverable <= 0 || covered > coverable)
        throw new InvalidOperationException("Invalid ReportGenerator line counts.");
    var gateTotal = gateRow.Match(gate.Single(line => line.StartsWith(name + " total: ", StringComparison.Ordinal)));
    var gateCovered = int.Parse(gateTotal.Groups[2].Value);
    var gateCoverable = int.Parse(gateTotal.Groups[3].Value);
    counts.Add(name, new
    {
        reportGenerator = new { covered, coverable },
        authoritativeGate = new { covered = gateCovered, coverable = gateCoverable },
        matchesGate = covered == gateCovered && coverable == gateCoverable
    });
}
File.WriteAllLines(Path.Combine(output, "module-coverage.txt"), safeGate);
var inputNames = new[] { "ordinary", "live-sql-redis", "auth-live" };
var inputs = inputNames.Select((name, i) => new { name, sha256 = Hash(args[3 + i]) }).ToArray();
File.WriteAllText(Path.Combine(output, "provenance.json"), JsonSerializer.Serialize(new
{
    commit,
    tool = "dotnet-reportgenerator-globaltool 5.6.5",
    binariesManifestSha256 = Hash(Path.Combine(provenance, "binaries.sha256")),
    inputs,
    counts,
    note = "CheckCoverage is authoritative: union of unique (module, source file, line) hits, independent ordinary and combined floors. ReportGenerator is a visualization; its class and branch aggregation can differ. The exact counts are shown separately."
}, new JsonSerializerOptions { WriteIndented = true }));
var expected = names.SelectMany(name => new[] { $"{name}/summary.html", $"{name}/Summary.txt" })
    .Concat(["module-coverage.txt", "provenance.json"]).Order().ToArray();
var actual = Directory.GetFiles(output, "*", SearchOption.AllDirectories)
    .Select(file => Path.GetRelativePath(output, file).Replace('\\', '/')).Order().ToArray();
if (!actual.SequenceEqual(expected))
    throw new InvalidOperationException("Unexpected publication files.");
Console.WriteLine("Validated summary-only coverage artifact: " + JsonSerializer.Serialize(counts));

static string Hash(string file) => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(file)));

static void VerifySafeContent(string content)
{
    // Reject checkout paths, credentials and email-shaped personal details. Do not copy
    // matched values to the console or the artifact. The input is only a generated summary.
    if (Regex.IsMatch(content, @"(?:[A-Za-z]:[\\/](?:Users|a|home|runner|workspace)[\\/]|/(?:home|Users|workspace|__w|tmp|mnt|runner|var/lib)/|file://|[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}|(?:Password|User ID|Jwt__Key|ConnectionStrings__DefaultConnection|Authorization)\s*[=:]\s*[^\s<""']+|Bearer\s+[A-Za-z0-9._-]{16,}|-----BEGIN [A-Z ]*PRIVATE KEY-----)", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1)))
        throw new InvalidOperationException("Potentially sensitive content in coverage summary.");
}
