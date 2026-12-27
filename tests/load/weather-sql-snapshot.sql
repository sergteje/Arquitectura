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
SELECT 'tempdb_io',v.file_id,f.type_desc,v.num_of_reads,v.num_of_bytes_read,v.io_stall_read_ms,
       v.num_of_writes,v.num_of_bytes_written,v.io_stall_write_ms,v.size_on_disk_bytes
FROM sys.dm_io_virtual_file_stats(DB_ID(N'tempdb'),NULL) v JOIN tempdb.sys.database_files f ON f.file_id=v.file_id
ORDER BY v.file_id;
SELECT 'blocking',COUNT_BIG(*) FROM sys.dm_exec_requests WHERE database_id=DB_ID() AND blocking_session_id>0;
SELECT 'deadlock_perf_counter',cntr_value FROM sys.dm_os_performance_counters
WHERE RTRIM(object_name) LIKE '%:Locks' AND RTRIM(counter_name)='Number of Deadlocks/sec' AND RTRIM(instance_name)='_Total';
GO
