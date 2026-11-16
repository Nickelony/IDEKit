using System.Reflection;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Platform;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;

namespace Nickelony.Toolkit.MessageBox.Avalonia.Tests;

/// <summary>
/// Verifies the presentation of a box in an application whose lifetime has a single view, such as one on mobile
/// or in a browser: no window can open there, so every presentation shows the overlay in the main view,
/// and the same answer comes back.
/// </summary>
[TestClass]
public sealed class MessageBoxSingleViewTests
{
	[TestMethod]
	[DataRow(MessageBoxPresentationMode.Automatic)]
	[DataRow(MessageBoxPresentationMode.Window)]
	[DataRow(MessageBoxPresentationMode.Overlay)]
	public void ASingleViewLifetime_ShowsEveryPresentationAsAnOverlayInTheMainView(MessageBoxPresentationMode mode)
	{
		using HostWindow host = AvaloniaToolkitTestHost.ShowInHostWindow(new Border());

		Task<MessageBoxOutcome> outcome = Present(
			mode,
			lifetime: CreateSingleView((Control)host.Content!),
			owner: null,
			out MessageBoxContent content
		);

		Assert.IsNull(MessageBoxWindowTestHelpers.WindowOf(content), "No window opens where the lifetime has a single view.");
		Assert.HasCount(1, OverlayLayer.GetOverlayLayer(host)!.Children.OfType<MessageBoxOverlay>());

		MessageBoxWindowTestHelpers.Click(content.Buttons[1]);

		Assert.AreEqual(MessageBoxOutcome.No, MessageBoxWindowTestHelpers.Await(outcome));
		Assert.IsEmpty(OverlayLayer.GetOverlayLayer(host)!.Children.OfType<MessageBoxOverlay>());
	}

	[TestMethod]
	[DataRow(MessageBoxPresentationMode.Automatic)]
	[DataRow(MessageBoxPresentationMode.Window)]
	[DataRow(MessageBoxPresentationMode.Overlay)]
	public void ATopLevelThatIsNoWindow_AsTheOwner_ShowsEveryPresentationAsAnOverlayInIt(MessageBoxPresentationMode mode)
	{
		var owner = new ViewTopLevel();

		owner.ApplyTemplate();

		Task<MessageBoxOutcome> outcome = Present(mode, lifetime: null, owner, out MessageBoxContent content);

		Assert.IsNull(MessageBoxWindowTestHelpers.WindowOf(content), "A top level that is no window cannot own a dialog.");
		Assert.HasCount(1, OverlayLayer.GetOverlayLayer(owner)!.Children.OfType<MessageBoxOverlay>());

		MessageBoxWindowTestHelpers.Click(content.Buttons[1]);

		Assert.AreEqual(MessageBoxOutcome.No, MessageBoxWindowTestHelpers.Await(outcome));
		Assert.IsEmpty(OverlayLayer.GetOverlayLayer(owner)!.Children.OfType<MessageBoxOverlay>());
	}

	[TestMethod]
	public void ShowAsync_TakesAnyTopLevelAsTheOwner()
	{
		var owner = new ViewTopLevel();

		owner.ApplyTemplate();

		Task<MessageBoxOutcome> outcome = MessageBoxWindow.ShowAsync(owner, "Save the changes?", buttons: MessageBoxButtons.YesNo);

		MessageBoxOverlay overlay = Assert.ContainsSingle(OverlayLayer.GetOverlayLayer(owner)!.Children.OfType<MessageBoxOverlay>());

		MessageBoxWindowTestHelpers.Click(overlay.Content!.Buttons[1]);

		Assert.AreEqual(MessageBoxOutcome.No, MessageBoxWindowTestHelpers.Await(outcome));
	}

	[TestMethod]
	public void Automatic_WithAnOwnerWindow_ShowsAWindow()
	{
		Window owner = MessageBoxWindowTestHelpers.ShowOwner();

		try
		{
			Task<MessageBoxOutcome> outcome = Present(
				mode: MessageBoxPresentationMode.Automatic,
				lifetime: null,
				owner,
				out MessageBoxContent content
			);

			Assert.IsNotNull(MessageBoxWindowTestHelpers.WindowOf(content));
			Assert.IsEmpty(MessageBoxWindowTestHelpers.OverlaysIn(owner));

			MessageBoxWindowTestHelpers.WindowOf(content)!.Close();

			Assert.AreEqual(MessageBoxOutcome.Cancel, MessageBoxWindowTestHelpers.Await(outcome));
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void ASingleViewLifetime_WithoutAMainView_ShowsAWindow()
	{
		Task<MessageBoxOutcome> outcome = Present(
			mode: MessageBoxPresentationMode.Overlay,
			lifetime: CreateSingleView(mainView: null),
			owner: null,
			out MessageBoxContent content
		);

		MessageBoxWindow? window = MessageBoxWindowTestHelpers.WindowOf(content);

		Assert.IsNotNull(window, "A box that finds no layer to show in falls back to a window, so it can always ask its question.");

		window.Close();

		Assert.AreEqual(MessageBoxOutcome.Cancel, MessageBoxWindowTestHelpers.Await(outcome));
	}

	private static Task<MessageBoxOutcome> Present(
		MessageBoxPresentationMode mode,
		IApplicationLifetime? lifetime,
		TopLevel? owner,
		out MessageBoxContent content
	)
	{
		MessageBoxWindowOptions options = MessageBoxWindowOptions.Default with { Presentation = mode };

		content = MessageBoxPresenter.CreateContent("Save the changes?", MessageBoxIcon.Question, options);

		var completion = new TaskCompletionSource<MessageBoxOutcome>(TaskCreationOptions.RunContinuationsAsynchronously);

		content.SetButtons(
			MessageBoxButtonFactory.Create(MessageBoxButtons.YesNoCancel, MessageBoxDefaultButton.Button1),
			outcome => completion.TrySetResult(outcome)
		);

		MessageBoxPresenter.Show(owner, content, caption: "Unsaved changes", options, isModal: false, lifetime);

		return completion.Task;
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
