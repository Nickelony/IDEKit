using System.Text.Json.Serialization;

namespace Nickelony.CodeKit.LanguageFeatures.Completion;

/// <summary>Identifies the semantic category of a completion item for icon and styling purposes.</summary>
/// <remarks>
/// The well-known members are the shared vocabulary. A member with a protocol <c>CompletionItemKind</c>
/// identifier mirrors it one-to-one, and a member without one, such as <see cref="Namespace"/>,
/// is never produced from a protocol value. The type is open, so <see cref="CreateCustom(string)"/> adds a category
/// whose identifier keeps its exact casing, and <see cref="FromIdentifier(string)"/> resolves a well-known name
/// to its category. The protocol bridge lives in <c>Nickelony.Lsp.Provider</c>, so this package stays protocol-free;
/// <see cref="Generic"/> is the fallback, not an LSP kind.
/// </remarks>
[JsonConverter(typeof(CompletionItemKindJsonConverter))]
public sealed class CompletionItemKind : IEquatable<CompletionItemKind>
{
	/// <summary>The presentation fallback for a completion item whose producer cannot supply a category.</summary>
	/// <remarks>
	/// This is not an LSP kind. An unrecognized protocol value maps to this member at the protocol boundary,
	/// and a producer that cannot supply a category uses it directly.
	/// </remarks>
	public static CompletionItemKind Generic { get; } = new("Generic");

	/// <summary>A plain text completion item with no structured semantic category.</summary>
	public static CompletionItemKind Text { get; } = new("Text");

	/// <summary>A method of a type.</summary>
	public static CompletionItemKind Method { get; } = new("Method");

	/// <summary>A free or standalone function.</summary>
	public static CompletionItemKind Function { get; } = new("Function");

	/// <summary>A constructor of a type.</summary>
	public static CompletionItemKind Constructor { get; } = new("Constructor");

	/// <summary>A field of a type.</summary>
	public static CompletionItemKind Field { get; } = new("Field");

	/// <summary>A variable, such as a local or a global.</summary>
	public static CompletionItemKind Variable { get; } = new("Variable");

	/// <summary>A class, a type that groups data and behavior.</summary>
	public static CompletionItemKind Class { get; } = new("Class");

	/// <summary>An interface, a contract that types implement.</summary>
	public static CompletionItemKind Interface { get; } = new("Interface");

	/// <summary>A module, a unit of code that groups declarations.</summary>
	public static CompletionItemKind Module { get; } = new("Module");

	/// <summary>A property of a type, read and written like a field.</summary>
	public static CompletionItemKind Property { get; } = new("Property");

	/// <summary>A translation unit or compilation unit.</summary>
	public static CompletionItemKind Unit { get; } = new("Unit");

	/// <summary>A value that an argument or a setting accepts.</summary>
	public static CompletionItemKind Value { get; } = new("Value");

	/// <summary>An enumeration type.</summary>
	public static CompletionItemKind Enum { get; } = new("Enum");

	/// <summary>A reserved word of the language.</summary>
	public static CompletionItemKind Keyword { get; } = new("Keyword");

	/// <summary>A snippet, a template that the item inserts.</summary>
	public static CompletionItemKind Snippet { get; } = new("Snippet");

	/// <summary>A color, such as a named or hexadecimal value.</summary>
	public static CompletionItemKind Color { get; } = new("Color");

	/// <summary>A file, such as the path of one.</summary>
	public static CompletionItemKind File { get; } = new("File");

	/// <summary>A reference to a symbol that is declared elsewhere.</summary>
	public static CompletionItemKind Reference { get; } = new("Reference");

	/// <summary>A folder, such as the path of one.</summary>
	public static CompletionItemKind Folder { get; } = new("Folder");

	/// <summary>A member of an enumeration.</summary>
	public static CompletionItemKind EnumMember { get; } = new("EnumMember");

	/// <summary>A constant, a named value that never changes.</summary>
	public static CompletionItemKind Constant { get; } = new("Constant");

	/// <summary>A struct, a value type with members.</summary>
	public static CompletionItemKind Struct { get; } = new("Struct");

	/// <summary>An event of a type.</summary>
	public static CompletionItemKind Event { get; } = new("Event");

	/// <summary>An operator that combines or compares operands.</summary>
	public static CompletionItemKind Operator { get; } = new("Operator");

	/// <summary>A type parameter of a generic type or method.</summary>
	public static CompletionItemKind TypeParameter { get; } = new("TypeParameter");

	/// <summary>A sequence of values.</summary>
	public static CompletionItemKind Array { get; } = new("Array");

	/// <summary>A named part of a document, such as a section header.</summary>
	public static CompletionItemKind Section { get; } = new("Section");

	/// <summary>A directive that instructs a preprocessor or a compiler.</summary>
	public static CompletionItemKind Directive { get; } = new("Directive");

	/// <summary>A parameter of a function or method.</summary>
	public static CompletionItemKind Parameter { get; } = new("Parameter");

	/// <summary>A named scope that groups declarations.</summary>
	public static CompletionItemKind Namespace { get; } = new("Namespace");

	private static readonly Dictionary<string, CompletionItemKind> s_wellKnownKinds = new(StringComparer.OrdinalIgnoreCase)
	{
		[Generic.Identifier] = Generic,
		[Text.Identifier] = Text,
		[Method.Identifier] = Method,
		[Function.Identifier] = Function,
		[Constructor.Identifier] = Constructor,
		[Field.Identifier] = Field,
		[Variable.Identifier] = Variable,
		[Class.Identifier] = Class,
		[Interface.Identifier] = Interface,
		[Module.Identifier] = Module,
		[Property.Identifier] = Property,
		[Unit.Identifier] = Unit,
		[Value.Identifier] = Value,
		[Enum.Identifier] = Enum,
		[Keyword.Identifier] = Keyword,
		[Snippet.Identifier] = Snippet,
		[Color.Identifier] = Color,
		[File.Identifier] = File,
		[Reference.Identifier] = Reference,
		[Folder.Identifier] = Folder,
		[EnumMember.Identifier] = EnumMember,
		[Constant.Identifier] = Constant,
		[Struct.Identifier] = Struct,
		[Event.Identifier] = Event,
		[Operator.Identifier] = Operator,
		[TypeParameter.Identifier] = TypeParameter,
		[Array.Identifier] = Array,
		[Section.Identifier] = Section,
		[Directive.Identifier] = Directive,
		[Parameter.Identifier] = Parameter,
		[Namespace.Identifier] = Namespace,
	};

	private CompletionItemKind(string identifier) => Identifier = identifier;

	/// <summary>The stable serialized identifier for this completion category.</summary>
	public string Identifier { get; }

	/// <summary>Creates a custom completion category, or returns the well-known one that the identifier names.</summary>
	/// <param name="identifier">
	/// The custom identifier. After trimming, it must not be blank. An identifier that matches a well-known
	/// category case-insensitively names that category.
	/// </param>
	/// <returns>
	/// The well-known category that the identifier matches case-insensitively; otherwise, an immutable custom
	/// completion category; repeated calls with the same identifier produce equal (but distinct) instances.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="identifier"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The identifier is blank.</exception>
	/// <remarks>
	/// The method states a host's intent to add a category, and <see cref="FromIdentifier(string)"/> parses a stored one.
	/// Both give the well-known member for a well-known name, so a host that declares a category in a static initializer
	/// keeps working when a later release of the library adds a well-known member of that name.
	/// </remarks>
	/// <example>
	/// <code>
	/// CompletionItemKind kind = CompletionItemKind.CreateCustom("vendor.type");
	/// </code>
	/// </example>
	public static CompletionItemKind CreateCustom(string identifier) => FromIdentifier(identifier);

	/// <summary>
	/// Creates a category from a serialized identifier, retaining unknown identifiers as custom categories.
	/// </summary>
	/// <param name="identifier">The well-known or custom identifier.</param>
	/// <exception cref="ArgumentNullException"><paramref name="identifier"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The identifier is blank.</exception>
	/// <remarks>
	/// Well-known identifiers are matched case-insensitively, so a canonical protocol name with a different casing
	/// resolves to the well-known category; any other identifier becomes a custom category.
	/// </remarks>
	public static CompletionItemKind FromIdentifier(string identifier)
	{
		string normalizedIdentifier = IdentifierVocabulary.Normalize(identifier);

		return s_wellKnownKinds.TryGetValue(normalizedIdentifier, out CompletionItemKind? wellKnownKind)
			? wellKnownKind
			: new CompletionItemKind(normalizedIdentifier);
	}

	/// <inheritdoc/>
	public bool Equals(CompletionItemKind? other) => other is not null && StringComparer.Ordinal.Equals(Identifier, other.Identifier);

	/// <inheritdoc/>
	public override bool Equals(object? obj) => obj is CompletionItemKind other && Equals(other);

	/// <inheritdoc/>
	public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Identifier);

	/// <inheritdoc/>
	public override string ToString() => Identifier;

	/// <summary>Compares completion categories by their normalized ordinal identifiers.</summary>
	/// <param name="left">The left category, or <see langword="null"/>.</param>
	/// <param name="right">The right category, or <see langword="null"/>.</param>
	/// <returns>
	/// <see langword="true"/> when the categories are equal,
	/// including two <see langword="null"/> values; otherwise, <see langword="false"/>.
	/// </returns>
	public static bool operator ==(CompletionItemKind? left, CompletionItemKind? right) =>
		ReferenceEquals(left, right) || (left is not null && left.Equals(right));

	/// <summary>Compares completion categories by their normalized ordinal identifiers.</summary>
	/// <param name="left">The left category, or <see langword="null"/>.</param>
	/// <param name="right">The right category, or <see langword="null"/>.</param>
	/// <returns><see langword="true"/> when the categories differ; otherwise, <see langword="false"/>.</returns>
	public static bool operator !=(CompletionItemKind? left, CompletionItemKind? right) => !(left == right);
}
