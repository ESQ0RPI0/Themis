# Themis.Engine.Parameterless

This non-packable project is an isolated experiment for Engine workflows that
need named functions with no model-supplied arguments. It is separate from
`Themis.Maf`: MAF function registration and decision-inference tools have their
own contracts.

The current registry stores synchronous and asynchronous delegates, exposes
the registered names, and invokes a selected function with a cancellation
token. Its shape is experimental and should not be treated as a stable public
package contract.
