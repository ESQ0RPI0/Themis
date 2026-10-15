namespace Themis.TestSupport;

/// <summary>Identifies the public Laya ONNX model variant used by integration tests.</summary>
public enum LayaIntegrationModelVariant
{
    /// <summary>The repository's default full-precision ONNX model.</summary>
    Default,

    /// <summary>The repository's compact INT8 ONNX model.</summary>
    Int8
}
