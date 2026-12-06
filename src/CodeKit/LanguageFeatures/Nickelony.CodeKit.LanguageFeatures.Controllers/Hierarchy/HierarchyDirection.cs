namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Hierarchy;

/// <summary>Names which side of an item a <see cref="HierarchyTree"/> lists below it.</summary>
/// <remarks>
/// The enum can grow as a hierarchy tree lists another side of an item, and an existing value keeps its meaning.
/// </remarks>
public enum HierarchyDirection
{
	/// <summary>The callers of the item.</summary>
	IncomingCalls = 1,

	/// <summary>The callees of the item.</summary>
	OutgoingCalls = 2,

	/// <summary>The types the item extends or implements.</summary>
	Supertypes = 3,

	/// <summary>The types that extend or implement the item.</summary>
	Subtypes = 4,
}
