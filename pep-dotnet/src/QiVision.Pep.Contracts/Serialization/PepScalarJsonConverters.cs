using System.Text.Json;
using System.Text.Json.Serialization;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Identity;

namespace QiVision.Pep.Contracts.Serialization;

internal sealed class Sha256DigestJsonConverter : JsonConverter<Sha256Digest>
{
    public override Sha256Digest Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var value = reader.GetString() ?? throw new JsonException("SHA-256 value is null.");
        if (!value.StartsWith("sha256:", StringComparison.Ordinal))
        {
            throw new JsonException("SHA-256 machine values must use the 'sha256:' prefix.");
        }

        try
        {
            return new Sha256Digest(value["sha256:".Length..]);
        }
        catch (ArgumentException exception)
        {
            throw new JsonException("SHA-256 machine value is invalid.", exception);
        }
    }

    public override void Write(Utf8JsonWriter writer, Sha256Digest value, JsonSerializerOptions options) =>
        writer.WriteStringValue($"sha256:{value.Hex}");
}

internal abstract class StringIdJsonConverter<T> : JsonConverter<T>
{
    protected abstract T Parse(string value);

    public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var value = reader.GetString() ?? throw new JsonException($"{typeof(T).Name} is null.");
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new JsonException($"{typeof(T).Name} must not be empty.");
        }

        try
        {
            return Parse(value);
        }
        catch (Exception exception) when (exception is ArgumentException or FormatException)
        {
            throw new JsonException($"{typeof(T).Name} machine value is invalid.", exception);
        }
    }

    public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value?.ToString());
}

internal sealed class OperationIdJsonConverter : StringIdJsonConverter<OperationId>
{
    protected override OperationId Parse(string value) =>
        new(Guid.Parse(RequirePrefix(value, "op-")));

    private static string RequirePrefix(string value, string prefix) =>
        value.StartsWith(prefix, StringComparison.Ordinal)
            ? value[prefix.Length..]
            : throw new FormatException($"Operation ID must use the '{prefix}' prefix.");
}

internal sealed class PublishOperationIdJsonConverter : StringIdJsonConverter<PublishOperationId>
{
    protected override PublishOperationId Parse(string value) =>
        new(Guid.Parse(RequirePrefix(value, "pubop-")));

    private static string RequirePrefix(string value, string prefix) =>
        value.StartsWith(prefix, StringComparison.Ordinal)
            ? value[prefix.Length..]
            : throw new FormatException($"Publish operation ID must use the '{prefix}' prefix.");
}

internal sealed class EventIdJsonConverter : StringIdJsonConverter<EventId>
{
    protected override EventId Parse(string value) =>
        new(Guid.Parse(RequirePrefix(value, "event-")));

    private static string RequirePrefix(string value, string prefix) =>
        value.StartsWith(prefix, StringComparison.Ordinal)
            ? value[prefix.Length..]
            : throw new FormatException($"Event ID must use the '{prefix}' prefix.");
}

internal sealed class BuildRecordIdJsonConverter : StringIdJsonConverter<BuildRecordId>
{
    protected override BuildRecordId Parse(string value) => new(value);
}

internal sealed class CandidateIdJsonConverter : StringIdJsonConverter<CandidateId>
{
    protected override CandidateId Parse(string value) => new(value);
}

internal sealed class DistributionIdJsonConverter : StringIdJsonConverter<DistributionId>
{
    protected override DistributionId Parse(string value) => new(value);
}

internal sealed class PublicationIdJsonConverter : StringIdJsonConverter<PublicationId>
{
    protected override PublicationId Parse(string value) => new(value);
}
