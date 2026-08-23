using System.Buffers;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace QiVision.ProductLifecycle;

internal static class CanonicalJson
{
    private const long MaxSafeInteger = 9007199254740991;
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    public static byte[] Canonicalize(ReadOnlySpan<byte> input)
    {
        using var document = JsonDocument.Parse(input.ToArray(), new JsonDocumentOptions
        {
            AllowTrailingCommas = false,
            CommentHandling = JsonCommentHandling.Disallow,
            MaxDepth = 128
        });
        var writer = new ArrayBufferWriter<byte>();
        WriteElement(writer, document.RootElement);
        return writer.WrittenSpan.ToArray();
    }

    public static byte[] SerializeObject(IEnumerable<KeyValuePair<string, object?>> properties)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(properties.ToDictionary(item => item.Key, item => item.Value));
        return Canonicalize(bytes);
    }

    private static void WriteElement(IBufferWriter<byte> writer, JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                WriteByte(writer, (byte)'{');
                var properties = element.EnumerateObject().OrderBy(property => property.Name, StringComparer.Ordinal).ToArray();
                for (var index = 0; index < properties.Length; index++)
                {
                    if (index > 0) WriteByte(writer, (byte)',');
                    WriteString(writer, properties[index].Name);
                    WriteByte(writer, (byte)':');
                    WriteElement(writer, properties[index].Value);
                }
                WriteByte(writer, (byte)'}');
                return;
            case JsonValueKind.Array:
                WriteByte(writer, (byte)'[');
                var first = true;
                foreach (var item in element.EnumerateArray())
                {
                    if (!first) WriteByte(writer, (byte)',');
                    first = false;
                    WriteElement(writer, item);
                }
                WriteByte(writer, (byte)']');
                return;
            case JsonValueKind.String:
                WriteString(writer, element.GetString() ?? string.Empty);
                return;
            case JsonValueKind.Number:
                if (!element.TryGetInt64(out var integer) || integer < -MaxSafeInteger || integer > MaxSafeInteger)
                {
                    throw new LifecycleException(LifecycleErrorCodes.IntegrityFailure, "JSON number is outside the approved safe-integer domain.");
                }
                WriteAscii(writer, integer.ToString(CultureInfo.InvariantCulture));
                return;
            case JsonValueKind.True:
                WriteAscii(writer, "true");
                return;
            case JsonValueKind.False:
                WriteAscii(writer, "false");
                return;
            case JsonValueKind.Null:
                WriteAscii(writer, "null");
                return;
            default:
                throw new LifecycleException(LifecycleErrorCodes.IntegrityFailure, "Unsupported JSON token.");
        }
    }

    private static void WriteString(IBufferWriter<byte> writer, string value)
    {
        WriteByte(writer, (byte)'"');
        foreach (var rune in value.EnumerateRunes())
        {
            switch (rune.Value)
            {
                case '"': WriteAscii(writer, "\\\""); break;
                case '\\': WriteAscii(writer, "\\\\"); break;
                case 0x08: WriteAscii(writer, "\\b"); break;
                case 0x09: WriteAscii(writer, "\\t"); break;
                case 0x0a: WriteAscii(writer, "\\n"); break;
                case 0x0c: WriteAscii(writer, "\\f"); break;
                case 0x0d: WriteAscii(writer, "\\r"); break;
                default:
                    if (rune.Value < 0x20)
                    {
                        WriteAscii(writer, "\\u" + rune.Value.ToString("x4", CultureInfo.InvariantCulture));
                    }
                    else
                    {
                        Span<char> chars = new char[2];
                        var count = rune.EncodeToUtf16(chars);
                        WriteBytes(writer, StrictUtf8.GetBytes(chars[..count].ToArray()));
                    }
                    break;
            }
        }
        WriteByte(writer, (byte)'"');
    }

    private static void WriteAscii(IBufferWriter<byte> writer, string value) => WriteBytes(writer, Encoding.ASCII.GetBytes(value));

    private static void WriteByte(IBufferWriter<byte> writer, byte value)
    {
        var span = writer.GetSpan(1);
        span[0] = value;
        writer.Advance(1);
    }

    private static void WriteBytes(IBufferWriter<byte> writer, ReadOnlySpan<byte> bytes)
    {
        var span = writer.GetSpan(bytes.Length);
        bytes.CopyTo(span);
        writer.Advance(bytes.Length);
    }
}
