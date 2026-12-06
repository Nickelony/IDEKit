using System.Text.Json.Serialization;

namespace Nickelony.CodeKit.LanguageFeatures.Folding;

/// <summary>Classifies what a <see cref="FoldingRange"/> hides.</summary>
/// <remarks>
/// The well-known members are the shared vocabulary. <see cref="Comment"/>,
/// <see cref="Imports"/> and <see cref="Region"/> are the kinds that the Language
/// Server Protocol names, and <see cref="None"/> is the kind of a range that names none, not a protocol kind.
/// The type is open, so <see cref="CreateCustom(string)"/> adds a kind whose identifier keeps its exact casing,
/// and <see cref="FromIdentifier(string)"/> parses a stored identifier; both give the well-known kind for a
/// well-known name. The protocol bridge
/// in <c>Nickelony.Lsp.Provider</c> keeps a kind string that a server names beyond the protocol's as a custom kind,
/// so this package stays protocol-free.
/// </remarks>
[JsonConverter(typeof(FoldingRangeKindJsonConverter))]
public sealed class FoldingRangeKind : IEquatable<FoldingRangeKind>
{
	/// <summary>The kind of a range that names none.</summary>
	public static FoldingRangeKind None { get; } = new("None");

	/// <summary>A comment.</summary>
	public static FoldingRangeKind Comment { get; } = new("Comment");

	/// <summary>A block of imports, usings or requires.</summary>
	public static FoldingRangeKind Imports { get; } = new("Imports");

	/// <summary>A region that the language marks explicitly, such as <c>#region</c> and <c>#endregion</c>.</summary>
	public static FoldingRangeKind Region { get; } = new("Region");

	private static readonly Dictionary<string, FoldingRangeKind> s_wellKnownKinds = new(StringComparer.OrdinalIgnoreCase)
	{
		[None.Identifier] = None,
		[Comment.Identifier] = Comment,
		[Imports.Identifier] = Imports,
		[Region.Identifier] = Region,
	};

	private FoldingRangeKind(string identifier) => Identifier = identifier;

	/// <summary>The stable serialized identifier for this kind.</summary>
	public string Identifier { get; }

	/// <summary>Creates a custom kind, or returns the well-known one that the identifier names.</summary>
	/// <param name="identifier">
	/// The custom identifier. After trimming, it must not be blank. An identifier that matches a well-known
	/// kind case-insensitively names that kind.
	/// </param>
	/// <returns>
	/// The well-known kind that the identifier matches case-insensitively; otherwise, an immutable custom kind;
	/// repeated calls with the same identifier produce equal (but distinct) instances.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="identifier"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The identifier is blank.</exception>
	/// <remarks>
	/// The method states a host's intent to add a kind, and <see cref="FromIdentifier(string)"/> parses a stored one.
	/// Both give the well-known member for a well-known name, so a host that declares a kind in a static initializer
	/// keeps working when a later release of the library adds a well-known member of that name.
	/// </remarks>
	public static FoldingRangeKind CreateCustom(string identifier) => FromIdentifier(identifier);

	/// <summary>Creates a kind from a serialized identifier, retaining unknown identifiers as custom kinds.</summary>
	/// <param name="identifier">The well-known or custom identifier.</param>
	/// <exception cref="ArgumentNullException"><paramref name="identifier"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The identifier is blank.</exception>
	/// <remarks>
	/// Well-known identifiers are matched case-insensitively, so a canonical protocol name with a different casing
	/// resolves to the well-known kind; any other identifier becomes a custom kind.
	/// </remarks>
	public static FoldingRangeKind FromIdentifier(string identifier)
	{
		string normalizedIdentifier = IdentifierVocabulary.Normalize(identifier);

		return s_wellKnownKinds.TryGetValue(normalizedIdentifier, out FoldingRangeKind? wellKnownKind)
			? wellKnownKind
			: new FoldingRangeKind(normalizedIdentifier);
	}

	/// <inheritdoc/>
	public bool Equals(FoldingRangeKind? other) => other is not null && StringComparer.Ordinal.Equals(Identifier, other.Identifier);

	/// <inheritdoc/>
	public override bool Equals(object? obj) => obj is FoldingRangeKind other && Equals(other);

	/// <inheritdoc/>
	public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Identifier);

	/// <inheritdoc/>
	public override string ToString() => Identifier;

	/// <summary>Compares kinds by their normalized ordinal identifiers.</summary>
	/// <param name="left">The left kind, or <see langword="null"/>.</param>
	/// <param name="right">The right kind, or <see langword="null"/>.</param>
	/// <returns>
	/// <see langword="true"/> when the kinds are equal,
	/// including two <see langword="null"/> values; otherwise, <see langword="false"/>.
	/// </returns>
	public static bool operator ==(FoldingRangeKind? left, FoldingRangeKind? right) =>
		ReferenceEquals(left, right) || (left is not null && left.Equals(right));

	/// <summary>Compares kinds by their normalized ordinal identifiers.</summary>
	/// <param name="left">The left kind, or <see langword="null"/>.</param>
	/// <param name="right">The right kind, or <see langword="null"/>.</param>
	/// <returns><see langword="true"/> when the kinds differ; otherwise, <see langword="false"/>.</returns>
	public static bool operator !=(FoldingRangeKind? left, FoldingRangeKind? right) => !(left == right);
}
