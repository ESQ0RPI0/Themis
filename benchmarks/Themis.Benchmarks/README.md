# Themis.Benchmarks

BenchmarkDotNet microbenchmarks for Themis' hot paths — currently covering the local GGUF decision head (deterministic synthetic one-layer head across token sequence lengths) and ONNX tensor-to-row conversion.

```powershell
dotnet run -c Release --project .\benchmarks\Themis.Benchmarks\Themis.Benchmarks.csproj -- --filter "*RlcdGgufDecisionHeadBenchmarks*"
```

Model and provider initialization happens outside the measured methods, and results include both execution time and managed allocations. Always compare numbers on the same machine and runtime. For GPU timings, use the opt-in `GpuPerformance` MSTest category instead.
