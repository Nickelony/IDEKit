using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents;

/// <summary>Carries the options that the components comparing document identities share.</summary>
/// <remarks>
/// One value is shared by every component that resolves document identities, so the identity rules
/// cannot drift between them - a case-only rename would otherwise resolve differently on each side. A component handed
/// the store instead reads the resolved policy through <c>IDocumentReader.Options</c>, as the reload coordinator, the
/// draft store and the replacement applier do. The store passes the policy to each move of its file system. The
/// per-call options of a single open are <see cref="DocumentOpenOptions"/>.
/// </remarks>
public sealed record DocumentStoreOptions
{
	private DocumentOpenOptions _openDefaults = DocumentOpenOptions.Default;
	private DocumentIdentityPolicy _identityPolicy = new();

	/// <summary>
	/// The default options, which follow the operating system's identity rules and the default open options.
	/// </summary>
	public static DocumentStoreOptions Default { get; } = new();

	/// <summary>The open options that an open without options of its own uses.</summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	/// <remarks>
	/// A host sets its encoding candidates and its new-file format once here instead of on every call.
	/// An open that passes <see cref="DocumentOpenOptions"/> replaces these defaults as a whole, so the per-call value
	/// is the override.
	/// </remarks>
	public DocumentOpenOptions OpenDefaults
	{
		get => _openDefaults;
		init => _openDefaults = value ?? throw new ArgumentNullException(nameof(OpenDefaults));
	}

	/// <summary>The policy that decides which spellings of a document URI name one document.</summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	/// <remarks>
	/// Defaults to the operating system's case rule; declare the volumes whose semantics differ,
	/// for example a case-sensitive volume on macOS. The store compares documents with the policy's comparer,
	/// and decides which documents lie under a folder with the same comparer, so each part of a path is read
	/// by the case rule of the volume that holds it.
	/// </remarks>
	public DocumentIdentityPolicy IdentityPolicy
	{
		get => _identityPolicy;
		init => _identityPolicy = value ?? throw new ArgumentNullException(nameof(IdentityPolicy));
	}
}
