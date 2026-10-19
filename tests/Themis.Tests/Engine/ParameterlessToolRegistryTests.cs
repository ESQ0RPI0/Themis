using Themis.Engine.Parameterless;
using Themis.Common.Exceptions;

namespace Themis.Tests;

[TestClass]
public sealed class ParameterlessToolRegistryTests
{
    [TestMethod]
    public async Task InvokeAsync_WhenToolIsRegistered_ReturnsToolResult()
    {
        var registry = new ParameterlessToolRegistry();
        registry.Register("status", static () => "ready");

        var result = await registry.InvokeAsync("status", CancellationToken.None);

        Assert.AreEqual("ready", result);
    }

    [TestMethod]
    public async Task InvokeAsync_WhenAsyncToolIsRegistered_ReturnsToolResult()
    {
        var registry = new ParameterlessToolRegistry();
        registry.RegisterAsync("status", static _ => Task.FromResult<object?>("ready"));

        var result = await registry.InvokeAsync("status", CancellationToken.None);

        Assert.AreEqual("ready", result);
    }

    [TestMethod]
    public void Register_WhenToolNameIsAlreadyRegistered_ThrowsThemisException()
    {
        var registry = new ParameterlessToolRegistry();
        registry.Register("status", static () => "ready");

        Assert.ThrowsExactly<ThemisException>(() =>
            registry.Register("status", static () => "busy"));
    }

    [TestMethod]
    public async Task InvokeAsync_WhenToolNameIsUnknown_ThrowsKeyNotFoundException()
    {
        var registry = new ParameterlessToolRegistry();

        await Assert.ThrowsExactlyAsync<KeyNotFoundException>(() =>
            registry.InvokeAsync("unknown", CancellationToken.None).AsTask());
    }

    [TestMethod]
    public async Task InvokeAsync_WhenCancellationIsRequested_DoesNotRunTool()
    {
        var registry = new ParameterlessToolRegistry();
        var toolInvocations = 0;
        registry.Register("status", () =>
        {
            toolInvocations++;
            return "ready";
        });
        using var cancellationSource = new CancellationTokenSource();
        await cancellationSource.CancelAsync();

        await Assert.ThrowsExactlyAsync<OperationCanceledException>(() =>
            registry.InvokeAsync("status", cancellationSource.Token).AsTask());

        Assert.AreEqual(0, toolInvocations);
    }
}
