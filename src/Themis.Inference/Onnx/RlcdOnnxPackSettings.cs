namespace Themis.Inference.Onnx;

/// <summary>Contains resolved values for one RLCD ONNX packing operation.</summary>
/// <param name="Source">The source repository or local directory.</param>
/// <param name="Revision">The resolved source revision.</param>
/// <param name="ModelFile">The repository-relative ONNX model path.</param>
/// <param name="TokenizerFile">The repository-relative tokenizer path.</param>
/// <param name="ConfigFile">The optional calibration configuration path.</param>
/// <param name="ManifestTemplateFile">The optional repository-relative manifest template path.</param>
/// <param name="DefaultTokenIdsInput">The configured token IDs input name.</param>
/// <param name="DefaultAttentionMaskInput">The configured attention mask input name.</param>
/// <param name="DefaultMarkerPositionsInput">The configured marker positions input name.</param>
/// <param name="DefaultMarkerMaskInput">The configured marker mask input name.</param>
/// <param name="DefaultQuestionTypeInput">The configured question type input name.</param>
/// <param name="DefaultDecisionLogitsOutput">The configured decision logits output name.</param>
/// <param name="DefaultActionLogitsOutput">The configured action logits output name.</param>
/// <param name="SequenceLength">The resolved sequence length.</param>
/// <param name="MaxOptions">The resolved maximum option count.</param>
/// <param name="ExternalDataFiles">The configured external data paths.</param>
/// <param name="IncludeFileNames">The allowed artifact names or repository paths.</param>
/// <param name="IncludeExtensions">The allowed artifact extensions.</param>
/// <param name="ExcludeFileNames">The excluded artifact names or repository paths.</param>
/// <param name="ExcludeExtensions">The excluded artifact extensions.</param>
internal sealed record RlcdOnnxPackSettings(
    string Source,
    string Revision,
    string ModelFile,
    string TokenizerFile,
    string ConfigFile,
    string? ManifestTemplateFile,
    string? DefaultTokenIdsInput,
    string? DefaultAttentionMaskInput,
    string? DefaultMarkerPositionsInput,
    string? DefaultMarkerMaskInput,
    string? DefaultQuestionTypeInput,
    string? DefaultDecisionLogitsOutput,
    string? DefaultActionLogitsOutput,
    int SequenceLength,
    int MaxOptions,
    IReadOnlyList<string> ExternalDataFiles,
    IReadOnlyList<string> IncludeFileNames,
    IReadOnlyList<string> IncludeExtensions,
    IReadOnlyList<string> ExcludeFileNames,
    IReadOnlyList<string> ExcludeExtensions);
