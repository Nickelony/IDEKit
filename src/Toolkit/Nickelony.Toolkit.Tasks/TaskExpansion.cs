namespace Nickelony.Toolkit.Tasks;

/// <summary>
/// Expands the strings of one task with one context, and keeps the names of the variables that nothing defined.
/// </summary>
internal sealed class TaskExpansion
{
	private readonly List<string> _unresolvedVariables = [];

	internal TaskExpansion(TaskContext context) => Context = context;

	internal TaskContext Context { get; }

	internal IReadOnlyList<string> UnresolvedVariables => _unresolvedVariables;

	internal string Expand(string text)
	{
		TaskVariableExpansion expansion = TaskVariableExpander.Expand(text, Context);

		foreach (string name in expansion.UnresolvedVariables)
		{
			if (!_unresolvedVariables.Contains(name, StringComparer.Ordinal))
				_unresolvedVariables.Add(name);
		}

		return expansion.Text;
	}
}
