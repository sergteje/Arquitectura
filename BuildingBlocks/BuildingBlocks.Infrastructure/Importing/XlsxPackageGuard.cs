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
        string? workbookType = null;
        string? defaultXmlType = null;
        long remaining = limits.MaxExpandedBytes;
        Span<byte> buffer = stackalloc byte[4096];
        foreach (var entry in archive.Entries)
        {
            token.ThrowIfCancellationRequested();
            var name = entry.FullName;
            if (!names.Add(name) || name.StartsWith('/') || name.Contains('\\') ||
                name.Split('/').Any(part => part is "." or "..") ||
                name.Contains("vbaProject", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("xl/externalLinks/", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Unsupported XLSX archive part.");

            var worksheet = name.StartsWith("xl/worksheets/", StringComparison.OrdinalIgnoreCase);
            var sharedStrings = name.Equals("xl/sharedStrings.xml", StringComparison.OrdinalIgnoreCase);
            var partLimit = worksheet || sharedStrings ? limits.MaxArchiveEntryBytes :
                Math.Min(limits.MaxMetadataEntryBytes, limits.MaxArchiveEntryBytes);
            if (entry.Length > partLimit || entry.Length > remaining || entry.Length < 0)
                throw new InvalidDataException("XLSX expansion limit exceeded.");

            using var raw = entry.Open();
            using var bounded = new ImportInputStream(raw, entry.Length, false, token);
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
                    if (xml.LocalName == "f" ||
                        (xml.LocalName == "Relationship" &&
                         (string.Equals(xml.GetAttribute("TargetMode"), "External", StringComparison.OrdinalIgnoreCase) ||
                          Uri.TryCreate(xml.GetAttribute("Target"), UriKind.Absolute, out var uri) && (!uri.IsFile || xml.GetAttribute("Target")!.StartsWith("file:", StringComparison.OrdinalIgnoreCase)))))
                        throw new InvalidDataException("XLSX formulas and external relationships are unsupported.");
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
            if (bounded.BytesRead != entry.Length)
                throw new InvalidDataException("XLSX archive entry size mismatch.");
            remaining -= entry.Length;
        }

        if ((workbookType ?? defaultXmlType) != WorkbookType || !names.Contains("xl/workbook.xml") || !names.Contains("_rels/.rels"))
            throw new InvalidDataException("Only standard XLSX workbook packages are supported.");
    }
}
