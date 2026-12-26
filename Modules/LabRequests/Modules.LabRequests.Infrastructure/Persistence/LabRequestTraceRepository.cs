using System.Data;
using System.Globalization;
using System.Text.Json;
using BuildingBlocks.Abstractions.Documents;
using BuildingBlocks.Abstractions.Errors;
using BuildingBlocks.Abstractions.Persistence;
using BuildingBlocks.Infrastructure.Persistence;
using Dapper;
using Microsoft.Extensions.Logging;
using Modules.LabRequests.Contracts;
using Modules.LabRequests.Errors;
using Modules.LabRequests.Features;
using Modules.LabRequests.Persistence;
using ResulTus;
using ResulTus.Extensions;

namespace Modules.LabRequests.Infrastructure.Persistence;

public sealed class LabRequestTraceRepository(IDbConnectionFactory connectionFactory,IEnumerable<IPrivateDocumentFileStore> files,
    ILogger<LabRequestTraceRepository> logger):ILabRequestTraceRepository
{
    private static readonly JsonSerializerOptions JsonOptions=new(JsonSerializerDefaults.Web)
    {RespectNullableAnnotations=true,RespectRequiredConstructorParameters=true};

    public async Task<Result<LabRequestTraceDto>> ExecuteAsync(int actor,long organizationId,long requestId,string operation,long? otherId,
        string? kind,byte[]? version,byte[]? otherVersion,Guid? documentId,CancellationToken token)
    {
        Guid? scope=null;
        if(files.SingleOrDefault() is { } store)
        {
            var resolved=store.ScopeId;
            if(resolved.TryGetValue(out var value,out var error)) scope=value;
            else if(operation=="attach") return Result<LabRequestTraceDto>.Failure(error);
        }
        var result=await Result.TryAsync(async ct=>
        {
            await using var connection=connectionFactory.CreateConnection();
            await connection.OpenAsync(ct);
            var row=await connection.QuerySingleAsync<SqlResponse>(new CommandDefinition("dbo.sp_LabRequest_Trace",
                new{ActorUserId=actor,OrganizationId=organizationId,RequestId=requestId,Operation=operation,OtherId=otherId,Kind=kind,
                    ExpectedVersion=version,OtherVersion=otherVersion,DocumentId=documentId,StorageScope=scope},commandType:CommandType.StoredProcedure,cancellationToken:ct));
            if(row.Status!=0) return Result<LabRequestTraceDto>.Failure(row.Status switch
            {
                1=>LabRequestErrors.OrganizationNotAvailable(),2=>LabRequestErrors.Forbidden(),3=>LabRequestErrors.NotFound(),
                4=>LabRequestErrors.Invalid(),6=>LabRequestErrors.Conflict(),_=>CommonErrors.DatabaseError()
            });
            var dto=row.Payload is null?null:JsonSerializer.Deserialize<LabRequestTraceDto>(row.Payload,JsonOptions);
            return dto is not null && Valid(dto,requestId)?Result<LabRequestTraceDto>.Success(dto):Result<LabRequestTraceDto>.Failure(CommonErrors.DatabaseError());
        },exception=>{logger.LogError(exception,"A laboratory trace database operation failed.");return SqlErrorClassification.Classify(exception);},token);
        return result.Bind(static value=>value);
    }
    private static bool Valid(LabRequestTraceDto value,long requestId) =>
        LabRequestRules.IsVersion(value.Version) && value.Links is {Count:<=50} && value.Attachments is {Count:<=50} && value.Versions is {Count:<=50}
        && value.Links.All(link=>link is not null && long.TryParse(link.RequestId,NumberStyles.None,CultureInfo.InvariantCulture,out var id)
            && id>0 && id!=requestId && link.RequestId==id.ToString(CultureInfo.InvariantCulture) && link.IsEarlier==(requestId<id)
            && link.Kind is "related" or "predecessor" or "replacement" && LabRequestRules.IsVersion(link.LinkedVersion)
            && LabRequestRules.IsVersion(link.OtherLinkedVersion) && LabRequestRules.IsVersion(link.CurrentVersion))
        && value.Versions.All(snapshot=>snapshot is not null && LabRequestRules.IsVersion(snapshot.Version)
            && LabRequestTransitionRules.IsState(snapshot.State) && snapshot.LineCount is >=1 and <=50)
        && value.Attachments.All(doc=>doc is not null && doc.Id!=Guid.Empty && doc.SizeBytes is >0 and <=DocumentFilePolicy.MaxBytes
            && LabRequestRules.IsVersion(doc.SourceVersion) && DocumentFilePolicy.ValidateMetadata(doc.FileName,doc.ContentType).IsSuccess);
    private sealed record SqlResponse(int Status,string? Payload);
}
