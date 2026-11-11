#if AVALONIATREELIST
using Avalonia;

namespace Nickelony.Toolkit.TreeList.Avalonia.Tests;

#else
using System.Windows;

namespace Nickelony.Toolkit.TreeList.Wpf.Tests;

#endif // AVALONIATREELIST
/// <summary>An item of the trees of the view tests: a name that is also its key, and children.</summary>
internal sealed class FakeViewNode(string name, params FakeViewNode[] children)
{
	public string Name { get; } = name;
	public List<FakeViewNode> Children { get; } = [.. children];
}
