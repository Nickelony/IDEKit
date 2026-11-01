using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents;

/// <summary>Carries the options that the components comparing document identities share.</summary>
/// <remarks>
/// One value is shared by every component that resolves document identities, so the path comparison cannot drift
/// between them - a case-only rename would otherwise resolve differently on each side. A component handed the store instead reads the resolved
/// policy through <c>IDocumentReader.Options</c>. The local file system takes the <see cref="PathComparison"/> value alone. The per-call options
/// of a single open are <c>DocumentOpenOptions</c>.
/// </remarks>
public sealed record DocumentStoreOptions
{
	public static DocumentStoreOptions Default { get; } = new();

	/// <summary>The comparison used for document identity paths.</summary>
	/// <remarks>
	/// Defaults to the operating system's comparison; supply an explicit value when the file system's semantics differ, for example a case-sensitive
	/// volume on macOS.
	/// </remarks>
	public LocalPathComparisonPolicy PathComparison { get; init; } = LocalPathComparisonPolicy.ForCurrentPlatform;
}
