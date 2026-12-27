-- Numeric/categorical sample for the disposable SQL instance; no query text, SQL credentials or raw event data.
SET NOCOUNT ON;
SELECT 'utc',CONVERT(varchar(33),SYSUTCDATETIME(),126);
SELECT 'wait',wait_type,waiting_tasks_count,wait_time_ms,signal_wait_time_ms
FROM sys.dm_os_wait_stats
WHERE wait_type LIKE 'LCK[_]M[_]%' OR wait_type LIKE 'PAGEIOLATCH[_]%' OR wait_type IN ('WRITELOG','IO_COMPLETION','ASYNC_IO_COMPLETION','RESOURCE_SEMAPHORE')
ORDER BY wait_type;
SELECT 'io',f.file_id,f.type_desc,v.num_of_reads,v.num_of_bytes_read,v.io_stall_read_ms,
       v.num_of_writes,v.num_of_bytes_written,v.io_stall_write_ms,v.size_on_disk_bytes
FROM sys.dm_io_virtual_file_stats(DB_ID(),NULL) v JOIN sys.database_files f ON f.file_id=v.file_id
ORDER BY f.file_id;
SELECT 'blocking',COUNT_BIG(*) FROM sys.dm_exec_requests WHERE database_id=DB_ID() AND blocking_session_id>0;
SELECT 'deadlock_perf_counter',cntr_value FROM sys.dm_os_performance_counters
WHERE object_name LIKE '%:Locks' AND counter_name='Number of Deadlocks/sec' AND instance_name='_Total';
DECLARE @Ring xml;
SELECT @Ring=TRY_CONVERT(xml,t.target_data)
FROM sys.dm_xe_sessions s JOIN sys.dm_xe_session_targets t ON s.address=t.event_session_address
WHERE s.name=N'k6_lab_contention' AND t.target_name=N'ring_buffer';
IF @Ring IS NULL
BEGIN
    SELECT 'xe_unavailable',1;
END
ELSE
BEGIN
    SELECT 'xe_ring',@Ring.value('(/RingBufferTarget/@eventCount)[1]','bigint'),
        @Ring.value('(/RingBufferTarget/@totalEventsProcessed)[1]','bigint'),
        @Ring.value('(/RingBufferTarget/@droppedCount)[1]','bigint'),
        @Ring.value('(/RingBufferTarget/@truncated)[1]','int');
    SELECT 'xe_deadlock',COUNT_BIG(*) FROM @Ring.nodes('/RingBufferTarget/event[@name="xml_deadlock_report"]') AS eventNodes(x);
    SELECT 'xe_error_1205',COUNT_BIG(*) FROM @Ring.nodes('/RingBufferTarget/event[@name="error_reported"]/data[@name="error_number"]/value[text()="1205"]') AS eventNodes(x);
    SELECT 'xe_error_1222',COUNT_BIG(*) FROM @Ring.nodes('/RingBufferTarget/event[@name="error_reported"]/data[@name="error_number"]/value[text()="1222"]') AS eventNodes(x);
    SELECT 'xe_attention',COUNT_BIG(*) FROM @Ring.nodes('/RingBufferTarget/event[@name="attention"]') AS eventNodes(x);
    -- Sanitize each deadlock graph into structural counts and anonymous process-id edges.
    -- No raw statement/inputbuf, query text, login, host, or application names are selected.
    SELECT 'graph',x.value('(@timestamp)[1]','varchar(64)'),
        x.value('count(data/value/deadlock/victim-list/victimProcess)','int'),
        x.value('count(data/value/deadlock/process-list/process)','int'),
        x.value('count(data/value/deadlock/resource-list/*)','int')
    FROM @Ring.nodes('/RingBufferTarget/event[@name="xml_deadlock_report"]') AS events(x);
    SELECT 'graph_edge',eventNode.value('(@timestamp)[1]','varchar(64)'),
        ownerNode.value('(@id)[1]','varchar(64)'),waiterNode.value('(@id)[1]','varchar(64)')
    FROM @Ring.nodes('/RingBufferTarget/event[@name="xml_deadlock_report"]') AS events(eventNode)
    CROSS APPLY eventNode.nodes('data/value/deadlock/resource-list/*') AS resources(resourceNode)
    CROSS APPLY resourceNode.nodes('owner-list/owner') AS owners(ownerNode)
    CROSS APPLY resourceNode.nodes('waiter-list/waiter') AS waiters(waiterNode);
END;
GO
