using Themis.Core;

namespace Themis.Inference.Artifacts;

internal static class HuggingFaceModelReferenceParser
{
    public static ModelArtifactReference Parse(string source, string defaultRevision)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(source);
        ArgumentException.ThrowIfNullOrWhiteSpace(defaultRevision);

        if (Uri.TryCreate(source, UriKind.Absolute, out var uri))
        {
            if (!string.Equals(uri.Host, "huggingface.co", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("The model URL must point to huggingface.co.", nameof(source));
            var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (segments.Length < 2)
                throw new ArgumentException("The Hugging Face URL must contain owner and repository.", nameof(source));
            var revision = segments.Length >= 4 && segments[2] is "tree" or "resolve"
                ? segments[3]
                : defaultRevision;
            return new ModelArtifactReference
            {
                RepositoryId = $"{segments[0]}/{segments[1]}",
                Revision = revision
            };
        }

        var parts = source.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 2)
            throw new ArgumentException("The source must be a Hugging Face URL or owner/name.", nameof(source));
        return new ModelArtifactReference { RepositoryId = source, Revision = defaultRevision };
    }
}
