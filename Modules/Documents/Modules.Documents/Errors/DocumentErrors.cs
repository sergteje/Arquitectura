using ResulTus;

namespace Modules.Documents.Errors;

[ResultErrors, global::ResulTus.SourceGenerators.GenerateErrorCatalog]
public static partial class DocumentErrors
{
    [ErrorFactory("DOCUMENT_QUOTA", ErrorType.Conflict, "The document storage limit has been reached.")]
    public static partial Error Quota();
}
