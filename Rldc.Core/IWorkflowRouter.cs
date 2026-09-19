using Rldc.Common;

namespace Rldc.Core;

/// <summary>Routes requests to matching workflows.</summary>
public interface IWorkflowRouter
{
    /// <summary>Routes and executes a workflow request.</summary>
    /// <param name="request">Request to route.</param>
    /// <param name="cancellationToken">Token used to cancel execution.</param>
    /// <returns>The workflow response.</returns>
    Task<WorkflowResponse> RouteAsync(WorkflowRequest request, CancellationToken cancellationToken = default);
}
