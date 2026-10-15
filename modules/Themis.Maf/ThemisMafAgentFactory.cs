using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

namespace Themis.Maf;

/// <summary>Creates Microsoft Agent Framework agents backed by Themis.</summary>
public sealed class ThemisMafAgentFactory(IChatClient chatClient)
{
    private readonly IChatClient _chatClient = chatClient ?? throw new ArgumentNullException(nameof(chatClient));

    /// <summary>Creates a chat-backed MAF agent.</summary>
    /// <param name="configure">A configuration action for the agent.</param>
    /// <returns>A Microsoft Agent Framework agent.</returns>
    public AIAgent Create(Action<ChatClientAgent> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        var agent = new ChatClientAgent(_chatClient);
        configure(agent);
        return agent;
    }
}
