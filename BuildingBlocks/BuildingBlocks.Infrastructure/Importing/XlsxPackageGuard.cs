using System.IO.Compression;
using System.Xml;

namespace BuildingBlocks.Infrastructure.Importing;

internal static class XlsxPackageGuard
{
    private const string WorkbookType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml";

    internal static void Validate(Stream input, ImportReadLimits limits, CancellationToken token)
    {
        using var archive = new ZipArchive(input, ZipArchiveMode.Read, leaveOpen: true);
        if (archive.Entries.Count > limits.MaxArchiveEntries)
            throw new InvalidDataException("XLSX archive entry limit exceeded.");

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in archive.Entries)
        {
            var name = entry.FullName;
            if (!names.Add(name) || name.StartsWith('/') || name.Contains('\\') ||
                name.Contains('%') || name.Contains(':') || name.Split('/').Any(part => part is "." or "..") ||
                name.Contains("vbaProject", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("xl/externalLinks/", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Unsupported XLSX archive part.");
        }
        string? workbookType = null;
        string? defaultXmlType = null;
        long remaining = limits.MaxExpandedBytes;
        Span<byte> buffer = stackalloc byte[4096];
        foreach (var entry in archive.Entries)
        {
            token.ThrowIfCancellationRequested();
            var name = entry.FullName;
            var worksheet = name.StartsWith("xl/worksheets/", StringComparison.OrdinalIgnoreCase);
            var sharedStrings = name.Equals("xl/sharedStrings.xml", StringComparison.OrdinalIgnoreCase);
            var partLimit = worksheet || sharedStrings ? limits.MaxArchiveEntryBytes :
                Math.Min(limits.MaxMetadataEntryBytes, limits.MaxArchiveEntryBytes);
            if (entry.Length > partLimit || entry.Length > remaining || entry.Length < 0)
                throw new InvalidDataException("XLSX expansion limit exceeded.");

            using var raw = entry.Open();
            using var bounded = new ImportInputStream(raw, entry.Length, false, token, verifyCrc: true);
            if (name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) ||
                name.EndsWith(".rels", StringComparison.OrdinalIgnoreCase))
            {
                using var xml = XmlReader.Create(bounded, new XmlReaderSettings
                {
                    DtdProcessing = DtdProcessing.Prohibit,
                    XmlResolver = null,
                    MaxCharactersInDocument = partLimit,
                });
                while (xml.Read())
                {
                    token.ThrowIfCancellationRequested();
                    if (xml.Depth > 128)
                        throw new InvalidDataException("XLSX XML depth limit exceeded.");
                    if (xml.NodeType != XmlNodeType.Element) continue;
                    if (xml.LocalName == "f")
                        throw new InvalidDataException("XLSX formulas are unsupported.");
                    if (xml.LocalName == "Relationship" && name.EndsWith(".rels", StringComparison.OrdinalIgnoreCase))
                        ValidateRelationship(xml, name, names);
                    if (name == "[Content_Types].xml")
                    {
                        if (xml.LocalName == "Override" && xml.GetAttribute("PartName") == "/xl/workbook.xml")
                        {
                            if (workbookType is not null) throw new InvalidDataException("Duplicate workbook content type.");
                            workbookType = xml.GetAttribute("ContentType");
                        }
                        if (xml.LocalName == "Default" && xml.GetAttribute("Extension") == "xml")
                        {
                            if (defaultXmlType is not null) throw new InvalidDataException("Duplicate default XML content type.");
                            defaultXmlType = xml.GetAttribute("ContentType");
                        }
                    }
                }
            }

            // Consume binary parts and any remaining bytes, independently of central-directory sizes.
            while (bounded.Read(buffer) > 0) { }
            if (bounded.BytesRead != entry.Length || bounded.Crc32 != entry.Crc32)
                throw new InvalidDataException("XLSX archive entry size or CRC mismatch.");
            remaining -= entry.Length;
        }

        if ((workbookType ?? defaultXmlType) != WorkbookType || !names.Contains("xl/workbook.xml") || !names.Contains("_rels/.rels"))
            throw new InvalidDataException("Only standard XLSX workbook packages are supported.");
    }

    private static void ValidateRelationship(XmlReader xml, string relationshipPart, HashSet<string> names)
    {
        var target = xml.GetAttribute("Target");
        if (string.IsNullOrEmpty(target) ||
            string.Equals(xml.GetAttribute("TargetMode"), "External", StringComparison.OrdinalIgnoreCase) ||
            target.StartsWith("//", StringComparison.Ordinal) ||
            target.IndexOfAny(['\\', ':', '%', '?', '#']) >= 0 ||
            target.Any(char.IsControl) || target != target.Trim())
            throw new InvalidDataException("External or unsupported XLSX relationship target.");

        var relationshipSegments = relationshipPart.Split('/');
        var relationshipDirectory = Array.FindLastIndex(relationshipSegments, segment => segment == "_rels");
        if (relationshipDirectory < 0)
            throw new InvalidDataException("Invalid XLSX relationship part.");

        var parts = target.StartsWith('/') ? new List<string>() :
            new List<string>(relationshipSegments.Take(relationshipDirectory));
        foreach (var segment in target.TrimStart('/').Split('/'))
        {
            if (segment == "." || segment.Length == 0)
                throw new InvalidDataException("Invalid XLSX relationship target.");
            if (segment == "..")
            {
                if (parts.Count == 0)
                    throw new InvalidDataException("XLSX relationship escapes package root.");
                parts.RemoveAt(parts.Count - 1);
            }
            else
                parts.Add(segment);
        }
        var normalized = string.Join('/', parts);
        if (!names.Contains(normalized))
            throw new InvalidDataException("XLSX relationship points to a missing part.");

        // Sylvan resolves only archive entries; force every part it interprets as XML to be
        // preflighted as XML. Its internal relative path helper does not normalize "..".
        var type = xml.GetAttribute("Type") ?? "";
        var workbook = type.EndsWith("/officeDocument", StringComparison.Ordinal);
        if (workbook || type.EndsWith("/worksheet", StringComparison.Ordinal) ||
            type.EndsWith("/sharedStrings", StringComparison.Ordinal) || type.EndsWith("/styles", StringComparison.Ordinal))
        {
            if (!normalized.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) ||
                target.Split('/').Contains("..") ||
                workbook && !normalized.Equals("xl/workbook.xml", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Unsupported XLSX workbook relationship.");
        }
    }
}
