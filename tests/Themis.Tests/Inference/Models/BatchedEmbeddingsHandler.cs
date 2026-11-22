using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Themis.Tests;

/// <summary>Returns fixed-size embedding vectors for batched embeddings integration tests.</summary>
internal sealed class BatchedEmbeddingsHandler : HttpMessageHandler
{
    /// <summary>Gets the number of requests processed.</summary>
    public int RequestCount { get; private set; }

    /// <summary>Gets the number of sequences in the last request.</summary>
    public int InputCount { get; private set; }

    /// <summary>Gets the total tokens in the last request.</summary>
    public int InputTokenCount { get; private set; }

    /// <inheritdoc />
    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        RequestCount++;
        var requestContent = request.Content
            ?? throw new InvalidDataException("The test request did not contain JSON content.");
        using var document = await JsonDocument.ParseAsync(
            await requestContent.ReadAsStreamAsync(cancellationToken),
            cancellationToken: cancellationToken);
        var content = document.RootElement.GetProperty("content");
        InputCount = content.GetArrayLength();
        InputTokenCount = 0;
        var results = content.EnumerateArray().Select((tokens, index) =>
        {
            InputTokenCount = checked(InputTokenCount + tokens.GetArrayLength());
            var embeddings = Enumerable.Range(0, tokens.GetArrayLength())
                .Select(_ => new float[64])
                .ToArray();
            return new { index, embedding = embeddings };
        }).ToArray();

        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = JsonContent.Create(results)
        };
    }
}
