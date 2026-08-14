using System.Text.Json;
using System.Text.Json.Serialization;

namespace QiVision.Pep.Contracts.Serialization;

public static class PepContractJson
{
    public const string SchemaVersion = "pep.application/v0.1";

    public static JsonSerializerOptions Options { get; } = CreateOptions();

    private static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            DictionaryKeyPolicy = JsonNamingPolicy.SnakeCaseLower,
            PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            WriteIndented = false
        };
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower, allowIntegerValues: false));
        options.Converters.Add(new Sha256DigestJsonConverter());
        options.Converters.Add(new OperationIdJsonConverter());
        options.Converters.Add(new PublishOperationIdJsonConverter());
        options.Converters.Add(new EventIdJsonConverter());
        options.Converters.Add(new BuildRecordIdJsonConverter());
        options.Converters.Add(new CandidateIdJsonConverter());
        options.Converters.Add(new DistributionIdJsonConverter());
        options.Converters.Add(new PublicationIdJsonConverter());
        return options;
    }
}
