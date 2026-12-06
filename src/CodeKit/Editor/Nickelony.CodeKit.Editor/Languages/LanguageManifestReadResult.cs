using System.Diagnostics.CodeAnalysis;

namespace Nickelony.CodeKit.Editor.Languages;

/// <summary>
/// The outcome of reading the manifest of an extension: the language definitions, or the issue that stopped the read.
/// </summary>
public sealed class LanguageManifestReadResult
{
	internal LanguageManifestReadResult(IReadOnlyList<LanguageDefinition>? definitions, LanguageReadIssue? issue)
	{
		Definitions = definitions;
		Issue = issue;
	}

	/// <summary>
	/// One definition per entry of <c>languages</c>, in the order of the manifest, or <see langword="null"/> when
	/// <see cref="Issue"/> is set.
	/// </summary>
	public IReadOnlyList<LanguageDefinition>? Definitions { get; }

	/// <summary>The problem that stopped the read, or <see langword="null"/> when <see cref="Definitions"/> is set.</summary>
	public LanguageReadIssue? Issue { get; }

	/// <summary>Whether the read produced definitions, which are none for a manifest that contributes no language.</summary>
	[MemberNotNullWhen(true, nameof(Definitions))]
	[MemberNotNullWhen(false, nameof(Issue))]
	public bool Succeeded => Definitions is not null;
}
