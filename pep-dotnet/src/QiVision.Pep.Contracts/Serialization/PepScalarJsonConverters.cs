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
        return new Sha256Digest(value.StartsWith("sha256:", StringComparison.Ordinal) ? value[7..] : value);
    }

    public override void Write(Utf8JsonWriter writer, Sha256Digest value, JsonSerializerOptions options) =>
        writer.WriteStringValue($"sha256:{value.Hex}");
}

internal abstract class StringIdJsonConverter<T> : JsonConverter<T>
{
    protected abstract T Parse(string value);

    public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        Parse(reader.GetString() ?? throw new JsonException($"{typeof(T).Name} is null."));

    public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value?.ToString());
}

internal sealed class OperationIdJsonConverter : StringIdJsonConverter<OperationId>
{
    protected override OperationId Parse(string value) => new(Guid.Parse(value.StartsWith("op-", StringComparison.Ordinal) ? value[3..] : value));
}

internal sealed class PublishOperationIdJsonConverter : StringIdJsonConverter<PublishOperationId>
{
    protected override PublishOperationId Parse(string value) => new(Guid.Parse(value.StartsWith("pubop-", StringComparison.Ordinal) ? value[6..] : value));
}

internal sealed class EventIdJsonConverter : StringIdJsonConverter<EventId>
{
    protected override EventId Parse(string value) => new(Guid.Parse(value.StartsWith("event-", StringComparison.Ordinal) ? value[6..] : value));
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
