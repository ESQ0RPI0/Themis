# Themis.Inference.Shared

`Themis.Inference.Shared` contains implementation utilities shared by Themis
inference packages, including model artifact validation, tokenizer loading,
and typed-answer mapping. It is a transitive dependency of provider packages
and is not intended as an application-facing provider API.

Install the provider package appropriate for your application instead of
referencing this package directly. Its target framework follows Themis'
supported `net10.0` line.
