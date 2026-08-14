using System.Globalization;
using System.Text;
using System.Text.Json;
using QiVision.Pep.Domain.Errors;

namespace QiVision.Pep.Domain.Canonicalization;

public static class CanonicalJson
{
    private const long MaxSafeInteger = 9_007_199_254_740_991;
    private const long MinSafeInteger = -MaxSafeInteger;
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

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
        WriteElement(stream, document.RootElement);
        return stream.ToArray();
    }

    public static byte[] Serialize<T>(T value, JsonSerializerOptions? options = null)
    {
        var json = JsonSerializer.SerializeToUtf8Bytes(value, options);
        return Canonicalize(json);
    }

    private static void WriteElement(Stream stream, JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                WriteObject(stream, element);
                break;
            case JsonValueKind.Array:
                WriteAscii(stream, "[");
                var first = true;
                foreach (var item in element.EnumerateArray())
                {
                    if (!first)
                    {
                        WriteAscii(stream, ",");
                    }

                    WriteElement(stream, item);
                    first = false;
                }
                WriteAscii(stream, "]");
                break;
            case JsonValueKind.String:
                WriteString(stream, Normalize(element.GetString()!));
                break;
            case JsonValueKind.Number:
                WriteNumber(stream, element);
                break;
            case JsonValueKind.True:
                WriteAscii(stream, "true");
                break;
            case JsonValueKind.False:
                WriteAscii(stream, "false");
                break;
            case JsonValueKind.Null:
                WriteAscii(stream, "null");
                break;
            default:
                throw new PepCanonicalizationException(
                    PepDomainErrorCodes.CanonicalUnsupportedJsonKind,
                    $"JSON kind {element.ValueKind} is not allowed in an identity projection.");
        }
    }

    private static void WriteObject(Stream stream, JsonElement element)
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

        WriteAscii(stream, "{");
        var first = true;
        foreach (var (name, value) in properties)
        {
            if (!first)
            {
                WriteAscii(stream, ",");
            }

            WriteString(stream, name);
            WriteAscii(stream, ":");
            WriteElement(stream, value);
            first = false;
        }
        WriteAscii(stream, "}");
    }

    private static void WriteNumber(Stream stream, JsonElement element)
    {
        if (element.TryGetInt64(out var signed))
        {
            if (signed is < MinSafeInteger or > MaxSafeInteger)
            {
                throw new PepCanonicalizationException(
                    PepDomainErrorCodes.CanonicalUnsafeInteger,
                    "PEP identity projection integer is outside the exact IEEE-754 safe integer domain.");
            }

            WriteAscii(stream, signed.ToString(CultureInfo.InvariantCulture));
            return;
        }

        if (element.TryGetUInt64(out var unsigned))
        {
            if (unsigned > MaxSafeInteger)
            {
                throw new PepCanonicalizationException(
                    PepDomainErrorCodes.CanonicalUnsafeInteger,
                    "PEP identity projection integer is outside the exact IEEE-754 safe integer domain.");
            }

            WriteAscii(stream, unsigned.ToString(CultureInfo.InvariantCulture));
            return;
        }

        throw new PepCanonicalizationException(
            PepDomainErrorCodes.CanonicalNonIntegerNumber,
            "PEP identity projections use integer minimum units or canonical strings; floating JSON numbers are rejected.");
    }

    private static void WriteString(Stream stream, string value)
    {
        var encoded = new StringBuilder(value.Length + 2);
        encoded.Append('"');
        foreach (var character in value)
        {
            switch (character)
            {
                case '"': encoded.Append("\\\""); break;
                case '\\': encoded.Append("\\\\"); break;
                case '\b': encoded.Append("\\b"); break;
                case '\t': encoded.Append("\\t"); break;
                case '\n': encoded.Append("\\n"); break;
                case '\f': encoded.Append("\\f"); break;
                case '\r': encoded.Append("\\r"); break;
                default:
                    if (character <= 0x1F)
                    {
                        encoded.Append("\\u");
                        encoded.Append(((int)character).ToString("x4", CultureInfo.InvariantCulture));
                    }
                    else
                    {
                        encoded.Append(character);
                    }
                    break;
            }
        }
        encoded.Append('"');

        try
        {
            var bytes = StrictUtf8.GetBytes(encoded.ToString());
            stream.Write(bytes);
        }
        catch (EncoderFallbackException exception)
        {
            throw new PepCanonicalizationException(
                PepDomainErrorCodes.CanonicalInvalidUnicode,
                $"Identity projection contains invalid Unicode: {exception.Message}");
        }
    }

    private static void WriteAscii(Stream stream, string value)
    {
        Span<byte> bytes = stackalloc byte[value.Length];
        for (var index = 0; index < value.Length; index++)
        {
            bytes[index] = checked((byte)value[index]);
        }

        stream.Write(bytes);
    }

    private static string Normalize(string value) => value.Normalize(NormalizationForm.FormC);
}
