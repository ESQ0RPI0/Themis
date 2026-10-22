namespace Themis.Inference.Onnx;

/// <summary>Legacy name for the RLCD ONNX tensor contract.</summary>
[Obsolete("Replace this legacy Laya ONNX contract with Themis.Inference.Onnx.RlcdOnnxModelContract from the Themis.Inference package. This compatibility API will be removed in the next major version.")]
public sealed record LayaOnnxModelContract : RlcdOnnxModelContract;
