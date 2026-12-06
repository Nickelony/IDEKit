namespace Nickelony.Lsp.Provider.Abstractions;

/// <summary>Describes a workspace file watcher that could not be started or recovered.</summary>
/// <remarks>
/// While external workspace changes are not forwarded, language features for open editor files may remain available.
/// </remarks>
public sealed record WorkspaceFileWatchFailure
{
	/// <summary>
	/// Creates a failure with its code, its message and the root folder that it applies to, when it has one.
	/// </summary>
	/// <param name="code">One of the <see cref="ProviderFailureCodes"/> values, which a host branches on.</param>
	/// <param name="message">The human-readable description of the failure for display or logging.</param>
	/// <param name="workspaceRootFolderPath">
	/// The workspace root folder path the failure applies to, or <see langword="null"/> when the failure is not tied
	/// to a specific root.
	/// </param>
	/// <param name="exception">
	/// The exception the watcher raised, or <see langword="null"/> when the failure came without one.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="code"/> or <paramref name="message"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException"><paramref name="code"/> or <paramref name="message"/> is blank.</exception>
	public WorkspaceFileWatchFailure(string code, string message, string? workspaceRootFolderPath = null, Exception? exception = null)
	{
		FailureValidation.ValidateCodeAndMessage(code, message);

		Code = code;
		Message = message;
		WorkspaceRootFolderPath = workspaceRootFolderPath;
		Exception = exception;
	}

	/// <summary>The stable code of the failure, one of the <see cref="ProviderFailureCodes"/> values.</summary>
	public string Code { get; }

	/// <summary>The failure description, whose exact wording is provider-defined.</summary>
	public string Message { get; }

	/// <summary>
	/// The workspace root folder path the failure applies to, or <see langword="null"/> when the failure is not tied
	/// to a specific root.
	/// </summary>
	public string? WorkspaceRootFolderPath { get; }

	/// <summary>
	/// The name of the language server of the provider that reports the failure, such as <c>Lua language server</c>,
	/// or <see langword="null"/> when none is stated.
	/// </summary>
	/// <remarks>
	/// The name is the one the profile displays. A host words the failure in its own language from the two names,
	/// <see cref="Code"/> and <see cref="WorkspaceRootFolderPath"/> instead of showing <see cref="Message"/>.
	/// </remarks>
	public string? ServerDisplayName { get; init; }

	/// <summary>
	/// The name of the language the server serves, such as <c>Lua</c>, or <see langword="null"/> when none is stated.
	/// </summary>
	/// <remarks>
	/// The name is the one the profile displays, which a language package sets apart from the name of its server.
	/// </remarks>
	public string? LanguageDisplayName { get; init; }

	/// <summary>
	/// The exception the watcher raised, or <see langword="null"/> when the failure came without one.
	/// </summary>
	/// <remarks>
	/// Use <see cref="Message"/> for display or logging rather than depending on this exception being present;
	/// it keeps the evidence for a host that wants the stack or the type.
	/// </remarks>
	public Exception? Exception { get; }
}
