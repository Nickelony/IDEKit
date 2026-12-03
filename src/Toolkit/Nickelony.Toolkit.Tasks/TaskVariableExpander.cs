using System.Text;

namespace Nickelony.Toolkit.Tasks;

/// <summary>
/// Replaces the variables of a string, written <c>${name}</c>, with the values that a <see cref="TaskContext"/> holds.
/// </summary>
/// <remarks>
/// <para>
/// A name that <see cref="TaskContext.Variables"/> holds is replaced
/// with that value. Otherwise, a variable is one of these, and a variable whose source the context lacks is unresolved:
/// </para>
/// <list type="bullet">
/// <item>
/// <description>
/// <c>workspaceFolder</c> and <c>workspaceFolderBasename</c>: the folder of the workspace and its last name.
/// </description>
/// </item>
/// <item>
/// <description>
/// <c>file</c>, <c>fileDirname</c>, <c>fileBasename</c>, <c>fileBasenameNoExtension</c>, and <c>fileExtname</c>:
/// the file and its parts, the extension with its dot.
/// </description>
/// </item>
/// <item>
/// <description><c>relativeFile</c>: the file relative to the workspace folder, which needs both.</description>
/// </item>
/// <item><description><c>pathSeparator</c>: the directory separator of the platform.</description></item>
/// <item>
/// <description>
/// <c>env:NAME</c>: the environment variable, or the empty string when the environment
/// does not define it, as a shell does.
/// </description>
/// </item>
/// </list>
/// <para>
/// A <c>${</c> without a closing brace is text, and so is a pair of braces with no name between them.
/// </para>
/// </remarks>
public static class TaskVariableExpander
{
	/// <summary>Replaces each defined variable of a string, and leaves an undefined one as written.</summary>
	/// <param name="text">The string that may hold variables.</param>
	/// <param name="context">The context whose values the variables read.</param>
	/// <returns>The expanded text and the names that nothing defined.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="text"/> or <paramref name="context"/> is <see langword="null"/>.
	/// </exception>
	public static TaskVariableExpansion Expand(string text, TaskContext context)
	{
		ArgumentNullException.ThrowIfNull(text);
		ArgumentNullException.ThrowIfNull(context);

		if (!text.Contains("${", StringComparison.Ordinal))
			return new TaskVariableExpansion(text, []);

		var result = new StringBuilder(text.Length);

		List<string> unresolved = [];
		int position = 0;

		while (position < text.Length)
		{
			int open = text.IndexOf("${", position, StringComparison.Ordinal);
			int close = open < 0 ? -1 : text.IndexOf('}', open + 2);

			if (open < 0 || close < 0)
			{
				result.Append(text, position, text.Length - position);
				break;
			}

			result.Append(text, position, open - position);

			string name = text.Substring(open + 2, close - open - 2);

			if (name.Length == 0)
			{
				result.Append("${}");
			}
			else if (Resolve(name, context) is { } value)
			{
				result.Append(value);
			}
			else
			{
				result.Append(text, open, close - open + 1);

				if (!unresolved.Contains(name, StringComparer.Ordinal))
					unresolved.Add(name);
			}

			position = close + 1;
		}

		return new TaskVariableExpansion(result.ToString(), unresolved);
	}

	private static string? Resolve(string name, TaskContext context)
	{
		if (context.Variables.TryGetValue(name, out string? supplied))
			return supplied;

		if (name.StartsWith("env:", StringComparison.Ordinal))
			return ReadEnvironment(name[4..], context);

		string? folder = context.WorkspaceFolderPath;
		string? file = context.FilePath;

		return name switch
		{
			"workspaceFolder" => folder,
			"workspaceFolderBasename" => folder is null ? null : Path.GetFileName(Path.TrimEndingDirectorySeparator(folder)),
			"file" => file,
			"fileDirname" => file is null ? null : Path.GetDirectoryName(file),
			"fileBasename" => file is null ? null : Path.GetFileName(file),
			"fileBasenameNoExtension" => file is null ? null : Path.GetFileNameWithoutExtension(file),
			"fileExtname" => file is null ? null : Path.GetExtension(file),
			"relativeFile" => file is null || folder is null ? null : Path.GetRelativePath(folder, file),
			"pathSeparator" => Path.DirectorySeparatorChar.ToString(),
			_ => null,
		};
	}

	private static string ReadEnvironment(string name, TaskContext context)
	{
		if (context.EnvironmentVariables is { } variables)
			return variables.TryGetValue(name, out string? value) ? value : string.Empty;

		return Environment.GetEnvironmentVariable(name) ?? string.Empty;
	}
}
