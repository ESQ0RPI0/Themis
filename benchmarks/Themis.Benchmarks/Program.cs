using BenchmarkDotNet.Running;
using Themis.Benchmarks;

BenchmarkSwitcher.FromAssembly(typeof(RlcdGgufDecisionHeadBenchmarks).Assembly).Run(args);
