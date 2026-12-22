# Licensing

Themis' original source code and documentation are licensed under MIT; see
[`LICENSE`](https://github.com/ESQ0RPI0/Themis/blob/master/LICENSE). Each Themis NuGet package declares the `MIT` SPDX license
expression and includes that license text. MIT allows use, modification,
redistribution, and sale, provided the copyright and permission notice remain
with copies or substantial portions. It is provided without warranty or
liability.

That license covers Themis' own work; it does not change the terms for package
dependencies, model weights, tokenizers, or other external assets. The pinned
RLCD ONNX and GGUF sources declare Apache-2.0, and their model files are
acquired separately rather than shipped in Themis NuGet packages. The built-in
packers preserve root-level `LICENSE`, `LICENCE`, `NOTICE`, `COPYING`, and
`COPYRIGHT` files (including common extensions and suffixes) when those files
are present in the source repository. This is a convenience, not a license
check: before redistributing a bundle, verify the terms for every included
artifact and add any required notices that the source does not provide as
files. The optional `Themis.Inference.WinML` package depends on
`Microsoft.Windows.AI.MachineLearning`, which has separate Microsoft terms.

The MIT license is intentionally permissive and is not a promise that every
model or dependency can be redistributed under MIT. Themis does not train models
or grant rights to assets selected by an application author. MIT does not
contain an express patent grant or grant trademark rights. If explicit patent
terms are important, consider Apache-2.0 only after confirming the project has
the rights to relicense every contribution.
