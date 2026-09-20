using Rldc.Common;
using Rldc.Common.Requests;

namespace Rldc.Core.Interfaces;

/// <summary>Defines a workflow that can process a named request.</summary>
public interface IWorkflow
{
    /// <summary>Gets the workflow name.</summary>
    string Name { get; }

    /// <summary>Determines whether the workflow accepts a request.</summary>
    /// <param name="request">Request to inspect.</param>
    /// <returns><see langword="true"/> when the workflow accepts the request.</returns>
    bool Matches(WorkflowRequest request);

    /// <summary>Executes the workflow.</summary>
    /// <param name="request">Request to process.</param>
    /// <param name="cancellationToken">Token used to cancel execution.</param>
    /// <returns>The workflow response.</returns>
    Task<WorkflowResponse> ExecuteAsync(WorkflowRequest request, CancellationToken cancellationToken = default);
}
