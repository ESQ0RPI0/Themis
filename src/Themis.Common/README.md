# Themis.Common

`Themis.Common` contains the shared public contracts for the Themis typed-decision
SDK: decision requests and responses, typed answers, attributes, and
serialization-ready value types.

The package targets .NET 10. It has no inference-provider or model-runtime
dependency.

## Exceptions

The package exposes `ThemisException`, derived from
`InvalidOperationException`, for invalid-operation failures raised by Themis.
`ThemisConfigurationException` and `ThemisMappingException` identify
configuration and mapping failures while remaining catchable as either
`ThemisException` or `InvalidOperationException`.

Argument validation, cancellation, transport, serialization, and provider
errors retain their standard .NET exception types. When Themis adds context to
an originating exception, it remains available through `InnerException`.

## License

`Themis.Common` is licensed under MIT. The package includes the Themis license
text; this does not change the terms of packages that depend on it.
