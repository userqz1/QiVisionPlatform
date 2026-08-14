using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using QiVision.Pep.Domain.Errors;

namespace QiVision.Pep.Domain.Canonicalization;

public static class CanonicalJson
{
    private static readonly JsonDocumentOptions DocumentOptions = new()
    {
        AllowTrailingCommas = false,
        CommentHandling = JsonCommentHandling.Disallow,
        MaxDepth = 128
    };

    public static byte[] Canonicalize(ReadOnlySpan<byte> utf8Json)
    {
        using var document = JsonDocument.Parse(utf8Json.ToArray(), DocumentOptions);
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions
        {
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            Indented = false,
            SkipValidation = false
        }))
        {
            WriteElement(writer, document.RootElement);
        }

        return stream.ToArray();
    }

    public static byte[] Serialize<T>(T value, JsonSerializerOptions? options = null)
    {
        var json = JsonSerializer.SerializeToUtf8Bytes(value, options);
        return Canonicalize(json);
    }

    private static void WriteElement(Utf8JsonWriter writer, JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                WriteObject(writer, element);
                break;
            case JsonValueKind.Array:
                writer.WriteStartArray();
                foreach (var item in element.EnumerateArray())
                {
                    WriteElement(writer, item);
                }
                writer.WriteEndArray();
                break;
            case JsonValueKind.String:
                writer.WriteStringValue(Normalize(element.GetString()!));
                break;
            case JsonValueKind.Number:
                WriteNumber(writer, element);
                break;
            case JsonValueKind.True:
                writer.WriteBooleanValue(true);
                break;
            case JsonValueKind.False:
                writer.WriteBooleanValue(false);
                break;
            case JsonValueKind.Null:
                writer.WriteNullValue();
                break;
            default:
                throw new PepCanonicalizationException(
                    PepDomainErrorCodes.CanonicalUnsupportedJsonKind,
                    $"JSON kind {element.ValueKind} is not allowed in an identity projection.");
        }
    }

    private static void WriteObject(Utf8JsonWriter writer, JsonElement element)
    {
        var properties = new SortedDictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var property in element.EnumerateObject())
        {
            var normalizedName = Normalize(property.Name);
            if (!properties.TryAdd(normalizedName, property.Value))
            {
                throw new PepCanonicalizationException(
                    PepDomainErrorCodes.CanonicalDuplicateKey,
                    $"Duplicate object key after NFC normalization: {normalizedName}");
            }
        }

        writer.WriteStartObject();
        foreach (var (name, value) in properties)
        {
            writer.WritePropertyName(name);
            WriteElement(writer, value);
        }
        writer.WriteEndObject();
    }

    private static void WriteNumber(Utf8JsonWriter writer, JsonElement element)
    {
        if (element.TryGetInt64(out var signed))
        {
            writer.WriteNumberValue(signed);
            return;
        }

        if (element.TryGetUInt64(out var unsigned))
        {
            writer.WriteNumberValue(unsigned);
            return;
        }

        throw new PepCanonicalizationException(
            PepDomainErrorCodes.CanonicalNonIntegerNumber,
            "PEP identity projections use integer minimum units or canonical strings; floating JSON numbers are rejected.");
    }

    private static string Normalize(string value) => value.Normalize(NormalizationForm.FormC);
}
