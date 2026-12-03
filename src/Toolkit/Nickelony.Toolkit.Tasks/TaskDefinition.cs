using System.Collections.Frozen;

namespace Nickelony.Toolkit.Tasks;

/// <summary>
/// Describes a task: a tool to run with its arguments, folder, and environment, and the matchers that read its output.
/// </summary>
/// <remarks>
/// <para>
/// The command, each argument, the working directory,
/// each value of the environment and the <see cref="ProblemMatcher.BaseDirectory"/> of each matcher may hold variables,
/// which <see cref="TaskVariableExpander"/> documents and <see cref="TaskRunner"/> expands before it starts the tool.
/// </para>
/// <para>
/// The record is immutable, and its collections are copied when it is constructed. A record compares
/// its collections by reference, so two definitions are equal only when they share their collections.
/// </para>
/// </remarks>
public sealed record TaskDefinition
{
	private static readonly IReadOnlyList<string> s_emptyArguments = [];
	private static readonly IReadOnlyList<ProblemMatcher> s_emptyMatchers = [];
	private static readonly IReadOnlyDictionary<string, string> s_emptyEnvironment = FrozenDictionary<string, string>.Empty;

	private readonly string _name = string.Empty;
	private readonly string _command = string.Empty;

	private IReadOnlyList<string> _argumentList = s_emptyArguments;
	private IReadOnlyList<ProblemMatcher> _matchers = s_emptyMatchers;
	private IReadOnlyDictionary<string, string> _environmentVariables = s_emptyEnvironment;

	/// <summary>The name of the task, which a host shows and which names the source of its problems.</summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The value is blank.</exception>
	public required string Name
	{
		get => _name;
		init
		{
			ArgumentNullException.ThrowIfNull(value, nameof(Name));
			_name = string.IsNullOrWhiteSpace(value) ? throw new ArgumentException("The name must not be blank.", nameof(Name)) : value;
		}
	}

	/// <summary>
	/// The executable to run; a name without a folder is searched
	/// for as <see cref="Subprocess.ProcessRunRequest.FileName"/> describes.
	/// </summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The value is blank.</exception>
	public required string Command
	{
		get => _command;
		init
		{
			ArgumentNullException.ThrowIfNull(value, nameof(Command));
			_command = string.IsNullOrWhiteSpace(value) ? throw new ArgumentException("The command must not be blank.", nameof(Command)) : value;
		}
	}

	/// <summary>
	/// The arguments of the command, one entry for each argument, which the runtime escapes for the platform.
	/// </summary>
	/// <exception cref="ArgumentException">The collection contains a <see langword="null"/> entry.</exception>
	public IReadOnlyList<string> ArgumentList
	{
		get => _argumentList;
		init
		{
			if (value is null || value.Count == 0)
			{
				_argumentList = s_emptyArguments;
				return;
			}

			string[] arguments = [.. value];

			if (arguments.Any(static argument => argument is null))
				throw new ArgumentException("The argument list must not contain null entries.", nameof(ArgumentList));

			_argumentList = Array.AsReadOnly(arguments);
		}
	}

	/// <summary>
	/// The folder the tool runs in, or <see langword="null"/> for <see cref="TaskContext.WorkspaceFolderPath"/>.
	/// </summary>
	/// <remarks>
	/// Without a workspace folder either, the tool inherits the working directory of the host.
	/// </remarks>
	public string? WorkingDirectory { get; init; }

	/// <summary>
	/// The environment variables to add or replace for the tool, or an empty collection when none are requested.
	/// </summary>
	public IReadOnlyDictionary<string, string> EnvironmentVariables
	{
		get => _environmentVariables;
		init => _environmentVariables = value is null || value.Count == 0 ? s_emptyEnvironment : value.ToFrozenDictionary();
	}

	/// <summary>
	/// The matchers that read each line of the output, which together give the problems of a run; none by default.
	/// </summary>
	/// <exception cref="ArgumentException">The collection contains a <see langword="null"/> entry.</exception>
	public IReadOnlyList<ProblemMatcher> Matchers
	{
		get => _matchers;
		init
		{
			if (value is null || value.Count == 0)
			{
				_matchers = s_emptyMatchers;
				return;
			}

			ProblemMatcher[] matchers = [.. value];

			if (matchers.Any(static matcher => matcher is null))
				throw new ArgumentException("The matchers must not contain null entries.", nameof(Matchers));

			_matchers = Array.AsReadOnly(matchers);
		}
	}

	/// <summary>
	/// Whether the tool keeps running and prints its problems in cycles, as a compiler
	/// in watch mode does; defaults to <see langword="false"/>.
	/// </summary>
	/// <remarks>
	/// A run of a background task ends when its token is canceled. The task needs
	/// a matcher with <see cref="ProblemMatcher.Background"/>, and <see cref="TaskRunner"/> rejects one without.
	/// </remarks>
	public bool IsBackground { get; init; }
}
