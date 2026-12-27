#:property PublishAot=false
// Dependency-free evidence reducer for private k6 Point output. No HTTP payloads or arbitrary tags.
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;
if (args.Length != 3) throw new ArgumentException("Expected private raw k6 stream, safe summary and artifact prefix");
new WeatherTimeSeries(args[0], args[1], args[2]).Build();

sealed class WeatherTimeSeries(string raw, string summaryPath, string prefix)
{
    private static readonly HashSet<string> Endpoints = """
        fixture-login grid-definition fixture-grid-definition anonymous-denied tenant-allowed tenant-denied
        weather-page grid-sorted grid-filtered weather-page-mixed grid-filtered-mixed mixed-create
        mixed-fresh-initial mixed-update mixed-fresh-cleanup mixed-delete mixed-fresh-missing
        cas-create cas-contender cas-fresh-cleanup cas-delete cas-fresh-missing lab-idempotency-create
        lab-idempotency-submit lab-idempotency-replay lab-idempotency-history lab-idempotency-denied
        """.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);
    private static readonly HashSet<string> Counters = """
        lab_rate_limited lab_unexpected_response lab_transport_errors lab_client_timeouts
        lab_response_4xx_unexpected lab_response_5xx lab_sql_timeout_response lab_sql_deadlock_response
        lab_http_200 lab_invalid_payload lab_http_client_timeout lab_http_transport_other
        lab_database_timeout_http lab_database_deadlock_http lab_expected_rowversion_conflicts
        lab_read_cycles_completed lab_reads_observing_transient_rows lab_writer_cycles_completed
        lab_cas_cycles_completed lab_weather_fixtures_cleaned lab_idempotency_replay_verified
        """.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);
    private static readonly HashSet<string> Scenarios = ["setup", "teardown", "read", "write", "cas", "replay"];
    private static readonly string[] Primary = ["weather-page", "grid-sorted", "grid-filtered", "weather-page-mixed",
        "grid-filtered-mixed", "mixed-update", "cas-contender"];
    private static readonly string[] XeMetrics = ["xe_deadlock", "xe_error_1205", "xe_error_1222", "xe_attention"];
    private string Out(string suffix) => prefix + suffix;
    private static string Tag(JsonElement tags, string name) =>
        tags.ValueKind == JsonValueKind.Object && tags.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? "" : "";
    private static double Epoch(string value) =>
        (DateTimeOffset.Parse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal) - DateTimeOffset.UnixEpoch).TotalSeconds;
    private static double Finite(double value) => double.IsFinite(value) && value >= 0
        ? value : throw new InvalidDataException("Nonfinite/negative numeric metric");
    private static double Num(string value) => Finite(double.Parse(value, CultureInfo.InvariantCulture));
    private static double Quantile(double[] sorted, double p)
    {
        var index = (sorted.Length - 1) * p;
        var low = (int)Math.Floor(index);
        return sorted[low] + (sorted[(int)Math.Ceiling(index)] - sorted[low]) * (index - low);
    }
    private static void Row(TextWriter writer, params object?[] fields) =>
        writer.WriteLine(string.Join(',', fields.Select(x => Convert.ToString(x, CultureInfo.InvariantCulture) ?? "")));
    private static void Add(Dictionary<string,List<(double X,double Y)>> traces, string name, double x, double y)
    {
        if (!traces.TryGetValue(name, out var values)) traces[name] = values = [];
        values.Add((x,y));
    }

    public void Build()
    {
        using var summary = JsonDocument.Parse(File.ReadAllText(summaryPath));
        var root = summary.RootElement;
        var mode = root.GetProperty("profile").GetString();
        if (mode is not ("soak-long" or "mixed-long" or "mixed")) throw new InvalidDataException("Not a series-enabled profile");
        var rows = root.GetProperty("rows").GetInt32();
        var start = double.Parse(File.ReadAllText(Out("-launch-epoch.txt")), CultureInfo.InvariantCulture);
        var width = mode == "mixed" ? 10 : 60;
        var buckets = new SortedDictionary<(int Window, string Scenario, string Name), List<(double Duration,string Expected)>>();
        var counters = new SortedDictionary<(int Window,string Scenario,string Metric),double>();
        long requestCount = 0, customCount = 0;
        double requestLast = 0;
        using (var requests = File.CreateText(Out("-requests-raw.csv")))
        using (var custom = File.CreateText(Out("-counters-raw.csv")))
        {
            requests.WriteLine("elapsed_s,scenario,endpoint,status,expected_response,error_code,duration_ms");
            custom.WriteLine("elapsed_s,scenario,endpoint,metric,value");
            foreach (var line in File.ReadLines(raw))
            {
                using var record = JsonDocument.Parse(line);
                var item = record.RootElement;
                if (item.GetProperty("type").GetString() != "Point") continue;
                var metric = item.GetProperty("metric").GetString()!;
                if (metric != "http_req_duration" && !Counters.Contains(metric)) continue;
                var data = item.GetProperty("data");
                var tags = data.TryGetProperty("tags", out var tagValue) ? tagValue : default;
                var elapsed = Epoch(data.GetProperty("time").GetString()!) - start;
                if (elapsed < -0.5 || elapsed > 1120) throw new InvalidDataException("Timestamp outside bounded experiment");
                elapsed = Math.Max(0, elapsed);
                var value = Finite(data.GetProperty("value").GetDouble());
                var scenario = Tag(tags, "scenario");
                if (scenario.Length == 0) scenario = "setup";
                if (!Scenarios.Contains(scenario)) throw new InvalidDataException("Unexpected scenario in allowlisted sample");
                var name = Tag(tags,"name");
                var window = (int)(elapsed / width);
                if (metric == "http_req_duration")
                {
                    if (!Endpoints.Contains(name)) throw new InvalidDataException("Unknown request endpoint: refusing raw metrics");
                    var status = Tag(tags,"status");
                    if (status.Length == 0) status = "0";
                    var error = Tag(tags,"error_code");
                    var expected = Tag(tags,"expected_response");
                    if (!Regex.IsMatch(status, @"^\d{1,3}$") || (error.Length > 0 && !Regex.IsMatch(error, @"^\d{1,5}$"))
                        || expected is not ("true" or "false" or "")) throw new InvalidDataException("Invalid HTTP categorical sample");
                    Row(requests, elapsed.ToString("F6"), scenario, name, status, expected, error, value);
                    requestCount++;
                    requestLast = Math.Max(requestLast,elapsed);
                    if (scenario is not ("setup" or "teardown"))
                    {
                        if (!buckets.TryGetValue((window,scenario,name),out var samples)) buckets[(window,scenario,name)] = samples = [];
                        samples.Add((value,expected));
                    }
                }
                else
                {
                    Row(custom, elapsed.ToString("F6"), scenario, Endpoints.Contains(name) ? name : "", metric, value);
                    var key = (window,scenario,metric);
                    counters[key] = counters.GetValueOrDefault(key)+value;
                    customCount++;
                }
            }
        }
        var metrics = root.GetProperty("metrics");
        var expectedRequests = metrics.GetProperty("http_req_duration").GetProperty("values").GetProperty("count").GetInt64();
        var totalRequests = metrics.GetProperty("http_reqs").GetProperty("values").GetProperty("count").GetInt64();
        if (requestCount != expectedRequests || requestCount != totalRequests || buckets.Count == 0)
            throw new InvalidDataException($"Raw request count {requestCount} differs from safe summary {expectedRequests}/{totalRequests}");
        var duration = Math.Max(requestLast,root.GetProperty("durationMs").GetDouble()/1000);
        Dictionary<string,List<(double X,double Y)>> p95Traces = [], throughput = [];
        using (var file = File.CreateText(Out("-windows.csv")))
        {
            file.WriteLine("window_start_s,window_end_s,window_seconds,scenario,endpoint,samples,p50_ms,p95_ms,p99_ms,max_ms,rps_window,unexpected_response,unknown_expected_response");
            foreach (var (key,samples) in buckets)
            {
                var a = key.Window * width;
                var b = Math.Min((key.Window+1)*width,duration);
                var span = b-a;
                if (span <= 0) throw new InvalidDataException("Invalid completion window");
                var values = samples.Select(v=>v.Duration).Order().ToArray();
                var p50=Quantile(values,.5); var p95=Quantile(values,.95); var p99=Quantile(values,.99);
                var rate=values.Length/span;
                Row(file,a,b.ToString("F6"),span.ToString("F6"),key.Scenario,key.Name,values.Length,p50,p95,p99,values[^1],rate,
                    samples.Count(v=>v.Expected=="false"),samples.Count(v=>v.Expected.Length==0));
                if (Primary.Contains(key.Name))
                {
                    Add(p95Traces,key.Name,a+span/2,p95);
                    Add(throughput,key.Name,a+span/2,rate);
                }
            }
        }
        using (var file = File.CreateText(Out("-counter-windows.csv")))
        {
            file.WriteLine("window_start_s,scenario,metric,sum");
            foreach (var (key,value) in counters) Row(file,key.Window*width,key.Scenario,key.Metric,value);
        }
        var resources = Resources(start);
        Graph(Out("-trend.svg"), $"{mode} · {rows:N0} rows · actual observations",
            ("Per-endpoint observed window p95 (ms)",p95Traces),
            ("Per-endpoint observed window requests/s",throughput),
            ("Host available disk / memory (GiB)",resources.DiskMem),
            ("CPU utilisation (%)",resources.Cpu),
            ("SQL container memory (MiB)",resources.SqlMem),
            ("Blocked DB requests at sample instants",resources.Blocked));
        var sql = SqlSeries(start);
        var xe = Xe();
        var report = new {profile=mode,rows,windowSeconds=width,rawHttpSamples=requestCount,rawCounterSamples=customCount,
            workloadSamples=buckets.Values.Sum(v=>v.Count),resourceSamples=resources.Count,observedDurationSeconds=duration,
            sql,xe=new {xe.before,xe.after,xe.unexpectedContention},windowRateDefinition="completion samples / wall-clock window, clipped at final duration; setup excluded; not a fixed phase RPS",
            p99Caution="low counts not robust; actual observed samples only"};
        var json=JsonSerializer.Serialize(report,new JsonSerializerOptions {WriteIndented=true});
        File.WriteAllText(Out("-series-summary.json"),json+"\n");
        Console.WriteLine(JsonSerializer.Serialize(report));
        if (xe.unexpectedContention) throw new InvalidDataException("Unexpected SQL deadlock/lock timeout recorded in normal workload");
    }

    private (int Count,Dictionary<string,List<(double X,double Y)>> DiskMem,Dictionary<string,List<(double X,double Y)>> Cpu,
        Dictionary<string,List<(double X,double Y)>> SqlMem,Dictionary<string,List<(double X,double Y)>> Blocked) Resources(double start)
    {
        Dictionary<string,List<(double X,double Y)>> diskMem=[],cpu=[],sqlMem=[],blocked=[];
        double[]? previous=null;
        int count=0;
        using var file=File.CreateText(Out("-resources.csv"));
        file.WriteLine("elapsed_s,disk_available_kib,host_mem_available_kib,host_cpu_busy_pct,sql_cpu_pct,sql_mem_mib,blocked_db_requests");
        if (File.Exists(Out("-resources.txt")))
        foreach(var line in File.ReadLines(Out("-resources.txt")))
        {
            var p=line.Split('|');
            if(p.Length!=13) continue;
            var x=Math.Max(0,Epoch(p[0])-start);
            var d=Num(p[1]);var m=Num(p[2]);var ticks=p[3..10].Select(Num).ToArray();
            double? busy=null;
            if(previous is not null)
            {
                var delta=ticks.Zip(previous,(a,b)=>a-b).ToArray();
                if(delta.Min()>=0&&delta.Sum()>0) {busy=100*(delta.Sum()-delta[3]-delta[4])/delta.Sum();Add(cpu,"host busy",x,busy.Value);}
            }
            previous=ticks;
            double? sqlCpu=Regex.IsMatch(p[10],@"^[0-9.]+%$")?Num(p[10].TrimEnd('%')):null;
            var match=Regex.Match(p[11],@"^([0-9.]+)([KMG]iB) / ");
            double? memory=match.Success?Num(match.Groups[1].Value)*(match.Groups[2].Value switch {"KiB"=>1d/1024,"MiB"=>1,"GiB"=>1024,_=>throw new InvalidDataException()}):null;
            int? block=int.TryParse(p[12],out var n)&&n>=0?n:null;
            Row(file,x.ToString("F3"),d,m,busy,sqlCpu,memory,block);
            Add(diskMem,"disk",x,d/1024/1024);Add(diskMem,"host memory",x,m/1024/1024);
            if(sqlCpu.HasValue) Add(cpu,"SQL",x,sqlCpu.Value);
            if(memory.HasValue) Add(sqlMem,"SQL memory",x,memory.Value);
            if(block.HasValue) Add(blocked,"blocked",x,block.Value);
            count++;
        }
        if(count==0) throw new InvalidDataException("Missing actual resource sample");
        return(count,diskMem,cpu,sqlMem,blocked);
    }

    private object SqlSeries(double start)
    {
        var paths=new[]{Out("-before.txt")}.Concat(Directory.GetFiles(Path.GetDirectoryName(Path.GetFullPath(prefix))!,
            Path.GetFileName(prefix)+"-window-*-sql.txt").Order()).Append(Out("-after.txt"));
        List<(string Name,double Elapsed,Dictionary<(string Kind,string Identifier,string Type),long[]> Entries)> snapshots=[];
        List<string> unavailable=[];
        foreach(var path in paths)
        {
            double? ts=null;Dictionary<(string,string,string),long[]> entries=[];
            if(File.Exists(path)) foreach(var line in File.ReadLines(path))
            {
                var p=line.Trim().Split('|');
                if(p[0]=="utc") ts=Epoch(p[1])-start;
                else if(p[0]=="wait") entries[("wait",p[1],"")]=p[2..5].Select(long.Parse).ToArray();
                else if(p[0] is "io" or "tempdb_io") entries[(p[0],p[1],p[2])]=p[3..10].Select(long.Parse).ToArray();
            }
            if(ts.HasValue&&entries.Count>0) snapshots.Add((Path.GetFileName(path),ts.Value,entries));
            else unavailable.Add(Path.GetFileName(path));
        }
        Dictionary<string,List<(double X,double Y)>> ioTraces=[],waitTraces=[];
        using(var io=File.CreateText(Out("-sql-io-windows.csv")))
        using(var wait=File.CreateText(Out("-sql-wait-windows.csv")))
        {
            io.WriteLine("start_elapsed_s,end_elapsed_s,seconds,database,file_id,file_type,reads,read_bytes,read_stall_ms,writes,write_bytes,write_stall_ms,size_bytes");
            wait.WriteLine("start_elapsed_s,end_elapsed_s,seconds,wait_type,tasks,wait_ms,signal_ms");
            foreach(var (previous,now) in snapshots.Zip(snapshots.Skip(1)))
            {
                var a=previous.Elapsed;var b=now.Elapsed;
                if(b<=a) throw new InvalidDataException("Non-increasing SQL snapshot time");
                Dictionary<string,double> windowIo=[],windowWait=[];
                foreach(var (key,old) in previous.Entries.OrderBy(kv=>kv.Key))
                {
                    if(!now.Entries.TryGetValue(key,out var current))continue;
                    var delta=current.Zip(old,(v,o)=>v-o).Take(current.Length-(key.Kind=="wait"?0:1)).ToArray();
                    if(delta.Any(v=>v<0)) throw new InvalidDataException("SQL cumulative counter reset");
                    if(key.Kind=="wait")
                    {
                        Row(wait,a,b,b-a,key.Identifier,delta[0],delta[1],delta[2]);
                        var family=key.Identifier.StartsWith("LCK_M_")?"LCK_M":key.Identifier.StartsWith("PAGEIOLATCH_")?"PAGEIOLATCH":key.Identifier;
                        windowWait[family]=windowWait.GetValueOrDefault(family)+delta[1]/1000d;
                    }
                    else
                    {
                        Row(io,a,b,b-a,key.Kind,key.Identifier,key.Type,delta[0],delta[1],delta[2],delta[3],delta[4],delta[5],current[^1]);
                        var name=key.Kind+" "+key.Type;
                        windowIo[name]=windowIo.GetValueOrDefault(name)+delta[4]/1024d/1024d;
                    }
                }
                foreach(var (name,value) in windowIo)Add(ioTraces,name,Math.Max(0,b),value);
                foreach(var (name,value) in windowWait)Add(waitTraces,name,Math.Max(0,b),value);
            }
        }
        Graph(Out("-sql-trend.svg"),"SQL cumulative-counter interval deltas",
            ("Writes per sampled interval (MiB; varying duration)",ioTraces),
            ("Selected instance wait seconds per interval (not wall time)",waitTraces.OrderByDescending(kv=>kv.Value.Sum(x=>x.Y)).Take(7).ToDictionary()));
        if(snapshots.Count==0||snapshots[0].Name!=Path.GetFileName(Out("-before.txt"))||snapshots[^1].Name!=Path.GetFileName(Out("-after.txt")))
            throw new InvalidDataException("Required before/after SQL telemetry unavailable");
        return new {availableSnapshots=snapshots.Count,unavailableSnapshots=unavailable};
    }

    private (Dictionary<string,long> before,Dictionary<string,long> after,bool unexpectedContention) Xe()
    {
        Dictionary<string,long> Read(string phase)
        {
            var rows=File.ReadLines(Out("-"+phase+"-xe.txt")).Select(l=>l.Trim().Split('|'))
                .Where(p=>p[0] is "xe_session" or "xe_ring" || XeMetrics.Contains(p[0])).ToDictionary(p=>p[0],p=>p[1..]);
            if(!rows.TryGetValue("xe_session",out var session)||session.Length!=2||session.Any(v=>v!="0")
                ||!rows.TryGetValue("xe_ring",out var ring)||ring.Length!=4||ring[2]!="0"||ring[3]!="0"||ring[0]!=ring[1])
                throw new InvalidDataException("XE capture unavailable, dropped, truncated or incomplete");
            return XeMetrics.ToDictionary(k=>k,k=>rows.TryGetValue(k,out var v)&&v.Length==1&&long.TryParse(v[0],out var n)&&n>=0?n:
                throw new InvalidDataException("Missing XE counter"));
        }
        var before=Read("before");var after=Read("after");
        return(before,after,XeMetrics.Take(3).Any(k=>after[k]>before[k]));
    }

    private static void Graph(string path,string title,params (string Label,Dictionary<string,List<(double X,double Y)>> Traces)[] panels)
    {
        const int width=980,panelHeight=210;
        var colours=new[]{"#156b72","#194a9b","#9b4a1b","#7956a6","#17823b","#bb2854","#495766"};
        var height=60+panels.Length*panelHeight;
        StringBuilder svg=new();
        svg.AppendLine($"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{width}\" height=\"{height}\" viewBox=\"0 0 {width} {height}\">");
        svg.AppendLine("<rect width=\"100%\" height=\"100%\" fill=\"#fff\"/>");
        svg.AppendLine($"<text x=\"24\" y=\"34\" font-family=\"sans-serif\" font-size=\"21\" font-weight=\"bold\">{WebUtility.HtmlEncode(title)}</text>");
        for(int i=0;i<panels.Length;i++)
        {
            var (label,traces)=panels[i];var top=58+i*panelHeight;
            var points=traces.Values.SelectMany(v=>v).ToArray();
            if(points.Length==0){svg.AppendLine($"<text x=\"24\" y=\"{top+40}\">{WebUtility.HtmlEncode(label)}: unavailable</text>");continue;}
            var xmax=Math.Max(1,points.Max(v=>v.X));var ymax=Math.Max(1,points.Max(v=>v.Y));
            double left=70,right=930,up=top+40,down=top+155;
            svg.AppendLine($"<text x=\"24\" y=\"{top+16}\" font-size=\"15\" font-family=\"sans-serif\">{WebUtility.HtmlEncode(label)}</text>");
            for(int n=0;n<5;n++)
            {
                var x=left+(right-left)*n/4;var y=down-(down-up)*n/4;
                svg.AppendLine($"<line x1=\"{left}\" y1=\"{y:F1}\" x2=\"{right}\" y2=\"{y:F1}\" stroke=\"#e1e9ed\"/>");
                svg.AppendLine($"<text x=\"6\" y=\"{y+4:F1}\" font-size=\"10\">{ymax*n/4:F2}</text>");
                svg.AppendLine($"<text x=\"{x-9:F1}\" y=\"{down+15}\" font-size=\"10\">{xmax*n/4:F0}s</text>");
            }
            var j=0;
            foreach(var (name,series) in traces)
            {
                var colour=colours[j%colours.Length];var lx=left+(j%4)*220;var ly=top+31+(j/4)*12;j++;
                svg.AppendLine($"<text x=\"{lx}\" y=\"{ly}\" fill=\"{colour}\" font-size=\"10\">{WebUtility.HtmlEncode(name)}</text>");
                foreach(var (x,y) in series)
                    svg.AppendLine($"<circle cx=\"{left+(right-left)*x/xmax:F2}\" cy=\"{down-(down-up)*y/ymax:F2}\" r=\"2.6\" fill=\"{colour}\"/>");
            }
        }
        svg.AppendLine("</svg>");File.WriteAllText(path,svg.ToString());
    }
}
