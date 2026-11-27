using System.Text.Json;
using System.Text.Json.Serialization;

namespace RiktigRefactor.FuzzTesting.Corpus;

/// <summary>The JSON format of a corpus entry file, shared by reading and writing.</summary>
static class CorpusJson
{
    public static JsonSerializerOptions Options { get; } = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };
}
