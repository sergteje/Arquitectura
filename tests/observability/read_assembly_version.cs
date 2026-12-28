// Read actual published artifact metadata without loading or executing its assembly.
#:property PublishAot=false
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text.Json;

if (args.Length != 1)
    throw new ArgumentException("Expected one published assembly path");

using var input = File.OpenRead(args[0]);
using var reader = new PEReader(input);
var metadata = reader.GetMetadataReader();
var assembly = metadata.GetAssemblyDefinition();
string? informationalVersion = null;
foreach (var handle in assembly.GetCustomAttributes())
{
    var attribute = metadata.GetCustomAttribute(handle);
    if (attribute.Constructor.Kind != HandleKind.MemberReference)
        continue;
    var constructor = metadata.GetMemberReference((MemberReferenceHandle)attribute.Constructor);
    if (constructor.Parent.Kind != HandleKind.TypeReference)
        continue;
    var type = metadata.GetTypeReference((TypeReferenceHandle)constructor.Parent);
    if (metadata.GetString(type.Namespace) != "System.Reflection"
        || metadata.GetString(type.Name) != "AssemblyInformationalVersionAttribute")
        continue;
    var blob = metadata.GetBlobReader(attribute.Value);
    if (blob.ReadUInt16() != 1)
        throw new InvalidDataException("Invalid assembly attribute prolog");
    informationalVersion = blob.ReadSerializedString();
    break;
}
var numericVersion = assembly.Version.ToString();
var effectiveVersion = string.IsNullOrWhiteSpace(informationalVersion) ? numericVersion : informationalVersion;
Console.WriteLine("ASSEMBLY_METADATA=" + JsonSerializer.Serialize(new { informationalVersion, numericVersion, effectiveVersion }));
