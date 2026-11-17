namespace Themis.Verdict.Tool;

/// <summary>Defines one built-in Verdict command beneath a command group.</summary>
internal interface IVerdictCommand
{
    /// <summary>Gets the command group, such as <c>evaluate</c> or <c>diagnose</c>.</summary>
    string Group { get; }

    /// <summary>Gets the command name within its group.</summary>
    string Name { get; }

    /// <summary>Gets the short description shown by help.</summary>
    string Description { get; }

    /// <summary>Gets the usage line shown by command help.</summary>
    string Usage { get; }

    /// <summary>Executes the command with its arguments and cancellation token.</summary>
    /// <param name="args">Arguments following the group and command names.</param>
    /// <param name="cancellationToken">Token used to cancel command work.</param>
    /// <returns>The process exit code.</returns>
    Task<int> ExecuteAsync(string[] args, CancellationToken cancellationToken);
}
