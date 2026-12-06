using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization;

namespace Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;

/// <summary>Classifies a <see cref="DocumentSymbol"/>, and a workspace symbol, by its language construct.</summary>
/// <remarks>
/// The well-known members are the shared vocabulary. A member with a protocol <c>SymbolKind</c>
/// identifier mirrors it one-to-one, and <see cref="Generic"/> and <see cref="Section"/>, which the protocol lacks,
/// are never produced from a protocol value. The type is open, so <see cref="CreateCustom(string)"/> adds
/// a kind whose identifier keeps its exact casing, and <see cref="FromIdentifier(string)"/> resolves a well-known
/// name to its kind. The protocol bridge lives in <c>Nickelony.Lsp.Provider</c>, so this package stays protocol-free,
/// and a host that switches over a kind keeps a default branch for the kinds it does not draw.
/// </remarks>
[JsonConverter(typeof(DocumentSymbolKindJsonConverter))]
public sealed class DocumentSymbolKind : IEquatable<DocumentSymbolKind>
{
	/// <summary>The presentation fallback for a symbol whose producer cannot supply a kind.</summary>
	/// <remarks>
	/// This is not an LSP kind. A protocol kind that this package does not define maps to this member
	/// at the protocol boundary, and a producer that cannot supply a kind uses it directly.
	/// </remarks>
	public static DocumentSymbolKind Generic { get; } = new("Generic");

	/// <summary>
	/// A named part of a document that no code construct declares, such as a section header of a script
	/// or a configuration file.
	/// </summary>
	public static DocumentSymbolKind Section { get; } = new("Section");

	/// <summary>A whole file.</summary>
	public static DocumentSymbolKind File { get; } = new("File");

	/// <summary>A module, a unit of code that groups declarations.</summary>
	public static DocumentSymbolKind Module { get; } = new("Module");

	/// <summary>A named scope that groups declarations.</summary>
	public static DocumentSymbolKind Namespace { get; } = new("Namespace");

	/// <summary>A package, a distributable unit that groups modules.</summary>
	public static DocumentSymbolKind Package { get; } = new("Package");

	/// <summary>A class, a type that groups data and behavior.</summary>
	public static DocumentSymbolKind Class { get; } = new("Class");

	/// <summary>A method of a type.</summary>
	public static DocumentSymbolKind Method { get; } = new("Method");

	/// <summary>A property of a type, read and written like a field.</summary>
	public static DocumentSymbolKind Property { get; } = new("Property");

	/// <summary>A field of a type.</summary>
	public static DocumentSymbolKind Field { get; } = new("Field");

	/// <summary>A constructor of a type.</summary>
	public static DocumentSymbolKind Constructor { get; } = new("Constructor");

	/// <summary>An enumeration type.</summary>
	public static DocumentSymbolKind Enum { get; } = new("Enum");

	/// <summary>An interface, a contract that types implement.</summary>
	public static DocumentSymbolKind Interface { get; } = new("Interface");

	/// <summary>A function that belongs to no type.</summary>
	public static DocumentSymbolKind Function { get; } = new("Function");

	/// <summary>A variable, such as a local or a global.</summary>
	public static DocumentSymbolKind Variable { get; } = new("Variable");

	/// <summary>A constant, a named value that never changes.</summary>
	public static DocumentSymbolKind Constant { get; } = new("Constant");

	/// <summary>A string value or literal.</summary>
	[SuppressMessage("Design", "CA1720:Identifier contains type name", Justification = "The member name mirrors the LSP SymbolKind contract.")]
	public static DocumentSymbolKind String { get; } = new("String");

	/// <summary>A numeric value or literal.</summary>
	public static DocumentSymbolKind Number { get; } = new("Number");

	/// <summary>A Boolean value or literal.</summary>
	public static DocumentSymbolKind Boolean { get; } = new("Boolean");

	/// <summary>A sequence of values.</summary>
	public static DocumentSymbolKind Array { get; } = new("Array");

	/// <summary>An object, a collection of named members.</summary>
	[SuppressMessage("Design", "CA1720:Identifier contains type name", Justification = "The member name mirrors the LSP SymbolKind contract.")]
	public static DocumentSymbolKind Object { get; } = new("Object");

	/// <summary>A key, the name of an entry in a map or an object.</summary>
	public static DocumentSymbolKind Key { get; } = new("Key");

	/// <summary>A <see langword="null"/> value.</summary>
	public static DocumentSymbolKind Null { get; } = new("Null");

	/// <summary>A member of an enumeration.</summary>
	public static DocumentSymbolKind EnumMember { get; } = new("EnumMember");

	/// <summary>A struct, a value type with members.</summary>
	public static DocumentSymbolKind Struct { get; } = new("Struct");

	/// <summary>An event of a type.</summary>
	public static DocumentSymbolKind Event { get; } = new("Event");

	/// <summary>An operator that combines or compares operands.</summary>
	public static DocumentSymbolKind Operator { get; } = new("Operator");

	/// <summary>A type parameter of a generic type or method.</summary>
	public static DocumentSymbolKind TypeParameter { get; } = new("TypeParameter");

	private static readonly Dictionary<string, DocumentSymbolKind> s_wellKnownKinds = new(StringComparer.OrdinalIgnoreCase)
	{
		[Generic.Identifier] = Generic,
		[Section.Identifier] = Section,
		[File.Identifier] = File,
		[Module.Identifier] = Module,
		[Namespace.Identifier] = Namespace,
		[Package.Identifier] = Package,
		[Class.Identifier] = Class,
		[Method.Identifier] = Method,
		[Property.Identifier] = Property,
		[Field.Identifier] = Field,
		[Constructor.Identifier] = Constructor,
		[Enum.Identifier] = Enum,
		[Interface.Identifier] = Interface,
		[Function.Identifier] = Function,
		[Variable.Identifier] = Variable,
		[Constant.Identifier] = Constant,
		[String.Identifier] = String,
		[Number.Identifier] = Number,
		[Boolean.Identifier] = Boolean,
		[Array.Identifier] = Array,
		[Object.Identifier] = Object,
		[Key.Identifier] = Key,
		[Null.Identifier] = Null,
		[EnumMember.Identifier] = EnumMember,
		[Struct.Identifier] = Struct,
		[Event.Identifier] = Event,
		[Operator.Identifier] = Operator,
		[TypeParameter.Identifier] = TypeParameter,
	};

	private DocumentSymbolKind(string identifier) => Identifier = identifier;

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
	/// <example>
	/// <code>
	/// DocumentSymbolKind kind = DocumentSymbolKind.CreateCustom("vendor.chapter");
	/// </code>
	/// </example>
	public static DocumentSymbolKind CreateCustom(string identifier) => FromIdentifier(identifier);

	/// <summary>Creates a kind from a serialized identifier, retaining unknown identifiers as custom kinds.</summary>
	/// <param name="identifier">The well-known or custom identifier.</param>
	/// <exception cref="ArgumentNullException"><paramref name="identifier"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The identifier is blank.</exception>
	/// <remarks>
	/// Well-known identifiers are matched case-insensitively, so a canonical protocol name with a different casing
	/// resolves to the well-known kind; any other identifier becomes a custom kind.
	/// </remarks>
	public static DocumentSymbolKind FromIdentifier(string identifier)
	{
		string normalizedIdentifier = IdentifierVocabulary.Normalize(identifier);

		return s_wellKnownKinds.TryGetValue(normalizedIdentifier, out DocumentSymbolKind? wellKnownKind)
			? wellKnownKind
			: new DocumentSymbolKind(normalizedIdentifier);
	}

	/// <inheritdoc/>
	public bool Equals(DocumentSymbolKind? other) => other is not null && StringComparer.Ordinal.Equals(Identifier, other.Identifier);

	/// <inheritdoc/>
	public override bool Equals(object? obj) => obj is DocumentSymbolKind other && Equals(other);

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
	public static bool operator ==(DocumentSymbolKind? left, DocumentSymbolKind? right) =>
		ReferenceEquals(left, right) || (left is not null && left.Equals(right));

	/// <summary>Compares kinds by their normalized ordinal identifiers.</summary>
	/// <param name="left">The left kind, or <see langword="null"/>.</param>
	/// <param name="right">The right kind, or <see langword="null"/>.</param>
	/// <returns><see langword="true"/> when the kinds differ; otherwise, <see langword="false"/>.</returns>
	public static bool operator !=(DocumentSymbolKind? left, DocumentSymbolKind? right) => !(left == right);
}
