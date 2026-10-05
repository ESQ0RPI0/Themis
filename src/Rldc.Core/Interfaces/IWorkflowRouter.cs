using Rldc.Common;
using Rldc.Common.Requests;

namespace Rldc.Core.Interfaces;

/// <summary>Routes requests to matching workflows.</summary>
public interface IWorkflowRouter
{
    /// <summary>Routes and executes a workflow request.</summary>
    /// <param name="request">Request to route.</param>
    /// <param name="cancellationToken">Token used to cancel execution.</param>
    /// <returns>The workflow response.</returns>
    Task<WorkflowResponse> RouteAsync(WorkflowRequest request, CancellationToken cancellationToken = default);
}
