using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Docker.DotNet.Models;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using DotNet.Testcontainers.Networks;
using Microsoft.Data.SqlClient;
using StackExchange.Redis;

namespace Arquitectura.TestcontainersPilot;

internal sealed class Pilot
{
    private const string SqlImage = "mcr.microsoft.com/mssql/server@sha256:8b39805405ae65bd6342cc9e848ee8fe33f7af819b85899654610c368ebfb901";
    private const string RedisImage = "docker.io/library/redis@sha256:7c001f908c1ff6b7cb87fabf75dce17abea4de0f4a4a1e26d94a43a7c2a4ddb2";
    private const string SeedRelativePath = "Arquitectura.Database/dbo/Seed/DataTable_Metadata_Seed.sql";
    private const string SeedSha = "7e4f6b0773c693ad2110e56dfd3150631f1f3ba1509bc98c20cb8245878b2cbf";
    private const string TestProject = "Arquitectura.Tests/Arquitectura.Tests.csproj";
    private static readonly string[] Selected =
    [
        "Arquitectura.Tests.Integration.LiveServiceContractTests.Sql_GetTableDefinition_ReturnsSeededMetadataAndColumns",
        "Arquitectura.Tests.Integration.LiveServiceContractTests.RedisCache_RoundTripsPayloadWithExpiryAndEvictsOnlyMatchingKeys",
        "Arquitectura.Tests.Integration.CacheGenerationLiveTests.LateReaderCannotRepopulateCurrentGeneration",
        "Arquitectura.Tests.Integration.WeatherPersistenceLiveTests.WeatherCrudAndExtremeOffset_UseActualPersistence",
        "Arquitectura.Tests.Integration.LabRequestLiveTests.RealSqlAndHttpEnforceOrganizationPermissionsCompareAndSwapAndRollback"
    ];
    private readonly string _sqlPassword = NewFixtureSecret("Aa1!", 24);
    private readonly string _redisPassword = NewFixtureSecret("tc445-", 24);
    private readonly string _jwt = NewFixtureSecret("tc445-jwt-", 32);
    private readonly string _suffix = Guid.NewGuid().ToString("N");
    private readonly string _source = AbsoluteDirectory("TC445_SOURCE_ROOT");
    private readonly string _evidence = AbsoluteDirectory("TC445_EVIDENCE_ROOT");
    private readonly string _tool = AbsoluteDirectory("TC445_TOOL_ROOT");
    private readonly string _dacpac = AbsoluteFile("TC445_DACPAC");
    private readonly string _expectedSha = Environment.GetEnvironmentVariable("TC445_DACPAC_SHA256") ?? "";
    private readonly string _runToken = Environment.GetEnvironmentVariable("TC445_RUN_TOKEN") ?? "";
    private string Database => "Arquitectura_TC445_" + _suffix;

    // Generated per fixture, never a stored credential. Keep SQL complexity and entropy.
    private static string NewFixtureSecret(string prefix, int byteCount) =>
        prefix + Convert.ToHexString(RandomNumberGenerator.GetBytes(byteCount)).ToLowerInvariant();

    public static async Task<int> Main(string[] args)
    {
        if (args is not ["--run"] and not ["--cancel-after-preflight"] ||
            Environment.GetEnvironmentVariable("TC445_RUN") != "1" ||
            Environment.GetEnvironmentVariable("TESTCONTAINERS_RYUK_DISABLED") != "true")
            throw new InvalidOperationException("Explicit TC445_RUN=1, fixture-owned cleanup, and --run (or --cancel-after-preflight) required.");
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMinutes(12));
        ConsoleCancelEventHandler handler = (_, e) => { e.Cancel = true; cancellation.Cancel(); };
        Console.CancelKeyPress += handler;
        using var signal = OperatingSystem.IsLinux()
            ? PosixSignalRegistration.Create(PosixSignal.SIGTERM, ctx => { ctx.Cancel = true; cancellation.Cancel(); }) : null;
        try
        {
            var pilot = new Pilot();
            return await pilot.RunAsync(args[0] == "--cancel-after-preflight", cancellation);
        }
        finally { Console.CancelKeyPress -= handler; }
    }

    private async Task<int> RunAsync(bool cancelAfterPreflight, CancellationTokenSource cancellation)
    {
        var ct = cancellation.Token;
        Require(OperatingSystem.IsLinux(), "Only a local Linux Docker daemon is supported.");
        Require(_runToken.Length is >= 3 and <= 80 && _runToken.All(c => char.IsAsciiLetterOrDigit(c) || c == '-'), "Invalid run token.");
        Require(_expectedSha.Length == 64 && _expectedSha.All(Uri.IsHexDigit) && Hash(_dacpac) == _expectedSha.ToLowerInvariant(), "DACPAC SHA mismatch.");
        Require(Hash(Path.Combine(_source, SeedRelativePath)) == SeedSha, "Accepted seed SHA mismatch.");
        Require(Hash(Path.Combine(_tool, "references", "master.dacpac")) == "c3db2d40a0d0e15220622c6de723ba8fe6213a23c8bcbcac884212733fc40ccd", "SQL160 master reference must match the installed SSDT binary.");
        Require(Environment.GetEnvironmentVariable("DOCKER_HOST") is not { } host || host.StartsWith("unix://", StringComparison.Ordinal), "Only local Unix Docker supported.");
        Require((await DockerAsync(ct, "context", "inspect", "--format", "{{.Endpoints.docker.Host}}")).Trim().StartsWith("unix://", StringComparison.Ordinal), "Docker context must be local Unix.");
        if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true")
            foreach (var secret in new[] { _sqlPassword, _redisPassword, _jwt }) Console.WriteLine("::add-mask::" + secret);

        var clock = Stopwatch.StartNew();
        var documents = Directory.CreateTempSubdirectory("arquitectura-tc445-");
        try
        {
            try
            {
                await RunFixtureAsync(cancelAfterPreflight, cancellation, documents.FullName, clock);
                Require(!cancelAfterPreflight, "Expected cancellation did not occur.");
                return 0;
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
            {
                Record("TC445 CANCELLATION observed after fixture lifecycle began");
                return 130;
            }
        }
        finally
        {
            SanitizeResults();
            Directory.Delete(documents.FullName, recursive: true);
            // Disposal of the await-using resources completed before reaching this point,
            // even if the child test process failed or was cancelled.
            var remaining = await DockerAsync(CancellationToken.None, "ps", "-aq", "--filter", "label=arquitectura.tc445=" + _runToken);
            var networks = await DockerAsync(CancellationToken.None, "network", "ls", "-q", "--filter", "label=arquitectura.tc445=" + _runToken);
            Require(string.IsNullOrWhiteSpace(remaining) && string.IsNullOrWhiteSpace(networks), "Fixture-owned cleanup left resources (CI will clean only these labels).");
            Record($"TC445 CLEANUP PASS containers=0 networks=0 elapsedMs={clock.ElapsedMilliseconds}");
        }
    }

    private async Task RunFixtureAsync(bool cancelAfterPreflight, CancellationTokenSource cancellation, string documents, Stopwatch clock)
    {
        var ct = cancellation.Token;
        await using var network = new NetworkBuilder().WithName("arq-tc445-net-" + _suffix)
            .WithLabel("arquitectura.tc445", _runToken)
            .WithCreateParameterModifier(p => p.Internal = true).Build();
        await network.CreateAsync(ct);
        await using var sql = new IsolatedMsSqlBuilder(SqlImage, _sqlPassword)
            .WithName("arq-tc445-sql-" + _suffix).WithNetwork(network)
            .WithLabel("arquitectura.tc445", _runToken)
            .WithEnvironment("MSSQL_PID", "Developer")
            .WithEnvironment("MSSQL_MEMORY_LIMIT_MB", "3000")
            .WithCreateParameterModifier(p => RestrictHostConfig(p, network.Name)).Build();
        await using var redis = new IsolatedRedisBuilder(RedisImage, _redisPassword)
            .WithName("arq-tc445-redis-" + _suffix).WithNetwork(network)
            .WithLabel("arquitectura.tc445", _runToken)
            .WithCreateParameterModifier(p => RestrictHostConfig(p, network.Name)).Build();
        await Task.WhenAll(sql.StartAsync(ct), redis.StartAsync(ct));
        var endpoints = await InspectNetworkAsync(network, (sql, SqlImage), (redis, RedisImage), ct);
        string sqlMaster = SqlConnectionString(endpoints[0], "master");
        string sqlDatabase = SqlConnectionString(endpoints[0], Database);
        string redisEndpoint = $"{endpoints[1]}:6379,password={_redisPassword},connectTimeout=5000,syncTimeout=15000,asyncTimeout=15000";
        await using (var preflight = new SqlConnection(sqlMaster))
        {
            await preflight.OpenAsync(ct);
            await using var q = preflight.CreateCommand();
            q.CommandTimeout = 15;
            q.CommandText = "SET LOCK_TIMEOUT 15000; SELECT CONVERT(int,SERVERPROPERTY('ProductMajorVersion')),DB_NAME(),@@LOCK_TIMEOUT;";
            await using var reader = await q.ExecuteReaderAsync(ct);
            Require(await reader.ReadAsync(ct) && reader.GetInt32(0) == 17 && reader.GetString(1) == "master" &&
                reader.GetInt32(2) == 15000 && !await reader.ReadAsync(ct), "Unexpected typed SQL preflight.");
        }
        using (var connection = await ConnectionMultiplexer.ConnectAsync(redisEndpoint).WaitAsync(ct))
        {
            var db = connection.GetDatabase();
            _ = await db.PingAsync().WaitAsync(ct);
            // Keep the client in ordinary non-admin mode. Its typed PING is
            // the host preflight; verify the image's actual server version in
            // its own authenticated redis-cli connection.
            string info = await ExecAsync(redis, ct, "redis-cli", "INFO", "server");
            Require(Regex.IsMatch(info, @"(?m)^redis_version:8\.[0-9.]+\r?$"), "Unexpected Redis version.");
        }
        Record($"TC445 PRE-DATA PASS SQL17 master 15s lock, Redis8 PING, startupMs={clock.ElapsedMilliseconds}");

        if (cancelAfterPreflight)
        {
            // Exercise the same owned-resource cancellation path with both containers
            // running, before any schema/data or child test execution.
            cancellation.Cancel();
            ct.ThrowIfCancellationRequested();
        }
        long publishStart = clock.ElapsedMilliseconds;
        await using (var connection = new SqlConnection(sqlMaster))
        {
            await connection.OpenAsync(ct);
            await using var command = connection.CreateCommand();
            command.CommandTimeout = 15;
            command.CommandText = $"CREATE DATABASE [{Database}];";
            await command.ExecuteNonQueryAsync(ct);
        }
        await PublishAsync(sqlDatabase, ct);
        var seed = Path.Combine(_source, SeedRelativePath);
        await DockerAsync(ct, "cp", seed, sql.Id + ":/tmp/tc445-seed.sql");
        Require((await ExecAsync(sql, ct, "sha256sum", "/tmp/tc445-seed.sql")).StartsWith(SeedSha + " ", StringComparison.Ordinal), "Container seed hash mismatch.");
        await ExecAsync(sql, ct, "/opt/mssql-tools18/bin/sqlcmd", "-S", "tcp:127.0.0.1,1433", "-U", "sa",
            "-C", "-b", "-V", "11", "-r1", "-I", "-x", "-f", "65001", "-l", "5", "-t", "180", "-d", Database, "-i", "/tmp/tc445-seed.sql");
        Record($"TC445 DACPAC AND EXACT EXISTING SEED PASS publishSeedMs={clock.ElapsedMilliseconds - publishStart}");

        long testStart = clock.ElapsedMilliseconds;
        var env = ChildEnvironment(sqlDatabase, redisEndpoint, documents);
        string[] common = ["test", "--project", TestProject, "-c", "Release", "--no-build", "--no-restore"];
        string[] filter = ["--filter-method", .. Selected];
        string discovery = await ProcessAsync("dotnet", [.. common, "--list-tests", "--", .. filter], ct, env);
        File.WriteAllText(Path.Combine(_evidence, "discovery.log"), discovery);
        var actual = Regex.Matches(StripAnsi(discovery), @"(?m)^\s*(Arquitectura\.Tests\.Integration\.[A-Za-z0-9_.]+)\s*$")
            .Select(m => m.Groups[1].Value).ToArray();
        Require(actual.Length == Selected.Length && actual.ToHashSet(StringComparer.Ordinal).SetEquals(Selected), "Discovery not the exact five expected existing facts.");

        // One native MTP child process; the existing facts own their own WAF/SQL/Redis
        // fixtures. No global process environment or test-to-test calls.
        string results = Path.Combine(_evidence, "results");
        Directory.CreateDirectory(results);
        string output = await ProcessAsync("dotnet", [.. common, "--minimum-expected-tests", "5", "--results-directory", results,
            "--", .. filter, "--report-xunit-xml", "--report-xunit-xml-filename", "pilot.xunit.xml", "--fail-skips", "on"], ct, env);
        File.WriteAllText(Path.Combine(_evidence, "test.log"), output);
        var report = Directory.EnumerateFiles(results, "*.xunit.xml", SearchOption.AllDirectories).Single();
        string xml = File.ReadAllText(report);
        string sanitized = Redact(xml);
        if (!string.Equals(xml, sanitized, StringComparison.Ordinal)) File.WriteAllText(report, sanitized);
        var tests = XDocument.Parse(sanitized).Descendants("test").ToArray();
        Require(tests.Length == Selected.Length && tests.All(t => (string?)t.Attribute("result") == "Pass") &&
            tests.Select(t => (string?)t.Attribute("name") ?? "").ToHashSet(StringComparer.Ordinal).SetEquals(Selected), "Existing MTP exact five result gate failed.");
        Record($"TC445 EXACT FIVE existing MTP facts PASS testsMs={clock.ElapsedMilliseconds - testStart}");
        foreach (var test in tests) Record("PASS " + (string?)test.Attribute("name"));
    }

    private static void RestrictHostConfig(CreateContainerParameters p, string network)
    {
        var host = p.HostConfig ?? throw new InvalidOperationException("Docker host configuration missing.");
        host.NetworkMode = network;
        host.PublishAllPorts = false;
        host.PortBindings = new Dictionary<string, IList<PortBinding>>();
        host.DNS = new List<string> { "127.0.0.1" };
    }

    private async Task<IPAddress[]> InspectNetworkAsync(INetwork network, (IContainer Container, string Image) sql,
        (IContainer Container, string Image) redis, CancellationToken ct)
    {
        using var networkJson = JsonDocument.Parse(await DockerAsync(ct, "network", "inspect", "--format", "{{json .}}", network.Name));
        var net = networkJson.RootElement;
        Require(net.GetProperty("Internal").GetBoolean() && !net.GetProperty("EnableIPv6").GetBoolean() &&
            net.GetProperty("Driver").GetString() == "bridge" && net.GetProperty("Name").GetString() == network.Name, "Unexpected internal bridge configuration.");
        string networkId = net.GetProperty("Id").GetString()!;
        var subnet = net.GetProperty("IPAM").GetProperty("Config").EnumerateArray().Single();
        var range = IPNetwork.Parse(subnet.GetProperty("Subnet").GetString()!);
        var members = net.GetProperty("Containers").EnumerateObject().ToDictionary(x => x.Name, x => x.Value);
        Require(members.Count == 2 && members.ContainsKey(sql.Container.Id) && members.ContainsKey(redis.Container.Id), "Internal bridge membership differs from the two fixture containers.");

        async Task<IPAddress> Inspect((IContainer Container, string Image) fixture)
        {
            string id = fixture.Container.Id;
            string image = (await DockerAsync(ct, "inspect", "--format", "{{.Config.Image}}", id)).Trim();
            Require(image == fixture.Image || fixture.Image == RedisImage && image == RedisImage.Replace("docker.io/library/", "", StringComparison.Ordinal), "Unexpected container image reference.");
            string mode = (await DockerAsync(ct, "inspect", "--format", "{{.HostConfig.NetworkMode}}", id)).Trim();
            Require(mode == network.Name || mode == networkId, "Docker HostConfig does not name expected bridge.");
            Require((await DockerAsync(ct, "inspect", "--format", "{{.HostConfig.PublishAllPorts}}", id)).Trim() == "false", "PublishAllPorts enabled.");
            using var bindings = JsonDocument.Parse(await DockerAsync(ct, "inspect", "--format", "{{json .HostConfig.PortBindings}}", id));
            Require(bindings.RootElement.ValueKind == JsonValueKind.Null ||
                bindings.RootElement.ValueKind == JsonValueKind.Object && !bindings.RootElement.EnumerateObject().Any(), "Host port binding exists.");
            using var ports = JsonDocument.Parse(await DockerAsync(ct, "inspect", "--format", "{{json .NetworkSettings.Ports}}", id));
            Require(ports.RootElement.ValueKind == JsonValueKind.Null ||
                ports.RootElement.ValueKind == JsonValueKind.Object && ports.RootElement.EnumerateObject().All(p => p.Value.ValueKind == JsonValueKind.Null ||
                    p.Value.ValueKind == JsonValueKind.Array && p.Value.GetArrayLength() == 0), "Actual published port exists.");
            Require(string.IsNullOrWhiteSpace(await DockerAsync(ct, "port", id)), "Docker port mapping exists.");
            using var dns = JsonDocument.Parse(await DockerAsync(ct, "inspect", "--format", "{{json .HostConfig.Dns}}", id));
            Require(dns.RootElement.EnumerateArray().Single().GetString() == "127.0.0.1", "Unexpected external DNS configuration.");
            using var endpoints = JsonDocument.Parse(await DockerAsync(ct, "inspect", "--format", "{{json .NetworkSettings.Networks}}", id));
            var endpointEntry = endpoints.RootElement.EnumerateObject().Single();
            var ep = endpointEntry.Value;
            Require(endpointEntry.Name == network.Name && ep.GetProperty("NetworkID").GetString() == networkId &&
                ep.GetProperty("Gateway").GetString() == "" && ep.GetProperty("GlobalIPv6Address").GetString() == "" &&
                ep.GetProperty("IPv6Gateway").GetString() == "", "Unexpected network/gateway/IPv6 endpoint.");
            var ip = IPAddress.Parse(ep.GetProperty("IPAddress").GetString()!);
            byte[] b = ip.GetAddressBytes();
            int prefix = ep.GetProperty("IPPrefixLen").GetInt32();
            Require(ip.AddressFamily == AddressFamily.InterNetwork &&
                (b[0] == 10 || b[0] == 172 && b[1] >= 16 && b[1] <= 31 || b[0] == 192 && b[1] == 168) &&
                prefix == range.PrefixLength && range.Contains(ip), "Endpoint is not private IPv4 in the verified subnet.");
            var member = members[id];
            Require(member.GetProperty("IPv4Address").GetString() == $"{ip}/{prefix}" && member.GetProperty("IPv6Address").GetString() == "" &&
                member.GetProperty("EndpointID").GetString() == ep.GetProperty("EndpointID").GetString(), "Endpoint membership mismatch.");
            string routes = await ExecAsync(fixture.Container, ct, "cat", "/proc/net/route");
            var rows = routes.Split('\n', StringSplitOptions.RemoveEmptyEntries).Skip(1)
                .Select(line => line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToArray();
            Require(rows.Length > 0 && rows.All(row => row.Length >= 4 && row[1] != "00000000" && row[2] == "00000000"), "External/default route or gateway exists.");
            return ip;
        }
        var a = await Inspect(sql);
        var b = await Inspect(redis);
        Require(!a.Equals(b), "SQL and Redis endpoints must differ.");
        Record("TC445 ISOLATION PASS internal bridge, exactly two private IPv4 endpoints, zero published ports/IPv6/default route, loopback-only DNS");
        return [a, b];
    }

    private string SqlConnectionString(IPAddress address, string database)
    {
        Require(database == "master" || database == Database, "Unexpected database.");
        var cs = new SqlConnectionStringBuilder
        {
            DataSource = $"tcp:{address},1433",
            InitialCatalog = database,
            UserID = "sa", Password = _sqlPassword, TrustServerCertificate = true,
            ConnectTimeout = 5, Pooling = false, ApplicationName = "Arquitectura TC445 disposable"
        };
        cs["Encrypt"] = true;
        cs["Command Timeout"] = 15;
        return cs.ConnectionString;
    }

    private async Task PublishAsync(string connectionString, CancellationToken ct)
    {
        var c = new SqlConnectionStringBuilder(connectionString);
        Require(c.InitialCatalog == Database, "Refusing unexpected publish database.");
        c.Remove("Command Timeout"); // deployment has its own bounded process deadline
        string dotnet = Path.Combine(_tool, "runtime", "dotnet"), tool = Path.Combine(_tool, "tool", "sqlpackage.dll");
        string version = (await ProcessAsync(dotnet, [tool, "/Version"], ct)).Trim();
        Require(Regex.IsMatch(version, @"^170\.6\.60(\.2)?$"), "Unexpected SqlPackage version.");
        string report = Path.Combine(_evidence, "fresh-report.xml"), script = Path.Combine(_evidence, "fresh-script.sql");
        // DeployReport resolves DACPAC references adjacent to the source file.
        // Copy the same build bytes into the private verified-reference directory;
        // never publish the licensed system reference as an artifact.
        string referenceRoot = Path.Combine(_tool, "references");
        string source = Path.Combine(referenceRoot, "Arquitectura.Database.dacpac");
        File.Copy(_dacpac, source, overwrite: false);
        Require(Hash(source) == _expectedSha.ToLowerInvariant(), "Copied source DACPAC mismatch.");
        Record("TC445 exact SSDT SQL160 master system reference verified; candidate DACPAC unchanged");
        string[] common = [tool, "/SourceFile:" + source, "/TargetConnectionString:" + c.ConnectionString,
            "/p:BlockOnPossibleDataLoss=true", "/p:AllowTableRecreation=false", "/p:DropObjectsNotInSource=false",
            "/p:AllowIncompatiblePlatform=false", "/p:VerifyDeployment=true"];
        await ProcessAsync(dotnet, [.. common, "/Action:DeployReport", "/OutputPath:" + report], ct);
        await ProcessAsync(dotnet, [.. common, "/Action:Script", "/OutputPath:" + script], ct);
        foreach (var path in new[] { report, script })
        {
            string text = File.ReadAllText(path);
            if (!string.Equals(text, Redact(text), StringComparison.Ordinal))
            {
                File.Delete(path);
                throw new InvalidOperationException("Unexpected credential in deployment output; removed.");
            }
        }
        var model = XDocument.Load(report);
        var operations = model.Descendants().Where(x => x.Name.LocalName == "Operation").ToArray();
        Require(operations.Length > 0 && operations.All(x => (string?)x.Attribute("Name") == "Create") &&
            !model.Descendants().Any(x => x.Name.LocalName == "Alert"), "Unsafe or unexpected fresh deploy report.");
        await ProcessAsync(dotnet, [.. common, "/Action:Publish"], ct);
        Record($"TC445 SAFE FRESH DACPAC PUBLISH PASS operations={operations.Sum(x => x.Elements().Count())}");
    }

    private Dictionary<string,string> ChildEnvironment(string sql, string redis, string documents)
    {
        var result = new Dictionary<string,string>(StringComparer.Ordinal);
        // Only runtime/shell paths, locale and CI metadata; no inherited application
        // configuration, tokens, developer secrets or external telemetry endpoints.
        foreach (var key in new[] { "PATH", "HOME", "USER", "LOGNAME", "DOTNET_ROOT", "DOTNET_CLI_HOME", "TMPDIR", "LANG", "LC_ALL", "CI" })
            if (Environment.GetEnvironmentVariable(key) is { } value) result[key] = value;
        result["ConnectionStrings__DefaultConnection"] = sql;
        result["Redis__Connection"] = redis;
        result["Jwt__Key"] = _jwt;
        result["RUN_LIVE_INTEGRATION"] = "1";
        result["RUN_AUTH_INTEGRATION"] = "1";
        result["ASPNETCORE_ENVIRONMENT"] = "Development";
        result["Deployment__RequireSecureSettings"] = "false";
        result["Documents__Storage__RootDirectory"] = documents;
        result["Notifications__Email__Enabled"] = "false";
        result["Notifications__Email__Host"] = "";
        result["Seq__Url"] = "";
        result["OTEL_EXPORTER_OTLP_ENDPOINT"] = "";
        result["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
        result["TESTINGPLATFORM_TELEMETRY_OPTOUT"] = "1";
        foreach (var suffix in new[] { "", "auth__", "read__", "write__", "export__" })
            result["RateLimiting__" + suffix + "PermitLimit"] = "10000";
        return result;
    }

    private async Task<string> ExecAsync(IContainer container, CancellationToken ct, params string[] args)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromMinutes(4));
        var result = await container.ExecAsync(args, deadline.Token);
        if (result.ExitCode != 0) throw new InvalidOperationException($"Fixture command failed ({result.ExitCode}): " + Redact(result.Stderr + result.Stdout));
        return Redact(result.Stdout);
    }

    private Task<string> DockerAsync(CancellationToken ct, params string[] args) => ProcessAsync("docker", args, ct);

    private async Task<string> ProcessAsync(string executable, string[] args, CancellationToken ct, Dictionary<string,string>? env = null)
    {
        var start = new ProcessStartInfo(executable) { WorkingDirectory = _source, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (string arg in args) start.ArgumentList.Add(arg);
        if (env is not null)
        {
            start.Environment.Clear();
            foreach (var value in env) start.Environment[value.Key] = value.Value;
        }
        else
        {
            if (executable == Path.Combine(_tool, "runtime", "dotnet"))
            {
                start.Environment["DOTNET_ROOT"] = Path.Combine(_tool, "runtime");
                start.Environment["DOTNET_CLI_HOME"] = _tool;
            }
            start.Environment["DACFX_TELEMETRY_OPTOUT"] = "1";
            start.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
        }
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Fixture process failed to start.");
        Task<string> stdout = process.StandardOutput.ReadToEndAsync(), stderr = process.StandardError.ReadToEndAsync();
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromMinutes(5));
        try { await process.WaitForExitAsync(deadline.Token); }
        catch (OperationCanceledException)
        {
            if (!process.HasExited) { process.Kill(entireProcessTree: true); await process.WaitForExitAsync(CancellationToken.None); }
            throw;
        }
        string output = Redact(await stdout), error = Redact(await stderr);
        if (process.ExitCode != 0)
        {
            if (env is not null) File.WriteAllText(Path.Combine(_evidence, "child-failure.log"), output + Environment.NewLine + error);
            throw new InvalidOperationException($"Fixture command {Path.GetFileName(executable)} failed ({process.ExitCode}): {error}\n{output}");
        }
        return output;
    }

    private void Record(string message)
    {
        string safe = Redact(message);
        Console.WriteLine(safe);
        File.AppendAllText(Path.Combine(_evidence, "fixture-checks.txt"), safe + Environment.NewLine);
    }
    private void SanitizeResults()
    {
        string results = Path.Combine(_evidence, "results");
        if (!Directory.Exists(results)) return;
        foreach (var file in Directory.EnumerateFiles(results, "*.xml", SearchOption.AllDirectories))
        {
            string original = File.ReadAllText(file);
            string safe = Redact(original);
            if (!string.Equals(original, safe, StringComparison.Ordinal)) File.WriteAllText(file, safe);
        }
    }

    private string Redact(string s)
    {
        string safe = s.Replace(_sqlPassword, "[MASKED]", StringComparison.Ordinal)
            .Replace(_redisPassword, "[MASKED]", StringComparison.Ordinal).Replace(_jwt, "[MASKED]", StringComparison.Ordinal);
        return Regex.Replace(safe, @"\beyJ[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+\b", "[MASKED-JWT]");
    }
    private static string StripAnsi(string text) => Regex.Replace(text, @"\x1b\[[0-9;]*m", "");
    private static void Require(bool ok, string message) { if (!ok) throw new InvalidOperationException(message); }
    private static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
    private static string AbsoluteDirectory(string name)
    {
        string path = Environment.GetEnvironmentVariable(name) ?? "";
        Require(Path.IsPathFullyQualified(path) && Directory.Exists(path), name + " must be an existing absolute directory.");
        return path;
    }
    private static string AbsoluteFile(string name)
    {
        string path = Environment.GetEnvironmentVariable(name) ?? "";
        Require(Path.IsPathFullyQualified(path) && File.Exists(path), name + " must be an existing absolute file.");
        return path;
    }
}
