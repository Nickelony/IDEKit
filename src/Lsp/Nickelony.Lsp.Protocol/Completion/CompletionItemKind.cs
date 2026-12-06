namespace Nickelony.Lsp.Protocol;

/// <summary>Describes the kind of a completion item, using the LSP <c>CompletionItemKind</c> mapping.</summary>
/// <remarks>
/// The numeric values match the protocol values and are serialized as numbers. A value outside the defined
/// range stays representable as an unnamed enum value; the protocol defines no default kind, so hosts that map the kind
/// onto a library taxonomy choose their own fallback.
/// The enum can grow as a later protocol version adds a kind, so a host that switches over it keeps a default branch.
/// </remarks>
public enum CompletionItemKind
{
	/// <summary>A plain text item with no structured category; the wire value is <c>1</c>.</summary>
	Text = 1,

	/// <summary>A method of a type; the wire value is <c>2</c>.</summary>
	Method = 2,

	/// <summary>A free or standalone function; the wire value is <c>3</c>.</summary>
	Function = 3,

	/// <summary>A constructor of a type; the wire value is <c>4</c>.</summary>
	Constructor = 4,

	/// <summary>A field of a type; the wire value is <c>5</c>.</summary>
	Field = 5,

	/// <summary>A variable, such as a local or a global; the wire value is <c>6</c>.</summary>
	Variable = 6,

	/// <summary>A class, a type that groups data and behavior; the wire value is <c>7</c>.</summary>
	Class = 7,

	/// <summary>An interface, a contract that types implement; the wire value is <c>8</c>.</summary>
	Interface = 8,

	/// <summary>A module, a unit of code that groups declarations; the wire value is <c>9</c>.</summary>
	Module = 9,

	/// <summary>A property of a type, read and written like a field; the wire value is <c>10</c>.</summary>
	Property = 10,

	/// <summary>A translation unit or compilation unit; the wire value is <c>11</c>.</summary>
	Unit = 11,

	/// <summary>A value that an argument or a setting accepts; the wire value is <c>12</c>.</summary>
	Value = 12,

	/// <summary>An enumeration type; the wire value is <c>13</c>.</summary>
	Enum = 13,

	/// <summary>A reserved word of the language; the wire value is <c>14</c>.</summary>
	Keyword = 14,

	/// <summary>A snippet, a template that the item inserts; the wire value is <c>15</c>.</summary>
	Snippet = 15,

	/// <summary>A color, such as a named or hexadecimal value; the wire value is <c>16</c>.</summary>
	Color = 16,

	/// <summary>A file, such as the path of one; the wire value is <c>17</c>.</summary>
	File = 17,

	/// <summary>A reference to a symbol that is declared elsewhere; the wire value is <c>18</c>.</summary>
	Reference = 18,

	/// <summary>A folder, such as the path of one; the wire value is <c>19</c>.</summary>
	Folder = 19,

	/// <summary>A member of an enumeration; the wire value is <c>20</c>.</summary>
	EnumMember = 20,

	/// <summary>A constant, a named value that never changes; the wire value is <c>21</c>.</summary>
	Constant = 21,

	/// <summary>A struct, a value type with members; the wire value is <c>22</c>.</summary>
	Struct = 22,

	/// <summary>An event of a type; the wire value is <c>23</c>.</summary>
	Event = 23,

	/// <summary>An operator that combines or compares operands; the wire value is <c>24</c>.</summary>
	Operator = 24,

	/// <summary>A type parameter of a generic type or method; the wire value is <c>25</c>.</summary>
	TypeParameter = 25,
}
