using BuildingBlocks.Abstractions.Mediator;
namespace Modules.LabRequests.Contracts;

public sealed record LabRequestLinkDto(string RequestId,string Subject,string State,string Kind,bool IsEarlier,
    string LinkedVersion,string OtherLinkedVersion,string CurrentVersion,DateTimeOffset LinkedAtUtc);
public sealed record LabRequestAttachmentDto(Guid Id,string FileName,string ContentType,long SizeBytes,string SourceVersion,DateTimeOffset ExpiresAt);
public sealed record LabRequestVersionDto(string Version,string State,int LineCount,DateTimeOffset OccurredAtUtc);
public sealed record LabRequestTraceDto(string Version,bool CanLink,bool CanAttach,List<LabRequestLinkDto> Links,List<LabRequestAttachmentDto> Attachments,List<LabRequestVersionDto> Versions);
public sealed record LinkLabRequestBody(string? Kind,string? Version,string? OtherVersion);
public sealed record AttachLabRequestBody(string? Version);
public sealed record GetLabRequestTraceQuery(long OrganizationId,long RequestId):IQuery<LabRequestTraceDto>;
public sealed record LinkLabRequestCommand(long OrganizationId,long RequestId,long OtherId,LinkLabRequestBody Body):ICommand<LabRequestTraceDto>;
public sealed record AttachLabRequestCommand(long OrganizationId,long RequestId,Guid DocumentId,AttachLabRequestBody Body):ICommand<LabRequestTraceDto>;
