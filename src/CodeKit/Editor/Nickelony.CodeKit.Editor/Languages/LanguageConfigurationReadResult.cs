using System.Diagnostics.CodeAnalysis;

namespace Nickelony.CodeKit.Editor.Languages;

/// <summary>
/// The outcome of reading a <c>language-configuration.json</c>: the configuration, or the issue that stopped the read.
/// </summary>
public sealed class LanguageConfigurationReadResult
{
	internal LanguageConfigurationReadResult(LanguageConfiguration? configuration, LanguageReadIssue? issue)
	{
		Configuration = configuration;
		Issue = issue;
	}

	/// <summary>The configuration that the file declares, or <see langword="null"/> when <see cref="Issue"/> is set.</summary>
	public LanguageConfiguration? Configuration { get; }

	/// <summary>The problem that stopped the read, or <see langword="null"/> when <see cref="Configuration"/> is set.</summary>
	public LanguageReadIssue? Issue { get; }

	/// <summary>Whether the read produced a configuration.</summary>
	[MemberNotNullWhen(true, nameof(Configuration))]
	[MemberNotNullWhen(false, nameof(Issue))]
	public bool Succeeded => Configuration is not null;
}
