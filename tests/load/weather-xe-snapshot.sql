-- Only numeric counts and sanitized deadlock graph edges; no raw XML is returned.
SET NOCOUNT ON;
SET ANSI_NULLS ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET ARITHABORT ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET QUOTED_IDENTIFIER ON;
SET NUMERIC_ROUNDABORT OFF;
SELECT 'xe_session',dropped_event_count,dropped_buffer_count FROM sys.dm_xe_sessions WHERE name=N'k6_lab_contention';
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
