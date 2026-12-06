using System.Diagnostics.CodeAnalysis;

namespace Nickelony.Lsp.Protocol;

/// <summary>
/// Describes the kind of a symbol in a document-symbol, workspace-symbol, or call or type hierarchy entry,
/// using the LSP <c>SymbolKind</c> mapping.
/// </summary>
/// <remarks>
/// The numeric values match the protocol values and are serialized as numbers. A value outside the defined range stays
/// representable as an unnamed enum value so a newer server does not invalidate a response. Hosts that map the kind
/// onto a library taxonomy choose their own fallback, because the protocol defines no default symbol kind.
/// The enum can grow as a later protocol version adds a kind, so a host that switches over it keeps a default branch.
/// </remarks>
public enum SymbolKind
{
	/// <summary>A whole file; the wire value is <c>1</c>.</summary>
	File = 1,

	/// <summary>A module, a unit of code that groups declarations; the wire value is <c>2</c>.</summary>
	Module = 2,

	/// <summary>A named scope that groups declarations; the wire value is <c>3</c>.</summary>
	Namespace = 3,

	/// <summary>A package, a distributable unit that groups modules; the wire value is <c>4</c>.</summary>
	Package = 4,

	/// <summary>A class, a type that groups data and behavior; the wire value is <c>5</c>.</summary>
	Class = 5,

	/// <summary>A method of a type; the wire value is <c>6</c>.</summary>
	Method = 6,

	/// <summary>A property of a type, read and written like a field; the wire value is <c>7</c>.</summary>
	Property = 7,

	/// <summary>A field of a type; the wire value is <c>8</c>.</summary>
	Field = 8,

	/// <summary>A constructor of a type; the wire value is <c>9</c>.</summary>
	Constructor = 9,

	/// <summary>An enumeration type; the wire value is <c>10</c>.</summary>
	Enum = 10,

	/// <summary>An interface, a contract that types implement; the wire value is <c>11</c>.</summary>
	Interface = 11,

	/// <summary>A function that belongs to no type; the wire value is <c>12</c>.</summary>
	Function = 12,

	/// <summary>A variable, such as a local or a global; the wire value is <c>13</c>.</summary>
	Variable = 13,

	/// <summary>A constant, a named value that never changes; the wire value is <c>14</c>.</summary>
	Constant = 14,

	/// <summary>A string value or literal; the wire value is <c>15</c>.</summary>
	[SuppressMessage("Naming", "CA1720:Identifier contains type name", Justification = "The member name mirrors the LSP SymbolKind wire contract.")]
	String = 15,

	/// <summary>A numeric value or literal; the wire value is <c>16</c>.</summary>
	Number = 16,

	/// <summary>A Boolean value or literal; the wire value is <c>17</c>.</summary>
	Boolean = 17,

	/// <summary>A sequence of values; the wire value is <c>18</c>.</summary>
	Array = 18,

	/// <summary>An object, a collection of named members; the wire value is <c>19</c>.</summary>
	[SuppressMessage("Naming", "CA1720:Identifier contains type name", Justification = "The member name mirrors the LSP SymbolKind wire contract.")]
	Object = 19,

	/// <summary>A key, the name of an entry in a map or an object; the wire value is <c>20</c>.</summary>
	Key = 20,

	/// <summary>A <see langword="null"/> value; the wire value is <c>21</c>.</summary>
	Null = 21,

	/// <summary>A member of an enumeration; the wire value is <c>22</c>.</summary>
	EnumMember = 22,

	/// <summary>A struct, a value type with members; the wire value is <c>23</c>.</summary>
	Struct = 23,

	/// <summary>An event of a type; the wire value is <c>24</c>.</summary>
	Event = 24,

	/// <summary>An operator that combines or compares operands; the wire value is <c>25</c>.</summary>
	Operator = 25,

	/// <summary>A type parameter of a generic type or method; the wire value is <c>26</c>.</summary>
	TypeParameter = 26,
}
