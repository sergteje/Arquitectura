using System.Text.Json;

namespace Modules.DataTable.Contracts;

/// <summary>Summary of an active table definition.</summary>
/// <param name="TableKey">The table identifier.</param>
/// <param name="Title">The display title.</param>
/// <param name="Description">The optional description.</param>
/// <param name="DefinitionVersion">The definition version.</param>
public record DataTableDefinitionSummaryDto(
    string TableKey,
    string Title,
    string? Description,
    int DefinitionVersion);

/// <summary>Capability flags exposed by a table definition.</summary>
/// <param name="GlobalSearch">Whether global search is enabled.</param>
/// <param name="ColumnReorder">Whether columns can be reordered.</param>
/// <param name="ColumnResize">Whether columns can be resized.</param>
/// <param name="ColumnVisibility">Whether column visibility can be changed.</param>
/// <param name="ColumnPinning">Whether columns can be pinned.</param>
/// <param name="Selection">Whether rows can be selected.</param>
/// <param name="Export">Whether export is enabled.</param>
public record DataTableCapabilitiesDto(
    bool GlobalSearch,
    bool ColumnReorder,
    bool ColumnResize,
    bool ColumnVisibility,
    bool ColumnPinning,
    bool Selection,
    bool Export);

/// <summary>Column metadata exposed by a table definition.</summary>
/// <param name="Key">Column identifier (<c>ColumnKey</c>).</param>
/// <param name="Title">The display title.</param>
/// <param name="Description">The optional description.</param>
/// <param name="DataType">The semantic data type.</param>
/// <param name="Renderer">The optional renderer id resolved by the client.</param>
/// <param name="Format">The optional display format.</param>
/// <param name="DefaultVisible">Whether the column starts visible.</param>
/// <param name="Order">The default display order.</param>
/// <param name="Width">The default width.</param>
/// <param name="MinWidth">The minimum width.</param>
/// <param name="MaxWidth">The maximum width.</param>
/// <param name="Alignment">The optional text alignment.</param>
/// <param name="Sortable">Whether the column is sortable.</param>
/// <param name="Filterable">Whether the column is filterable.</param>
/// <param name="Searchable">Whether the column participates in global search.</param>
/// <param name="Resizable">Whether the column is resizable.</param>
/// <param name="Reorderable">Whether the column is reorderable.</param>
/// <param name="Pinnable">Whether the column is pinnable.</param>
/// <param name="AlwaysVisible">Whether the column cannot be hidden.</param>
/// <param name="FilterType">The optional filter control type.</param>
/// <param name="AllowedOperators">The effective filter operators for the column.</param>
/// <param name="DefaultValue">The optional default filter value.</param>
/// <param name="Metadata">Optional display-hint metadata as a JSON value.</param>
public record DataTableColumnDefinitionDto(
    string Key,
    string Title,
    string? Description,
    string DataType,
    string? Renderer,
    string? Format,
    bool DefaultVisible,
    int Order,
    int? Width,
    int? MinWidth,
    int? MaxWidth,
    string? Alignment,
    bool Sortable,
    bool Filterable,
    bool Searchable,
    bool Resizable,
    bool Reorderable,
    bool Pinnable,
    bool AlwaysVisible,
    string? FilterType,
    List<string> AllowedOperators,
    string? DefaultValue,
    JsonElement? Metadata);

/// <summary>Full table definition returned to grid clients.</summary>
/// <param name="TableKey">The table identifier.</param>
/// <param name="Title">The display title.</param>
/// <param name="Description">The optional description.</param>
/// <param name="DefinitionVersion">The definition version.</param>
/// <param name="DefaultPageSize">The default page size.</param>
/// <param name="MaxPageSize">The maximum allowed page size.</param>
/// <param name="DefaultDensity">The default row density.</param>
/// <param name="Capabilities">The capability flags.</param>
/// <param name="Columns">The active columns.</param>
public record DataTableDefinitionDto(
    string TableKey,
    string Title,
    string? Description,
    int DefinitionVersion,
    int DefaultPageSize,
    int MaxPageSize,
    string DefaultDensity,
    DataTableCapabilitiesDto Capabilities,
    List<DataTableColumnDefinitionDto> Columns);
