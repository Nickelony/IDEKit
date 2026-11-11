using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents;

/// <summary>Carries the options that the components comparing document identities share.</summary>
/// <remarks>
/// One value is shared by every component that resolves document identities, so the identity rules cannot drift
/// between them - a case-only rename would otherwise resolve differently on each side. A component handed the store instead reads the resolved
/// policy through <c>IDocumentReader.Options</c>. The local file system takes the <see cref="DocumentIdentityPolicy.FileDefault"/> value alone.
/// The per-call options of a single open are <c>DocumentOpenOptions</c>.
/// </remarks>
public sealed record DocumentStoreOptions
{
	public static DocumentStoreOptions Default { get; } = new();

	/// <summary>The policy that decides which spellings of a document URI name one document.</summary>
	/// <remarks>
	/// Defaults to the operating system's case rule; declare the volumes whose semantics differ, for example a case-sensitive
	/// volume on macOS. The store compares documents with the policy's comparer, and decides the containment of a directory operation
	/// by its <see cref="DocumentIdentityPolicy.FileDefault"/>.
	/// </remarks>
	public DocumentIdentityPolicy DocumentIdentity { get; init; } = new();
}
