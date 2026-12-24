using System.Text.Json;
using System.Text.Json.Serialization;

namespace Modules.DataTable.Contracts;

/// <summary>Reads an ordered group-column list from a JSON array or a legacy single string.</summary>
public sealed class GroupByJsonConverter : JsonConverter<List<string>?>
{
    /// <inheritdoc />
    public override List<string>? Read(
        ref Utf8JsonReader reader,
        Type typeToConvert,
        JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null)
        {
            return null;
        }

        if (reader.TokenType == JsonTokenType.String)
        {
            var value = reader.GetString()?.Trim() ?? string.Empty;
            return value.Length == 0 ? null : [value];
        }

        if (reader.TokenType != JsonTokenType.StartArray)
        {
            throw new JsonException("GroupBy must be a string or an array of strings.");
        }

        var values = new List<string>();
        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.EndArray)
            {
                return values.Count == 0 ? null : values;
            }

            if (reader.TokenType != JsonTokenType.String)
            {
                throw new JsonException("GroupBy entries must be strings.");
            }

            var value = reader.GetString()?.Trim() ?? string.Empty;
            if (value.Length > 0)
            {
                values.Add(value);
            }
        }

        throw new JsonException("GroupBy array is not terminated.");
    }

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, List<string>? value, JsonSerializerOptions options)
    {
        if (value is null)
        {
            writer.WriteNullValue();
            return;
        }

        writer.WriteStartArray();
        foreach (var item in value)
        {
            writer.WriteStringValue(item);
        }

        writer.WriteEndArray();
    }
}
