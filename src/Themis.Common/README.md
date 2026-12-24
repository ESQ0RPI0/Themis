# Themis.Common

`Themis.Common` holds the shared building blocks of the Themis SDK: decision requests and responses, typed answers (`ChoiceAnswer`, `ScoreAnswer`, `NoulAnswer`), attributes, and JSON-ready value types.

It targets .NET 10 and has zero inference-provider or model-runtime dependencies — handy when you want to share decision contracts across domain libraries without pulling in ONNX or HTTP clients.

## Exception contract

- `ThemisException` (derives from `InvalidOperationException`) represents invalid-operation failures raised by Themis.
- `ThemisConfigurationException` and `ThemisMappingException` give you caller-actionable subtypes for configuration and answer-mapping errors, while still being catchable as `ThemisException` or `InvalidOperationException`.
- Standard .NET exceptions (argument validation, cancellation, serialization, HTTP/transport, and provider errors) keep their original types. When Themis adds context, the original exception stays on `InnerException`.

## License

Licensed under MIT. The license text is bundled inside the NuGet package.

## Troubleshooting and support

For restore, setup, or provider failures, follow the [support-report checklist](https://github.com/ESQ0RPI0/Themis/blob/master/docs/support-reporting.md).
