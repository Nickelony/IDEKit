using Nickelony.CodeKit.Documents.Views.Tabs;

namespace Nickelony.CodeKit.Documents.Views.Docking.Tests;

[TestClass]
public sealed class DockingMapTests
{
	[TestMethod]
	public void ABoundObject_IsFoundByTheElementAndTheElementByTheObject()
	{
		var layout = new EditorLayout();
		var map = new DockingMap();

		EditorTab tab = layout.Open(DockingTestHost.Uri("a"));
		EditorGroup group = tab.Group!;
		EditorArea area = layout.MainArea;

		var pane = new object();
		var document = new object();
		var window = new object();

		map.Bind(group, pane);
		map.Bind(tab, document);
		map.Bind(area, window);

		Assert.AreSame(pane, map.KeyOf(group));
		Assert.AreSame(document, map.KeyOf(tab));
		Assert.AreSame(window, map.KeyOf(area));
		Assert.AreSame(group, map.GroupOf(pane));
		Assert.AreSame(tab, map.TabOf(document));
		Assert.AreSame(area, map.AreaOf(window));
		Assert.IsNull(map.GroupOf(document));
		Assert.IsNull(map.GroupOf(null));
	}

	[TestMethod]
	public void Clear_DropsEveryPair()
	{
		var layout = new EditorLayout();
		var map = new DockingMap();

		EditorTab tab = layout.Open(DockingTestHost.Uri("a"));

		var pane = new object();
		var document = new object();
		var window = new object();

		map.Bind(tab.Group!, pane);
		map.Bind(tab, document);
		map.Bind(layout.MainArea, window);

		map.Clear();

		Assert.IsNull(map.KeyOf(tab.Group!));
		Assert.IsNull(map.KeyOf(tab));
		Assert.IsNull(map.KeyOf(layout.MainArea));
		Assert.IsNull(map.GroupOf(pane));
		Assert.IsNull(map.TabOf(document));
		Assert.IsNull(map.AreaOf(window));
	}

	[TestMethod]
	public void BindingAgain_ReplacesThePairOnBothSides()
	{
		var layout = new EditorLayout();
		var map = new DockingMap();

		EditorTab first = layout.Open(DockingTestHost.Uri("a"));
		EditorTab second = layout.Split(first, EditorSplitKind.Right);

		var key = new object();
		var other = new object();

		map.Bind(first.Group!, key);
		map.Bind(second.Group!, key);

		Assert.IsNull(map.KeyOf(first.Group!));
		Assert.AreSame(second.Group, map.GroupOf(key));

		map.Bind(second.Group!, other);

		Assert.IsNull(map.GroupOf(key));
		Assert.AreSame(second.Group, map.GroupOf(other));
	}

	[TestMethod]
	public void Objects_AreMatchedByReference_NotByEquality()
	{
		var layout = new EditorLayout();
		var map = new DockingMap();

		EditorTab tab = layout.Open(DockingTestHost.Uri("a"));
		string key = new('x', 3);

		map.Bind(tab.Group!, key);

		Assert.IsNull(map.GroupOf(new string('x', 3)));
		Assert.AreSame(tab.Group, map.GroupOf(key));
	}

	[TestMethod]
	public void Release_DropsTheObjectWhateverItStandsFor()
	{
		var layout = new EditorLayout();
		var map = new DockingMap();

		EditorTab tab = layout.Open(DockingTestHost.Uri("a"));
		var key = new object();

		map.Bind(tab, key);

		map.Release(key);
		map.Release(null);

		Assert.IsNull(map.TabOf(key));
		Assert.IsNull(map.KeyOf(tab));
	}

	[TestMethod]
	public void NullArguments_Throw()
	{
		var layout = new EditorLayout();
		var map = new DockingMap();

		EditorTab tab = layout.Open(DockingTestHost.Uri("a"));

		Assert.ThrowsExactly<ArgumentNullException>(() => map.Bind((EditorGroup)null!, new object()));
		Assert.ThrowsExactly<ArgumentNullException>(() => map.Bind(tab, null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => map.Bind((EditorArea)null!, new object()));
		Assert.ThrowsExactly<ArgumentNullException>(() => map.KeyOf((EditorTab)null!));
	}
}
