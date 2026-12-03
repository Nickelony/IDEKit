namespace Nickelony.Toolkit.FileOperations;

/// <summary>
/// The name rules that decide which files of one folder nest under another file of it, such as <c>Counter.razor.cs</c>
/// under <c>Counter.razor</c>.
/// </summary>
/// <remarks>
/// <para>
/// Nesting is one level deep. A file that two rules put under different parents goes under the parent
/// of the earlier rule, a file whose parent is nested itself goes under that parent's parent, and files whose parents
/// go round in a circle nest under none. A name compares by the <see cref="PathComparison"/> of the policy.
/// </para>
/// <para>
/// <see cref="Default"/> covers the files that .NET user interface markup, designers and T4 templates generate,
/// the outputs of TypeScript, JavaScript and the CSS preprocessors, the environment files of <c>appsettings.json</c>,
/// and the lock files of <c>package.json</c>. A host adds its own rules to <see cref="DefaultRules"/>.
/// </para>
/// </remarks>
public sealed class FileNestingPolicy
{
	private readonly CompiledRule[] _rules;
	private readonly StringComparison _pathComparison;
	private readonly StringComparer _comparer;

	/// <summary>Creates a policy.</summary>
	/// <param name="rules">The rules, in the order that decides between two parents of one file.</param>
	/// <param name="pathComparison">
	/// How names compare, or <see langword="null"/> for the assumption for the current platform.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="rules"/> or a rule, its parent or its children is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// The rules are unusable when one of the following holds:
	/// <list type="bullet">
	/// <item><description>A rule has no children.</description></item>
	/// <item><description>A pattern is empty.</description></item>
	/// <item><description>A parent holds more than one <c>*</c>.</description></item>
	/// <item><description>A child holds <c>${capture}</c> more than once.</description></item>
	/// <item><description>A parent with a <c>*</c> has a child without <c>${capture}</c>.</description></item>
	/// <item><description>A parent without a <c>*</c> has a child with it.</description></item>
	/// </list>
	/// </exception>
	public FileNestingPolicy(IEnumerable<FileNestingRule> rules, LocalPathComparisonPolicy? pathComparison = null)
	{
		ArgumentNullException.ThrowIfNull(rules);

		LocalPathComparisonPolicy policy = pathComparison ?? LocalPathComparisonPolicy.ForCurrentPlatform;

		PathComparison = policy;

		_pathComparison = policy.Comparison;
		_comparer = policy.Comparer;

		FileNestingRule[] list = [.. rules];
		List<CompiledRule> compiled = new(list.Length);

		foreach (FileNestingRule rule in list)
		{
			ArgumentNullException.ThrowIfNull(rule);
			ArgumentNullException.ThrowIfNull(rule.Parent);
			ArgumentNullException.ThrowIfNull(rule.Children);

			compiled.Add(Compile(rule));
		}

		_rules = [.. compiled];
		Rules = list;
	}

	/// <summary>
	/// The rules for the files that .NET and web tools generate from another file, which <see cref="Default"/> uses.
	/// </summary>
	public static IReadOnlyList<FileNestingRule> DefaultRules { get; } =
	[
		new("*.razor", ["${capture}.razor.cs", "${capture}.razor.css", "${capture}.razor.scss", "${capture}.razor.js"]),
		new("*.cshtml", ["${capture}.cshtml.cs", "${capture}.cshtml.css", "${capture}.cshtml.js"]),
		new("*.xaml", ["${capture}.xaml.cs", "${capture}.xaml.vb"]),
		new("*.axaml", ["${capture}.axaml.cs"]),
		new("*.aspx", ["${capture}.aspx.cs", "${capture}.aspx.vb", "${capture}.aspx.designer.cs", "${capture}.aspx.designer.vb"]),
		new("*.ascx", ["${capture}.ascx.cs", "${capture}.ascx.vb", "${capture}.ascx.designer.cs", "${capture}.ascx.designer.vb"]),
		new("*.master", ["${capture}.master.cs", "${capture}.master.vb", "${capture}.master.designer.cs", "${capture}.master.designer.vb"]),
		new("*.asax", ["${capture}.asax.cs", "${capture}.asax.vb"]),
		new("*.cs", ["${capture}.designer.cs", "${capture}.resx"]),
		new("*.vb", ["${capture}.designer.vb", "${capture}.resx"]),
		new("*.resx", ["${capture}.designer.cs", "${capture}.designer.vb"]),
		new("*.settings", ["${capture}.designer.cs", "${capture}.designer.vb"]),
		new("*.tt", ["${capture}.cs", "${capture}.generated.cs", "${capture}.vb"]),
		new("*.edmx", ["${capture}.designer.cs"]),
		new("*.xsd", ["${capture}.designer.cs"]),
		new("*.ts", ["${capture}.d.ts", "${capture}.js", "${capture}.js.map", "${capture}.d.ts.map"]),
		new("*.tsx", ["${capture}.js", "${capture}.js.map"]),
		new("*.mts", ["${capture}.mjs", "${capture}.mjs.map", "${capture}.d.mts"]),
		new("*.cts", ["${capture}.cjs", "${capture}.cjs.map", "${capture}.d.cts"]),
		new("*.js", ["${capture}.js.map", "${capture}.min.js", "${capture}.min.js.map", "${capture}.d.ts"]),
		new("*.jsx", ["${capture}.js", "${capture}.js.map"]),
		new("*.mjs", ["${capture}.mjs.map"]),
		new("*.cjs", ["${capture}.cjs.map"]),
		new("*.scss", ["${capture}.css", "${capture}.css.map", "${capture}.min.css"]),
		new("*.sass", ["${capture}.css", "${capture}.css.map", "${capture}.min.css"]),
		new("*.less", ["${capture}.css", "${capture}.css.map", "${capture}.min.css"]),
		new("*.css", ["${capture}.css.map", "${capture}.min.css"]),
		new("appsettings.json", ["appsettings.*.json"]),
		new("tsconfig.json", ["tsconfig.*.json"]),
		new("package.json", ["package-lock.json", "yarn.lock", "pnpm-lock.yaml"]),
	];

	/// <summary>The policy of <see cref="DefaultRules"/>, comparing names as the current platform does.</summary>
	public static FileNestingPolicy Default { get; } = new(DefaultRules);

	/// <summary>The rules of the policy.</summary>
	public IReadOnlyList<FileNestingRule> Rules { get; }

	/// <summary>How the names compare.</summary>
	public LocalPathComparisonPolicy PathComparison { get; }

	/// <summary>Finds the file each nested file of a folder goes under.</summary>
	/// <param name="names">The file names of one folder.</param>
	/// <returns>
	/// The name of the parent for each nested name, spelled as in <paramref name="names"/>; a name that nests
	/// under no file is absent.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="names"/> is <see langword="null"/>.</exception>
	public IReadOnlyDictionary<string, string> GetParents(IReadOnlyCollection<string> names)
	{
		ArgumentNullException.ThrowIfNull(names);

		Dictionary<string, string> present = new(_comparer);

		foreach (string name in names)
			_ = present.TryAdd(name, name);

		Dictionary<string, List<string>> candidates = new(_comparer);

		foreach (string child in present.Values)
		{
			List<string>? found = null;

			foreach (string candidate in GetParentCandidates(child))
			{
				if (present.TryGetValue(candidate, out string? parent) && !_comparer.Equals(parent, child))
					(found ??= []).Add(parent);
			}

			if (found is not null)
				candidates[child] = found;
		}

		Dictionary<string, string> parents = new(_comparer);

		foreach ((string child, List<string> found) in candidates)
		{
			if (GetTopParent(child, found, candidates) is { } top)
				parents[child] = top;
		}

		return parents;
	}

	/// <summary>Names the files that a file would nest under if they existed, without reading a folder.</summary>
	/// <param name="name">The name of the file.</param>
	/// <returns>
	/// The names of the possible parents in the order of the rules, or an empty list when no rule applies.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
	public IReadOnlyList<string> GetParentCandidates(string name)
	{
		ArgumentNullException.ThrowIfNull(name);

		List<string> candidates = [];

		foreach (CompiledRule rule in _rules)
		{
			foreach (NameMatcher child in rule.Children)
			{
				if (!child.TryMatch(name, _pathComparison, out string? capture))
					continue;

				string? parent = rule.Parent.Substitute(capture);

				if (parent is not null && !_comparer.Equals(parent, name) && !candidates.Contains(parent, _comparer))
					candidates.Add(parent);
			}
		}

		return candidates;
	}

	/// <summary>Returns the names that nested files take when their parent is renamed, so they stay under it.</summary>
	/// <param name="names">The file names of the folder, which include the parent.</param>
	/// <param name="parentName">The name the parent has.</param>
	/// <param name="newParentName">The name the parent gets.</param>
	/// <returns>
	/// The new name of each file that a rule names from the capture of the parent's name,
	/// spelled as in <paramref name="names"/> and followed down a chain of parents. A file is absent when the new
	/// parent name does not match its rule, or when the rule names the file without the capture.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="names"/>, <paramref name="parentName"/> or <paramref name="newParentName"/>
	/// is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// For example, <c>Clicker.razor.cs</c> replaces <c>Counter.razor.cs</c>
	/// when <c>Counter.razor</c> becomes <c>Clicker.razor</c>, and <c>package-lock.json</c>, which its rule names
	/// without the capture, is absent.
	/// </remarks>
	public IReadOnlyDictionary<string, string> GetFollowingNames(IReadOnlyCollection<string> names, string parentName, string newParentName)
	{
		ArgumentNullException.ThrowIfNull(names);
		ArgumentNullException.ThrowIfNull(parentName);
		ArgumentNullException.ThrowIfNull(newParentName);

		Dictionary<string, string> present = new(_comparer);

		foreach (string name in names)
			_ = present.TryAdd(name, name);

		Dictionary<string, string> following = new(_comparer);
		HashSet<string> visited = new(_comparer) { parentName };
		Queue<(string Name, string NewName)> pending = new();

		pending.Enqueue((parentName, newParentName));

		while (pending.TryDequeue(out (string Name, string NewName) current))
		{
			foreach ((string old, string renamed) in GetFollowingPairs(current.Name, current.NewName))
			{
				if (
					!present.TryGetValue(old, out string? spelled)
					|| !visited.Add(spelled)
					|| string.Equals(spelled, renamed, StringComparison.Ordinal)
				)
				{
					continue;
				}

				following[spelled] = renamed;
				pending.Enqueue((spelled, renamed));
			}
		}

		return following;
	}

	private static CompiledRule Compile(FileNestingRule rule)
	{
		if (rule.Children.Count == 0)
			throw new ArgumentException($"The rule for \"{rule.Parent}\" has no children.", nameof(rule));

		var parent = NameMatcher.ParseParent(rule.Parent);
		List<NameMatcher> children = [];

		foreach (string text in rule.Children)
		{
			var child = NameMatcher.ParseChild(text);

			if (parent.HasCapture != child.HasCapture)
			{
				throw new ArgumentException(
					parent.HasCapture
						? $"The child \"{text}\" of \"{rule.Parent}\" needs ${{capture}}, because the parent has a *."
						: $"The child \"{text}\" of \"{rule.Parent}\" cannot use ${{capture}}, because the parent has no *.",

					nameof(rule)
				);
			}

			children.Add(child);
		}

		return new CompiledRule(parent, [.. children]);
	}

	// The names that a rule gives the files under a parent, before and after the parent is renamed; only a rule with a capture follows.
	private IEnumerable<(string Name, string NewName)> GetFollowingPairs(string parentName, string newParentName)
	{
		foreach (CompiledRule rule in _rules)
		{
			if (
				!rule.Parent.HasCapture
				|| !rule.Parent.TryMatch(parentName, _pathComparison, out string? capture)
				|| !rule.Parent.TryMatch(newParentName, _pathComparison, out string? newCapture)
			)
			{
				continue;
			}

			foreach (NameMatcher child in rule.Children)
			{
				if (child.Substitute(capture) is { } name && child.Substitute(newCapture) is { } renamed)
					yield return (name, renamed);
			}
		}
	}

	// Of the parents a file could nest under, the first that is nested under none; when each is nested, the top of the chain of the first, or none
	// when the chain goes round in a circle.
	private string? GetTopParent(string child, List<string> found, Dictionary<string, List<string>> candidates)
	{
		foreach (string parent in found)
		{
			if (!candidates.ContainsKey(parent))
				return parent;
		}

		HashSet<string> seen = new(_comparer) { child };
		string at = found[0];

		while (candidates.TryGetValue(at, out List<string>? above))
		{
			if (!seen.Add(at))
				return null;

			at = above.FirstOrDefault(parent => !candidates.ContainsKey(parent)) ?? above[0];
		}

		return _comparer.Equals(at, child) ? null : at;
	}

	private sealed record CompiledRule(NameMatcher Parent, NameMatcher[] Children);
}
