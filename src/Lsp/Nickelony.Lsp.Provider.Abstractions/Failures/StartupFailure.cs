namespace Nickelony.Lsp.Provider.Abstractions;

/// <summary>Describes a failure to start the language server.</summary>
public sealed record StartupFailure
{
	private readonly int _consecutiveFailures;

	/// <summary>Creates a failure with its code, its message and whether the provider stopped retrying.</summary>
	/// <param name="code">
	/// One of the <see cref="ProviderFailureCodes"/> values, which a host branches on, or a code of the host's own.
	/// </param>
	/// <param name="message">The human-readable description of the failure for display or logging.</param>
	/// <param name="isPersistent">
	/// <see langword="true"/> when the provider considers this failure terminal for the current
	/// instance and stops attempting automatic starts, so the host must intervene before the language server can run.
	/// A provider without automatic restart always reports <see langword="false"/>.
	/// </param>
	/// <param name="exception">
	/// The exception that ended the failed start attempt, or <see langword="null"/> when the failure came without one.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="code"/> or <paramref name="message"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException"><paramref name="code"/> or <paramref name="message"/> is blank.</exception>
	public StartupFailure(string code, string message, bool isPersistent, Exception? exception = null)
	{
		FailureValidation.ValidateCodeAndMessage(code, message);

		Code = code;
		Message = message;
		IsPersistent = isPersistent;
		Exception = exception;
	}

	/// <summary>The stable code of the failure, one of the <see cref="ProviderFailureCodes"/> values.</summary>
	/// <remarks>
	/// The library raises only the listed codes, and a later release may add one, so a host that branches on the code keeps
	/// a default branch. A failure that a host builds itself may carry a code of its own, which is not validated.
	/// </remarks>
	public string Code { get; }

	/// <summary>The failure description, whose exact wording is provider-defined.</summary>
	/// <remarks>
	/// The profile of a language-server provider can replace the text, and the provider raises the failure whatever the
	/// text says. A host that words the failure in its own language reads <see cref="Code"/>, <see cref="IsPersistent"/>,
	/// <see cref="ServerDisplayName"/>, <see cref="LanguageDisplayName"/> and <see cref="ConsecutiveFailures"/>
	/// instead of showing the message.
	/// </remarks>
	public string Message { get; }

	/// <summary>
	/// Whether the provider considers this failure terminal for the current instance and stops attempting
	/// automatic starts.
	/// </summary>
	public bool IsPersistent { get; }

	/// <summary>
	/// The name of the language server, such as <c>Lua language server</c>,
	/// or <see langword="null"/> when none is stated.
	/// </summary>
	/// <remarks>
	/// The name is the one the profile displays. A host words the failure in its own language
	/// from the two names, <see cref="Code"/>, <see cref="IsPersistent"/> and <see cref="ConsecutiveFailures"/>
	/// instead of showing <see cref="Message"/>.
	/// </remarks>
	public string? ServerDisplayName { get; init; }

	/// <summary>
	/// The name of the language the server serves, such as <c>Lua</c>, or <see langword="null"/> when none is stated.
	/// </summary>
	/// <remarks>
	/// The name is the one the profile displays, which a language package sets apart from the name of its server.
	/// </remarks>
	public string? LanguageDisplayName { get; init; }

	/// <summary>The number of consecutive failed start attempts, this one included; zero when no attempt ran.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is negative.</exception>
	public int ConsecutiveFailures
	{
		get => _consecutiveFailures;
		init
		{
			ArgumentOutOfRangeException.ThrowIfNegative(value);
			_consecutiveFailures = value;
		}
	}

	/// <summary>
	/// The exception that ended the failed start attempt, or <see langword="null"/> when the failure came without one.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The exception is the cause the language-server client reports for a failed start: the exception of the transport for
	/// a launch or connect failure, a connection-unavailable exception for a server that exits or a connection that is
	/// lost during startup, a response-error exception for an error answer to <c>initialize</c>, and a
	/// <see cref="TimeoutException"/> when the server does not answer <c>initialize</c> in time.
	/// </para>
	/// <para>
	/// The failure of a provider that has no client, a tracked-document replay that did not finish, and a refusal after
	/// too many restarts carry none. Use <see cref="Message"/> for display or logging rather than depending on this
	/// exception being present; it keeps the evidence for a host that wants the stack or the type.
	/// </para>
	/// </remarks>
	public Exception? Exception { get; }
}
