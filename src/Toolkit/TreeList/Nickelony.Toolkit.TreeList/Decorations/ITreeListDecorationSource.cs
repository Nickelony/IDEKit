namespace Nickelony.Toolkit.TreeList;

/// <summary>
/// Supplies the decorations of the rows by the key of the tree, and tells the controller when they changed.
/// </summary>
/// <typeparam name="TKey">The type of the key of an item.</typeparam>
/// <remarks>
/// <para>
/// A package that knows only keys, such as the paths of a repository status, decorates a tree with no knowledge
/// of its items. The controller reads <see cref="GetDecoration"/> on its own thread for each row it shows, so the call
/// returns from memory, and it reads again after <see cref="DecorationsChanged"/>, which repaints the rows and reloads
/// no item.
/// </para>
/// <para>
/// The decoration of a key replaces the one that the item carries in its descriptor.
/// A row with neither takes the kind of the strongest propagating decoration below it, which the controller finds
/// through the <see cref="ITreeListAncestorSource{TKey}"/> of the item source.
/// </para>
/// <para>
/// Members added after 1.0 arrive as default interface members, so a source that the host wrote keeps compiling.
/// </para>
/// </remarks>
public interface ITreeListDecorationSource<TKey>
	where TKey : notnull
{
	/// <summary>Raised after some decorations changed, on any thread.</summary>
	/// <remarks>
	/// The controller hands the event to its dispatcher, as it does a change of the items, and reads the decorations
	/// of its rows again.
	/// </remarks>
	event EventHandler? DecorationsChanged;

	/// <summary>Returns the decoration of an item.</summary>
	/// <param name="key">The key of the item.</param>
	/// <returns>The decoration, or <see langword="null"/> for an item with none.</returns>
	TreeListDecoration? GetDecoration(TKey key);

	/// <summary>Returns the keys whose decorations propagate to the rows above them.</summary>
	/// <returns>
	/// The keys of the items that carry a decoration with <see cref="TreeListDecoration.PropagateKindToAncestors"/>
	/// and a kind other than <see cref="TreeListDecorationKind.None"/>; none by default.
	/// </returns>
	/// <remarks>
	/// The controller reads the keys again after each change, and asks the ancestor source
	/// for the ancestors of each, so a source that propagates nothing keeps the default and costs nothing.
	/// </remarks>
	IReadOnlyList<TKey> GetPropagatingKeys() => [];
}
