using System.IO.Compression;
using System.Xml;
using System.Globalization;
using BuildingBlocks.Abstractions.Errors;
using ResulTus;

namespace BuildingBlocks.Infrastructure.Importing;

internal static class XlsxPackageGuard
{
    private const string WorkbookType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml";

    internal static Result Validate(Stream input, ImportReadLimits limits, CancellationToken token)
    {
        using var archive = new ZipArchive(input, ZipArchiveMode.Read, leaveOpen: true);
        if (archive.Entries.Count > limits.MaxArchiveEntries)
            return Result.Failure(ImportErrors.LimitExceeded());

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in archive.Entries)
        {
            var name = entry.FullName;
            if (!names.Add(name) || name.StartsWith('/') || name.Contains('\\') ||
                name.Contains('%') || name.Contains(':') || name.Split('/').Any(part => part is "." or "..") ||
                name.Contains("vbaProject", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("xl/externalLinks/", StringComparison.OrdinalIgnoreCase))
                return Result.Failure(ImportErrors.UnsupportedXlsx());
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
                return Result.Failure(ImportErrors.LimitExceeded());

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
                WorksheetCoordinates? coordinates = null;
                var relationshipIds = new HashSet<string>(StringComparer.Ordinal);
                while (xml.Read())
                {
                    token.ThrowIfCancellationRequested();
                    if (xml.Depth > 128)
                        return Result.Failure(ImportErrors.LimitExceeded());
                    if (xml.NodeType != XmlNodeType.Element) continue;
                    if (xml.Depth == 0 && xml.LocalName == "worksheet")
                        coordinates = new WorksheetCoordinates(xml.NamespaceURI, limits);
                    if (coordinates is not null)
                    {
                        var coordinate = coordinates.Validate(xml);
                        if (coordinate.IsFailure) return coordinate;
                    }
                    if (xml.LocalName == "f")
                        return Result.Failure(ImportErrors.Formula());
                    if (xml.LocalName == "Relationship" && name.EndsWith(".rels", StringComparison.OrdinalIgnoreCase))
                    {
                        var relationship = ValidateRelationship(xml, name, names);
                        if (relationship.IsFailure) return relationship;
                        if (xml.GetAttribute("Id") is not { Length: > 0 } id || !relationshipIds.Add(id))
                            return Result.Failure(ImportErrors.MalformedXlsx());
                    }
                    if (name.Equals("xl/workbook.xml", StringComparison.OrdinalIgnoreCase) && xml.LocalName == "sheet")
                    {
                        // Sylvan accesses a single relationship id and parses sheetId as an int.
                        // Reject malformed attributes here rather than letting it throw or skip a sheet.
                        var ids = 0;
                        if (xml.MoveToFirstAttribute())
                        {
                            do
                            {
                                if (xml.LocalName == "id" && xml.Value.Length > 0) ids++;
                            } while (xml.MoveToNextAttribute());
                            xml.MoveToElement();
                        }
                        if (ids != 1 || !int.TryParse(xml.GetAttribute("sheetId"), NumberStyles.None,
                                CultureInfo.InvariantCulture, out var sheetId) || sheetId <= 0 ||
                            string.IsNullOrEmpty(xml.GetAttribute("name")))
                            return Result.Failure(ImportErrors.MalformedXlsx());
                    }
                    if (name == "[Content_Types].xml")
                    {
                        if (xml.LocalName == "Override" && xml.GetAttribute("PartName") == "/xl/workbook.xml")
                        {
                            if (workbookType is not null) return Result.Failure(ImportErrors.MalformedXlsx());
                            workbookType = xml.GetAttribute("ContentType");
                        }
                        if (xml.LocalName == "Default" && xml.GetAttribute("Extension") == "xml")
                        {
                            if (defaultXmlType is not null) return Result.Failure(ImportErrors.MalformedXlsx());
                            defaultXmlType = xml.GetAttribute("ContentType");
                        }
                    }
                }
            }

            // Consume binary parts and any remaining bytes, independently of central-directory sizes.
            while (bounded.Read(buffer) > 0) { }
            if (bounded.BytesRead != entry.Length || bounded.Crc32 != entry.Crc32)
                return Result.Failure(ImportErrors.MalformedXlsx());
            remaining -= entry.Length;
        }

        if ((workbookType ?? defaultXmlType) != WorkbookType || !names.Contains("xl/workbook.xml") || !names.Contains("_rels/.rels"))
            return Result.Failure(ImportErrors.UnsupportedXlsx());
        return Result.Success();
    }

    private static Result ValidateRelationship(XmlReader xml, string relationshipPart, HashSet<string> names)
    {
        var target = xml.GetAttribute("Target");
        if (string.IsNullOrEmpty(target) ||
            string.Equals(xml.GetAttribute("TargetMode"), "External", StringComparison.OrdinalIgnoreCase) ||
            target.StartsWith("//", StringComparison.Ordinal) ||
            target.IndexOfAny(['\\', ':', '%', '?', '#']) >= 0 ||
            target.Any(char.IsControl) || target != target.Trim())
            return Result.Failure(ImportErrors.UnsupportedXlsx());

        var relationshipSegments = relationshipPart.Split('/');
        var relationshipDirectory = Array.FindLastIndex(relationshipSegments, segment => segment == "_rels");
        if (relationshipDirectory < 0)
            return Result.Failure(ImportErrors.MalformedXlsx());

        var parts = target.StartsWith('/') ? new List<string>() :
            new List<string>(relationshipSegments.Take(relationshipDirectory));
        foreach (var segment in target.TrimStart('/').Split('/'))
        {
            if (segment == "." || segment.Length == 0)
                return Result.Failure(ImportErrors.UnsupportedXlsx());
            if (segment == "..")
            {
                if (parts.Count == 0)
                    return Result.Failure(ImportErrors.UnsupportedXlsx());
                parts.RemoveAt(parts.Count - 1);
            }
            else
                parts.Add(segment);
        }
        var normalized = string.Join('/', parts);
        if (!names.Contains(normalized))
            return Result.Failure(ImportErrors.MalformedXlsx());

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
                return Result.Failure(ImportErrors.UnsupportedXlsx());
        }
        return Result.Success();
    }

    // Sylvan deliberately ignores fields beyond Excel's maximum coordinate. Check the original
    // worksheet XML before parsing so an out-of-budget or malformed cell cannot disappear.
    private sealed class WorksheetCoordinates(string worksheetNamespace, ImportReadLimits limits)
    {
        private int _rows, _cells, _lastColumn, _row;

        internal Result Validate(XmlReader xml)
        {
            if (xml.NamespaceURI != worksheetNamespace) return Result.Success();
            if (xml.LocalName == "row")
            {
                _cells = _lastColumn = 0;
                if (++_rows > limits.MaxRows) return Result.Failure(ImportErrors.LimitExceeded());
                if (xml.GetAttribute("r") is { } reference)
                {
                    if (!int.TryParse(reference, NumberStyles.None, CultureInfo.InvariantCulture, out var row) || row <= _row)
                        return Result.Failure(ImportErrors.MalformedXlsx());
                    _row = row;
                }
                else
                    _row++;
                if (_row > limits.MaxRows) return Result.Failure(ImportErrors.LimitExceeded());
            }
            else if (xml.LocalName == "c")
            {
                if (++_cells > limits.MaxColumns) return Result.Failure(ImportErrors.LimitExceeded());
                if (xml.GetAttribute("r") is { } reference)
                {
                    var column = 0;
                    var index = 0;
                    while (index < reference.Length && reference[index] is >= 'A' and <= 'Z')
                    {
                        column = column * 26 + reference[index++] - 'A' + 1;
                        // Bounded before accumulating another letter; no integer overflow.
                        if (column > limits.MaxColumns) return Result.Failure(ImportErrors.LimitExceeded());
                    }
                    if (index == 0 || !int.TryParse(reference.AsSpan(index), NumberStyles.None,
                            CultureInfo.InvariantCulture, out var row) || row <= 0)
                        return Result.Failure(ImportErrors.MalformedXlsx());
                    if (row > limits.MaxRows) return Result.Failure(ImportErrors.LimitExceeded());
                    if (row != _row || column <= _lastColumn) return Result.Failure(ImportErrors.MalformedXlsx());
                    _lastColumn = column;
                }
                else if (++_lastColumn > limits.MaxColumns)
                    return Result.Failure(ImportErrors.LimitExceeded());
            }
            return Result.Success();
        }
    }
}
