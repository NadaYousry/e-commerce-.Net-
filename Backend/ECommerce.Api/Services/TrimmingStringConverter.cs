using System.Text.Json;
using System.Text.Json.Serialization;

namespace ECommerce.Api.Services;

/// <summary>
/// Registered globally in Program.cs: every string that arrives in a JSON request body is trimmed
/// before model validation runs, so "  Shoes  " is stored as "Shoes" and "   " fails [Required].
/// A JSON null is never passed to this converter, so null stays null (it does not become "").
/// </summary>
public sealed class TrimmingStringConverter : JsonConverter<string>
{
    public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.GetString()?.Trim();

    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value);
}

/// <summary>
/// Opt-out for values that must reach the server exactly as typed, such as passwords.
/// Usage: [JsonConverter(typeof(RawStringConverter))] on the property.
/// </summary>
public sealed class RawStringConverter : JsonConverter<string>
{
    public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.GetString();

    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value);
}

public static class TextNormalizer
{
    /// <summary>Trims an optional value and turns a blank value into null.</summary>
    public static string? TrimToNull(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
