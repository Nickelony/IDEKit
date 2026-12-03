using System.Collections.Frozen;

namespace Nickelony.Toolkit.Tasks;

/// <summary>
/// Holds what the variables of a task read from the host: the folder and file it works on, the host's own values,
/// and the environment.
/// </summary>
/// <remarks>
/// <see cref="TaskVariableExpander"/> documents the variables. The record is immutable, and a collection is copied
/// when the record is constructed.
/// </remarks>
public sealed record TaskContext
{
	private static readonly IReadOnlyDictionary<string, string> s_emptyVariables = FrozenDictionary<string, string>.Empty;

	private IReadOnlyDictionary<string, string> _variables = s_emptyVariables;
	private IReadOnlyDictionary<string, string>? _environmentVariables;

	/// <summary>
	/// The folder that <c>${workspaceFolder}</c> names, and the working directory of a task
	/// that names none; <see langword="null"/> when the host has none.
	/// </summary>
	public string? WorkspaceFolderPath { get; init; }

	/// <summary>
	/// The file that <c>${file}</c> names, such as the file of the active editor; <see langword="null"/> when the host
	/// has none.
	/// </summary>
	public string? FilePath { get; init; }

	/// <summary>
	/// The variables of the host, by the name between <c>${</c> and <c>}</c>; a name here wins over a variable
	/// that the package defines.
	/// </summary>
	/// <remarks>
	/// A name may hold a colon, so <c>"config:tabSize"</c> supplies <c>${config:tabSize}</c>. A value is used
	/// as it stands and is not expanded again.
	/// </remarks>
	public IReadOnlyDictionary<string, string> Variables
	{
		get => _variables;
		init => _variables = value is null || value.Count == 0 ? s_emptyVariables : value.ToFrozenDictionary(StringComparer.Ordinal);
	}

	/// <summary>
	/// The environment that <c>${env:NAME}</c> reads, or <see langword="null"/> for the environment of the process.
	/// </summary>
	/// <remarks>
	/// A host that merged the environment of the login shell passes the merged variables here. Names compare ignoring
	/// case on Windows and exactly elsewhere, as the operating system does.
	/// </remarks>
	public IReadOnlyDictionary<string, string>? EnvironmentVariables
	{
		get => _environmentVariables;
		init =>
			_environmentVariables = value?.ToFrozenDictionary(
				OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal
			);
	}
}
