namespace Nickelony.Toolkit.Subprocess;

/// <summary>Configures how <see cref="LoginShellEnvironmentReader"/> starts the login shell.</summary>
public sealed record LoginShellEnvironmentOptions
{
	private readonly TimeSpan _timeout = TimeSpan.FromSeconds(10);

	/// <summary>Gets the options with every member at its default.</summary>
	public static LoginShellEnvironmentOptions Default { get; } = new();

	/// <summary>
	/// The longest the read waits for the shell, which a slow profile can hold up; the default is ten seconds.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">
	/// The value is not positive or is longer than <see cref="int.MaxValue"/> milliseconds.
	/// </exception>
	/// <remarks>
	/// A read that times out ends as <see cref="LoginShellEnvironmentOutcome.TimedOut"/>
	/// and changes nothing, so the host goes on with the environment it was started with.
	/// </remarks>
	public TimeSpan Timeout
	{
		get => _timeout;
		init =>
			_timeout =
				value <= TimeSpan.Zero || value.TotalMilliseconds > int.MaxValue
					? throw new ArgumentOutOfRangeException(
						nameof(Timeout),
						value,
						"The timeout must be positive and at most int.MaxValue milliseconds."
					)
					: value;
	}

	/// <summary>
	/// The path of the shell to read, or <see langword="null"/> to take the shell the <c>SHELL</c> variable names.
	/// </summary>
	/// <remarks>
	/// Without a usable <c>SHELL</c>, the read falls back to <c>/bin/zsh</c> on macOS, then to <c>/bin/bash</c>
	/// where it exists, then to <c>/bin/sh</c>.
	/// </remarks>
	public string? ShellPath { get; init; }
}
