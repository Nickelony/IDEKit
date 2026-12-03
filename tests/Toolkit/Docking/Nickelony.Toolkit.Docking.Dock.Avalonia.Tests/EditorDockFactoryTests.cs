using Dock.Model.Avalonia.Controls;
using Dock.Model.Avalonia.Core;
using Dock.Model.Core;

namespace Nickelony.Toolkit.Docking.Dock.Avalonia.Tests;

[TestClass]
public sealed class EditorDockFactoryTests
{
	[TestMethod]
	public void CanDrop_ADocument_OnADocumentDockOrAnotherDocumentOnly()
	{
		IDockDropPolicy policy = new EditorDockFactory();
		var document = new Document();

		Assert.IsTrue(policy.CanDrop(document, new DocumentDock(), DockOperation.Fill));
		Assert.IsTrue(policy.CanDrop(document, new DocumentDock(), DockOperation.Right));
		Assert.IsTrue(policy.CanDrop(document, new Document(), DockOperation.Fill));
		Assert.IsFalse(policy.CanDrop(document, new ToolDock(), DockOperation.Fill));
		Assert.IsFalse(policy.CanDrop(document, new Tool(), DockOperation.Fill));
		Assert.IsFalse(policy.CanDrop(document, new ProportionalDock(), DockOperation.Top));
	}

	[TestMethod]
	public void CanDrop_APanel_OnlyToReorderInsideItsOwnToolDock()
	{
		IDockDropPolicy policy = new EditorDockFactory();

		var home = new ToolDock();
		var neighbor = new Tool { Owner = home };
		var tool = new Tool { Owner = home };

		Assert.IsTrue(policy.CanDrop(tool, home, DockOperation.Fill));
		Assert.IsTrue(policy.CanDrop(tool, neighbor, DockOperation.Fill));
		Assert.IsFalse(policy.CanDrop(tool, home, DockOperation.Right));
		Assert.IsFalse(policy.CanDrop(tool, new ToolDock(), DockOperation.Fill));
		Assert.IsFalse(policy.CanDrop(tool, new DocumentDock(), DockOperation.Fill));
		Assert.IsFalse(policy.CanDrop(tool, new Document(), DockOperation.Fill));
		Assert.IsFalse(policy.CanDrop(new Tool(), new ToolDock(), DockOperation.Fill));
	}

	[TestMethod]
	public void PreserveLayoutOnHostClose_IsTrueOnlyForAWindowWhoseOwnerIsClosing()
	{
		var factory = new EditorDockFactory();

		IDockWindowClosePolicy policy = factory;

		var closing = new DockWindow();
		var other = new DockWindow();

		_ = factory.OwnerClosing.Add(closing);

		Assert.IsTrue(policy.PreserveLayoutOnHostClose(closing));
		Assert.IsFalse(policy.PreserveLayoutOnHostClose(other));
	}

	[TestMethod]
	public void BeginDockOperation_DefersTheReconcile_AndRequestsOneWhenTheScopeEnds()
	{
		var factory = new EditorDockFactory();

		int deferred = 0;
		int released = 0;
		int requested = 0;

		factory.DeferReconcile = () =>
		{
			deferred++;
			return new Release(() => released++);
		};

		factory.RequestReconcile = () => requested++;

		using (
			IDockOperationScope? scope = ((IDockOperationObserver)factory).BeginDockOperation(new Document(), new DocumentDock(), DockOperation.Fill)
		)
		{
			Assert.IsNotNull(scope);
			Assert.AreEqual(1, deferred);
			Assert.AreEqual(0, requested);
		}

		Assert.AreEqual(1, released);
		Assert.AreEqual(1, requested);
	}

	private sealed class Release(Action release) : IDisposable
	{
		public void Dispose() => release();
	}
}
