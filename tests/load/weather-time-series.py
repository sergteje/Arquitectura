"""Build only allowlisted numeric/categorical evidence from private k6 Point output.

UTC completions relative to wall-clock launch. Fixed 60s windows (10s for short
mixed); rates use actual elapsed window clipped at last observed point. Setup
is not included in workload window counts. No arbitrary tags or bodies survive.
"""
import csv
import json
import math
import re
import sys
from collections import defaultdict
from datetime import datetime, timezone
from html import escape
from pathlib import Path

ENDPOINTS = frozenset("""
fixture-login grid-definition fixture-grid-definition anonymous-denied tenant-allowed tenant-denied
weather-page grid-sorted grid-filtered weather-page-mixed grid-filtered-mixed mixed-create
mixed-fresh-initial mixed-update mixed-fresh-cleanup mixed-delete mixed-fresh-missing
cas-create cas-contender cas-fresh-cleanup cas-delete cas-fresh-missing lab-idempotency-create
lab-idempotency-submit lab-idempotency-replay lab-idempotency-history lab-idempotency-denied
""".split())
SCENARIOS = {'setup', 'teardown', 'read', 'write', 'cas', 'replay'}
COUNTERS = frozenset("""
lab_rate_limited lab_unexpected_response lab_transport_errors lab_client_timeouts
lab_response_4xx_unexpected lab_response_5xx lab_sql_timeout_response lab_sql_deadlock_response
lab_http_200 lab_invalid_payload lab_http_client_timeout lab_http_transport_other
lab_database_timeout_http lab_database_deadlock_http lab_expected_rowversion_conflicts
lab_read_cycles_completed lab_reads_observing_transient_rows lab_writer_cycles_completed
lab_cas_cycles_completed lab_weather_fixtures_cleaned lab_idempotency_replay_verified
""".split())
PRIMARY = ['weather-page', 'grid-sorted', 'grid-filtered', 'weather-page-mixed',
           'grid-filtered-mixed', 'mixed-update', 'cas-contender']


def percentile(values, p):
    """Same interpolated quantile convention as k6's Trend."""
    values = sorted(values)
    position = (len(values)-1)*p
    low, high = math.floor(position), math.ceil(position)
    return values[low]+(values[high]-values[low])*(position-low)


def finite(value):
    v = float(value)
    if not math.isfinite(v) or v < 0:
        raise ValueError('Nonfinite/negative numeric metric')
    return v


def epoch(value):
    parsed=datetime.fromisoformat(value.replace('Z', '+00:00'))
    return (parsed if parsed.tzinfo else parsed.replace(tzinfo=timezone.utc)).timestamp()


def safe_group(tags):
    # Unknown tags are never copied. k6 setup often lacks scenario.
    name = tags.get('name', '')
    if name not in ENDPOINTS:
        return None
    scenario = tags.get('scenario') or 'setup'
    if scenario not in SCENARIOS:
        raise ValueError('Unexpected scenario in allowlisted request')
    return scenario, name


def graph(path, title, panels):
    """Small deterministic SVG with actual observed points; gaps never filled."""
    width, panel_h = 980, 210
    colours = ['#156b72','#194a9b','#9b4a1b','#7956a6','#17823b','#bb2854','#495766']
    height = 60 + len(panels)*panel_h
    pieces = [f'<svg xmlns="http://www.w3.org/2000/svg" width="{width}" height="{height}" viewBox="0 0 {width} {height}">',
              '<rect width="100%" height="100%" fill="#fff"/>',
              f'<text x="24" y="34" font-family="sans-serif" font-size="21" font-weight="bold">{escape(title)}</text>']
    for i, (label, traces) in enumerate(panels):
        top=58+i*panel_h
        points=[(x,y) for points in traces.values() for x,y in points]
        if not points:
            pieces.append(f'<text x="24" y="{top+40}">{escape(label)}: unavailable</text>')
            continue
        x_max=max(1,max(x for x,_ in points)); y_max=max(1,max(y for _,y in points))
        left,right,up,down=70,930,top+40,top+155
        pieces.append(f'<text x="24" y="{top+16}" font-size="15" font-family="sans-serif">{escape(label)}</text>')
        for n in range(5):
            x=left+(right-left)*n/4; y=down-(down-up)*n/4
            pieces.extend([f'<line x1="{left}" y1="{y:.1f}" x2="{right}" y2="{y:.1f}" stroke="#e1e9ed"/>',
                           f'<text x="6" y="{y+4:.1f}" font-size="10">{y_max*n/4:.2f}</text>',
                           f'<text x="{x-9:.1f}" y="{down+15}" font-size="10">{x_max*n/4:.0f}s</text>'])
        for j,(name,series) in enumerate(traces.items()):
            colour=colours[j%len(colours)]
            lx=left+(j%4)*220; ly=top+31+(j//4)*12
            pieces.append(f'<text x="{lx}" y="{ly}" fill="{colour}" font-size="10">{escape(name)}</text>')
            for x,y in series:
                px=left+(right-left)*x/x_max; py=down-(down-up)*y/y_max
                pieces.append(f'<circle cx="{px:.2f}" cy="{py:.2f}" r="2.6" fill="{colour}"/>')
    pieces.append('</svg>')
    path.write_text('\n'.join(pieces),encoding='utf-8')


def sql_series(prefix, start):
    def out(suffix): return Path(str(prefix)+suffix)
    paths=[out('-before.txt'),*sorted(prefix.parent.glob(prefix.name+'-window-*-sql.txt')),out('-after.txt')]
    snapshots=[]
    unavailable=[]
    for path in paths:
        ts=None; metrics={}
        if not path.exists():
            unavailable.append(path.name);continue
        for line in path.read_text().splitlines():
            p=line.strip().split('|')
            if p[0]=='utc':
                ts=epoch(p[1])-start
            elif p[0]=='wait':
                metrics[('wait',p[1],'')]=tuple(int(v) for v in p[2:5])
            elif p[0] in {'io','tempdb_io'}:
                metrics[(p[0],p[1],p[2])]=tuple(int(v) for v in p[3:10])
        if ts is None or not metrics:
            unavailable.append(path.name);continue
        snapshots.append((path.name,ts,metrics))
    io_traces=defaultdict(list);wait_traces=defaultdict(list)
    with out('-sql-io-windows.csv').open('w',newline='') as io_f, out('-sql-wait-windows.csv').open('w',newline='') as wait_f:
        io=csv.writer(io_f);wait=csv.writer(wait_f)
        io.writerow(['start_elapsed_s','end_elapsed_s','seconds','database','file_id','file_type','reads','read_bytes','read_stall_ms','writes','write_bytes','write_stall_ms','size_bytes'])
        wait.writerow(['start_elapsed_s','end_elapsed_s','seconds','wait_type','tasks','wait_ms','signal_ms'])
        for (prev_name,a,prev),(name,b,now) in zip(snapshots,snapshots[1:]):
            if b<=a: raise ValueError('Non-increasing SQL snapshot time')
            window_io=defaultdict(float);window_wait=defaultdict(float)
            for key,old in sorted(prev.items()):
                if key not in now: continue
                new=now[key]
                kind,identifier,typ=key
                # File size is gauge, not a cumulative counter.
                n=len(new)-(kind!='wait')
                delta=[new[i]-old[i] for i in range(n)]
                if any(v<0 for v in delta):
                    raise ValueError('SQL cumulative counter reset')
                if kind=='wait':
                    wait.writerow([a,b,b-a,identifier,*delta])
                    family='LCK_M' if identifier.startswith('LCK_M_') else 'PAGEIOLATCH' if identifier.startswith('PAGEIOLATCH_') else identifier
                    window_wait[family]+=delta[1]/1000
                else:
                    io.writerow([a,b,b-a,kind,identifier,typ,*delta,new[-1]])
                    window_io[kind+' '+typ]+=delta[4]/1024/1024
            x=max(0.,b)
            for key,value in window_io.items():io_traces[key].append((x,value))
            for key,value in window_wait.items():wait_traces[key].append((x,value))
    graph(out('-sql-trend.svg'),'SQL cumulative-counter interval deltas',[
        ('Writes per sampled interval (MiB; varying duration)',io_traces),
        ('Selected instance wait seconds per interval (not wall time)',dict(sorted(wait_traces.items(),key=lambda kv:-sum(v for _,v in kv[1]))[:7])),
    ])
    if not snapshots or snapshots[0][0]!=out('-before.txt').name or snapshots[-1][0]!=out('-after.txt').name:
        raise ValueError('Required before/after SQL telemetry unavailable')
    return {'availableSnapshots':len(snapshots),'unavailableSnapshots':unavailable}


def validate_xe(prefix):
    evidence={}
    for phase in ('before','after'):
        path=Path(str(prefix)+'-'+phase+'-xe.txt')
        rows={p[0]:p[1:] for l in path.read_text().splitlines() if (p:=l.strip().split('|'))[0] in
              {'xe_session','xe_ring','xe_deadlock','xe_error_1205','xe_error_1222','xe_attention'}}
        session=rows.get('xe_session',[])
        ring=rows.get('xe_ring',[])
        if len(session)!=2 or len(ring)!=4 or any(v!='0' for v in session) or ring[-2:]!=['0','0']:
            raise ValueError('XE capture unavailable, dropped or truncated')
        if ring[0]!=ring[1]:
            raise ValueError('XE ring event count differs from total processed')
        for metric in ('xe_deadlock','xe_error_1205','xe_error_1222','xe_attention'):
            if len(rows.get(metric,[]))!=1 or not rows[metric][0].isdigit():
                raise ValueError('Missing XE counter')
        evidence[phase]={metric:int(rows[metric][0]) for metric in
                         ('xe_deadlock','xe_error_1205','xe_error_1222','xe_attention')}
    # No induced deadlock/lock timeout in these normal workloads. Attention is cancellation, not timeout.
    evidence['unexpectedContention']=any(evidence['after'][k]>evidence['before'][k] for k in
                                         ('xe_deadlock','xe_error_1205','xe_error_1222'))
    return evidence


def build(raw, summary_path, prefix):
    summary=json.loads(summary_path.read_text())
    mode=summary['profile']
    if mode not in {'soak-long','mixed-long','mixed'}:
        raise ValueError('Not a series-enabled profile')
    start=float(Path(str(prefix)+'-launch-epoch.txt').read_text())
    width=10 if mode=='mixed' else 60
    buckets=defaultdict(list)
    counters=defaultdict(float)
    requests=0
    request_last=0.
    custom=0
    def output(suffix):
        return Path(str(prefix)+suffix)
    with raw.open() as stream, output('-requests-raw.csv').open('w',newline='') as req_file, \
         output('-counters-raw.csv').open('w',newline='') as counter_file:
        req=csv.writer(req_file)
        req.writerow(['elapsed_s','scenario','endpoint','status','expected_response','error_code','duration_ms'])
        counter=csv.writer(counter_file)
        counter.writerow(['elapsed_s','scenario','endpoint','metric','value'])
        for line in stream:
            record=json.loads(line)
            if record.get('type')!='Point':
                continue
            metric=record.get('metric')
            if metric!='http_req_duration' and metric not in COUNTERS:
                continue
            data=record['data']
            tags=data.get('tags',{})
            elapsed=epoch(data['time'])-start
            if elapsed < -0.5 or elapsed > 1120:
                raise ValueError('Timestamp outside bounded experiment')
            elapsed=max(0.,elapsed)
            value=finite(data['value'])
            group=safe_group(tags)
            if metric=='http_req_duration':
                if group is None:
                    raise ValueError('Unknown request endpoint: refusing raw metrics')
                scenario,name=group
                status=tags.get('status','0')
                err=tags.get('error_code','')
                expected=tags.get('expected_response','')
                if not re.fullmatch(r'\d{1,3}',status) or (err and not re.fullmatch(r'\d{1,5}',err)) or expected not in {'true','false',''}:
                    raise ValueError('Invalid HTTP categorical sample')
                req.writerow([f'{elapsed:.6f}',scenario,name,status,expected,err,value])
                requests+=1
                request_last=max(request_last,elapsed)
                if scenario not in {'setup','teardown'}:
                    buckets[(int(elapsed//width),scenario,name)].append((value,expected))
            else:
                scenario=tags.get('scenario') or 'setup'
                if scenario not in SCENARIOS:
                    raise ValueError('Unexpected custom counter scenario')
                name=group[1] if group else ''
                counter.writerow([f'{elapsed:.6f}',scenario,name,metric,value])
                counters[(int(elapsed//width),scenario,metric)]+=value
                custom+=1
    expected_requests=summary['metrics']['http_req_duration']['values']['count']
    total_reqs=summary['metrics']['http_reqs']['values']['count']
    if requests!=expected_requests or requests!=total_reqs or not buckets:
        raise ValueError(f'Raw request count {requests} differs from safe summary {expected_requests}/{total_reqs}')
    # k6 observed completion windows; launch includes setup/drain, not scenario start.
    duration=max(request_last,summary['durationMs']/1000)
    traces={name:[] for name in PRIMARY}
    throughput={name:[] for name in PRIMARY}
    with output('-windows.csv').open('w',newline='') as f:
        writer=csv.writer(f)
        writer.writerow(['window_start_s','window_end_s','window_seconds','scenario','endpoint','samples','p50_ms','p95_ms','p99_ms','max_ms','rps_window','unexpected_response','unknown_expected_response'])
        for (window,scenario,name),samples in sorted(buckets.items()):
            a=window*width; b=min((window+1)*width,duration); span=b-a
            values=[v for v,_ in samples]
            p50,p95,p99=[percentile(values,p) for p in [.5,.95,.99]]
            bad=sum(expected=='false' for _,expected in samples)
            unknown=sum(not expected for _,expected in samples)
            writer.writerow([a,f'{b:.6f}',f'{span:.6f}',scenario,name,len(values),p50,p95,p99,max(values),len(values)/span,bad,unknown])
            if name in traces:
                traces[name].append((a+span/2,p95))
                throughput[name].append((a+span/2,len(values)/span))
    with output('-counter-windows.csv').open('w',newline='') as f:
        writer=csv.writer(f);writer.writerow(['window_start_s','scenario','metric','sum'])
        writer.writerows((window*width,scenario,metric,value) for (window,scenario,metric),value in sorted(counters.items()))
    # Existing resource samples: measured wall time, CPU cumulative ticks and SQL CPU/memory, no query text.
    disk,hostmem,sqlcpu,sqlmem,blocked,hostcpu=[],[],[],[],[],[]
    resource=output('-resources.txt')
    previous=None
    with output('-resources.csv').open('w',newline='') as f:
        writer=csv.writer(f)
        writer.writerow(['elapsed_s','disk_available_kib','host_mem_available_kib','host_cpu_busy_pct','sql_cpu_pct','sql_mem_mib','blocked_db_requests'])
        for line in resource.read_text().splitlines() if resource.exists() else []:
            parts=line.split('|')
            if len(parts)!=13: continue
            ts,d,m=parts[:3]
            x=max(0.,epoch(ts)-start)
            d,m=map(finite,(d,m))
            ticks=[finite(v) for v in parts[3:10]]
            busy=None
            if previous is not None:
                delta=[a-b for a,b in zip(ticks,previous)]
                if min(delta)>=0 and sum(delta)>0:
                    busy=100*(sum(delta)-delta[3]-delta[4])/sum(delta)
                    hostcpu.append((x,busy))
            previous=ticks
            cpu=float(parts[10].rstrip('%')) if re.fullmatch(r'[0-9.]+%',parts[10]) else None
            memory=re.match(r'^([0-9.]+)([KMG]iB) / ',parts[11])
            mem=float(memory[1])*{'KiB':1/1024,'MiB':1,'GiB':1024}[memory[2]] if memory else None
            block=int(parts[12]) if parts[12].isdigit() else None
            writer.writerow([f'{x:.3f}',d,m,busy,cpu,mem,block])
            disk.append((x,d/1024/1024));hostmem.append((x,m/1024/1024))
            if cpu is not None:sqlcpu.append((x,cpu))
            if mem is not None:sqlmem.append((x,mem))
            if block is not None:blocked.append((x,block))
    if not disk:
        raise ValueError('Missing actual resource sample')
    graph(output('-trend.svg'), f'{mode} · {summary["rows"]:,} rows · actual observations', [
        ('Per-endpoint observed window p95 (ms)', {k:v for k,v in traces.items() if v}),
        ('Per-endpoint observed window requests/s', {k:v for k,v in throughput.items() if v}),
        ('Host available disk / memory (GiB)', {'disk':disk,'host memory':hostmem}),
        ('CPU utilisation (%)', {'SQL':sqlcpu,'host busy':hostcpu}),
        ('SQL container memory (MiB)', {'SQL memory':sqlmem}),
        ('Blocked DB requests at sample instants', {'blocked':blocked}),
    ])
    report={'profile':mode,'rows':summary['rows'],'windowSeconds':width,'rawHttpSamples':requests,
            'rawCounterSamples':custom,'workloadSamples':sum(map(len,buckets.values())),
            'resourceSamples':len(disk),'observedDurationSeconds':duration,
            'sql':sql_series(prefix,start),'xe':validate_xe(prefix),
            'windowRateDefinition':'completion samples / wall-clock window, clipped at final duration; setup excluded; not a fixed phase RPS',
            'p99Caution':'low counts not robust; actual observed samples only'}
    output('-series-summary.json').write_text(json.dumps(report,indent=2)+'\n')
    print(json.dumps(report))
    if report["xe"]["unexpectedContention"]:
        raise ValueError("Unexpected SQL deadlock/lock timeout recorded in normal workload")


if __name__=='__main__':
    build(*map(Path,sys.argv[1:]))
