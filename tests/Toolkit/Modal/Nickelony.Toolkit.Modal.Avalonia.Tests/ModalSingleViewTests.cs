using System.Reflection;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Platform;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;

namespace Nickelony.Toolkit.Modal.Avalonia.Tests;

/// <summary>
/// Verifies the presentation of a modal in an application whose lifetime has a single view, such as one on mobile
/// or in a browser: no window can open there, so every presentation shows the overlay in the main view,
/// and the same answer comes back.
/// </summary>
[TestClass]
public sealed class ModalSingleViewTests
{
	[TestMethod]
	[DataRow(ModalPresentationMode.Automatic)]
	[DataRow(ModalPresentationMode.Window)]
	[DataRow(ModalPresentationMode.Overlay)]
	public void ASingleViewLifetime_ShowsEveryPresentationAsAnOverlayInTheMainView(ModalPresentationMode mode)
	{
		using HostWindow host = AvaloniaToolkitTestHost.ShowInHostWindow(new Border());

		Task<string> result = Present(mode, lifetime: CreateSingleView((Control)host.Content!), owner: null, out TestModalPanel panel);

		Assert.IsNull(ModalTestHelpers.WindowOf(panel), "No window opens where the lifetime has a single view.");
		Assert.HasCount(1, OverlayLayer.GetOverlayLayer(host)!.Children.OfType<ModalOverlay>());

		ModalTestHelpers.Click(panel.OtherButton);

		Assert.AreEqual(TestModalPanel.Other, ModalTestHelpers.Await(result));
		Assert.IsEmpty(OverlayLayer.GetOverlayLayer(host)!.Children.OfType<ModalOverlay>());
	}

	[TestMethod]
	[DataRow(ModalPresentationMode.Automatic)]
	[DataRow(ModalPresentationMode.Window)]
	[DataRow(ModalPresentationMode.Overlay)]
	public void ATopLevelThatIsNoWindow_AsTheOwner_ShowsEveryPresentationAsAnOverlayInIt(ModalPresentationMode mode)
	{
		var owner = new ViewTopLevel();

		owner.ApplyTemplate();

		Task<string> result = Present(mode, lifetime: null, owner, out TestModalPanel panel);

		Assert.IsNull(ModalTestHelpers.WindowOf(panel), "A top level that is no window cannot own a dialog.");
		Assert.HasCount(1, OverlayLayer.GetOverlayLayer(owner)!.Children.OfType<ModalOverlay>());

		ModalTestHelpers.Click(panel.OtherButton);

		Assert.AreEqual(TestModalPanel.Other, ModalTestHelpers.Await(result));
		Assert.IsEmpty(OverlayLayer.GetOverlayLayer(owner)!.Children.OfType<ModalOverlay>());
	}

	[TestMethod]
	public void ShowAsync_TakesAnyTopLevelAsTheOwner()
	{
		var owner = new ViewTopLevel();

		owner.ApplyTemplate();

		var session = new ModalSession<string>("dismissed");
		var panel = new TestModalPanel(session);

		Task<string> result = ModalPresenter.ShowAsync(owner, panel, session, caption: "Confirm");

		ModalOverlay overlay = Assert.ContainsSingle(OverlayLayer.GetOverlayLayer(owner)!.Children.OfType<ModalOverlay>());

		Assert.AreSame(panel, overlay.Content);

		ModalTestHelpers.Click(panel.AcceptButton);

		Assert.AreEqual(TestModalPanel.Accepted, ModalTestHelpers.Await(result));
	}

	[TestMethod]
	public void Automatic_WithAnOwnerWindow_ShowsAWindow()
	{
		Window owner = ModalTestHelpers.ShowOwner();

		try
		{
			Task<string> result = Present(ModalPresentationMode.Automatic, lifetime: null, owner, out TestModalPanel panel);

			Assert.IsNotNull(ModalTestHelpers.WindowOf(panel));
			Assert.IsEmpty(ModalTestHelpers.OverlaysIn(owner));

			ModalTestHelpers.WindowOf(panel)!.Close();

			Assert.AreEqual("dismissed", ModalTestHelpers.Await(result));
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void ASingleViewLifetime_WithoutAMainView_ShowsAWindow()
	{
		Task<string> result = Present(
			mode: ModalPresentationMode.Overlay,
			lifetime: CreateSingleView(mainView: null),
			owner: null,
			out TestModalPanel panel
		);

		Window? window = ModalTestHelpers.WindowOf(panel);

		Assert.IsNotNull(window, "A modal that finds no layer to show in falls back to a window, so it can always ask its question.");

		window.Close();

		Assert.AreEqual("dismissed", ModalTestHelpers.Await(result));
	}

	private static Task<string> Present(ModalPresentationMode mode, IApplicationLifetime? lifetime, TopLevel? owner, out TestModalPanel panel)
	{
		var session = new ModalSession<string>("dismissed");

		panel = new TestModalPanel(session);

		ModalPresenter.Show(owner, panel, "Confirm", session, ModalTestHelpers.Options(mode), lifetime);

		return session.Completion;
	}

	// A top level that is no window, as a host that shows several views has: the headless platform creates no embeddable top level, so the
	// platform implementation of a window stands in, and the template carries the layer manager that gives the top level its overlay layer.
	private sealed class ViewTopLevel : TopLevel
	{
		internal ViewTopLevel()
			: base(PlatformManager.CreateWindow())
		{
			Width = 400;
			Height = 300;

			Template = new FuncControlTemplate<ViewTopLevel>(
				(_, scope) =>
					new VisualLayerManager
					{
						EnableOverlayLayer = true,
						Child = new ContentPresenter { Name = "PART_ContentPresenter" }.RegisterInNameScope(scope),
					}
			);

			Content = new Border();
		}

		protected override Type StyleKeyOverride => typeof(TopLevel);
	}

	// The interface cannot be implemented in C#, because it declares a member that no source can write, so a runtime proxy stands in for the
	// lifetime that a single-view platform supplies.
	private static ISingleViewApplicationLifetime CreateSingleView(Control? mainView)
	{
		ISingleViewApplicationLifetime lifetime = DispatchProxy.Create<ISingleViewApplicationLifetime, SingleViewLifetimeProxy>();

		lifetime.MainView = mainView;

		return lifetime;
	}

	/// <summary>Answers the main view that a test sets and nothing else.</summary>
	public class SingleViewLifetimeProxy : DispatchProxy
	{
		private Control? _mainView;

		/// <inheritdoc/>
		protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
		{
			switch (targetMethod?.Name)
			{
				case "get_MainView":
					return _mainView;

				case "set_MainView":
					_mainView = (Control?)args![0];
					return null;

				default:
					return null;
			}
		}
	}
}
