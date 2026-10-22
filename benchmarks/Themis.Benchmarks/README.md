# Themis performance benchmarks

Run the local GGUF decision-head allocation and latency benchmark with:

```powershell
dotnet run -c Release --project .\benchmarks\Themis.Benchmarks\Themis.Benchmarks.csproj -- --filter "*RlcdGgufDecisionHeadBenchmarks*"
```

The benchmark suite includes a deterministic synthetic, one-layer GGUF head with the production hidden size and varying token sequence lengths, plus ONNX tensor-to-row conversion across representative shapes. BenchmarkDotNet reports time and managed allocations; model/provider setup is outside the measured methods. Compare results on the same machine and runtime. GPU integration timings remain in the opt-in `GpuPerformance` MSTest category and are diagnostic rather than pass/fail thresholds.
