using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Editor.Problems;

/// <summary>Holds the choices of a <see cref="ProblemTracker"/>.</summary>
public sealed record ProblemTrackerOptions
{
	private static readonly ProblemGroupKind[] s_defaultGrouping = [ProblemGroupKind.Project, ProblemGroupKind.Document];

	private IReadOnlyList<ProblemGroupKind> _grouping = s_defaultGrouping;
	private DocumentIdentityPolicy _identityPolicy = new();

	/// <summary>The options that group by project and then by document.</summary>
	public static ProblemTrackerOptions Default { get; } = new();

	/// <summary>
	/// The properties the groups share, outermost first; the project and then the document by default.
	/// </summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The list is empty or names a property twice.</exception>
	public IReadOnlyList<ProblemGroupKind> Grouping
	{
		get => _grouping;
		init
		{
			ArgumentNullException.ThrowIfNull(value);

			if (value.Count == 0 || value.Distinct().Count() != value.Count)
				throw new ArgumentException("The grouping names at least one property, each once.", nameof(Grouping));

			_grouping = Array.AsReadOnly([.. value]);
		}
	}

	/// <summary>The policy that decides which spellings of a document URI name one document.</summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	public DocumentIdentityPolicy IdentityPolicy
	{
		get => _identityPolicy;
		init => _identityPolicy = value ?? throw new ArgumentNullException(nameof(IdentityPolicy));
	}
}
