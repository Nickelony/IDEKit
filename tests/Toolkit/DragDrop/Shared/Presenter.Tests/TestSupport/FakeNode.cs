using System.Collections.ObjectModel;

#if AVALONIADRAGDROP
namespace Nickelony.Toolkit.DragDrop.Avalonia.Tests;
#else
namespace Nickelony.Toolkit.DragDrop.Wpf.Tests;
#endif // AVALONIADRAGDROP

/// <summary>A node of the trees the tests drag in: a group holds a list of children, and a leaf holds none.</summary>
/// <param name="name">The name of the node.</param>
/// <param name="isGroup">Whether the node holds a list of children.</param>
internal sealed class FakeNode(string name, bool isGroup = false)
{
	/// <summary>The name of the node.</summary>
	public string Name { get; } = name;

	/// <summary>The children of a group, or <see langword="null"/> for a leaf.</summary>
	public ObservableCollection<FakeNode>? Children { get; } = isGroup ? [] : null;

	/// <inheritdoc/>
	public override string ToString() => Name;
}
