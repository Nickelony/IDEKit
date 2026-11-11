namespace Nickelony.Toolkit.Commands.Mcp;

/// <summary>Carries the failure that stopped the accept loop of a <see cref="CommandMcpServer"/>.</summary>
public sealed class AcceptLoopStoppedEventArgs : EventArgs
{
	/// <param name="exception">The failure that stopped the loop.</param>
	/// <exception cref="ArgumentNullException"><paramref name="exception"/> is <see langword="null"/>.</exception>
	public AcceptLoopStoppedEventArgs(Exception exception)
	{
		ArgumentNullException.ThrowIfNull(exception);
		Exception = exception;
	}

	/// <summary>The failure that stopped the loop.</summary>
	public Exception Exception { get; }
}
