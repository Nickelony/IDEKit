using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using ICSharpCode.AvalonEdit.CodeCompletion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;
using Nickelony.CodeKit.Text;
using static Nickelony.CodeKit.LanguageFeatures.Wpf.Tests.CompletionTestHelpers;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

public sealed partial class CompletionPresenterTooltipTests
{
	private static Color ColorOf(Brush? brush) => ((SolidColorBrush)brush!).Color;

	[TestMethod]
	public void Tooltip_Options_PlaceTheTooltipAndTheConfigureTooltipHookRunsAfterThem()
	{
		ToolTip? configuredTooltip = null;

		(CompletionController Controller, CompletionWindowPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CompletionTestHelpers.CreateHostedController(
				hooks: new CompletionPresenterHooks
				{
					ConfigureTooltip = tooltip =>
					{
						configuredTooltip = tooltip;

						tooltip.Placement = PlacementMode.Left;
						tooltip.StaysOpen = false;
					},
				},

				presentation: CompletionTestHelpers.CreatePresentation() with
				{
					TooltipPlacement = PlacementMode.Bottom,
					TooltipHorizontalOffset = 24.0,
				}
			);

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					Assert.IsTrue(hosted.Completion.OpenOrRefresh([CreateItem("sample")], TextRange.FromBounds(0, 5)));

					CompletionPopup completionWindow =
						hosted.Presenter.ActiveWindow ?? throw new InvalidOperationException("The completion window was not tracked.");

					ToolTip tooltip = completionWindow.Tooltip;
					Assert.AreSame(tooltip, configuredTooltip);

					// The hook runs after the options, so it can override the placement; the offset it does not touch keeps the option.
					Assert.AreEqual(PlacementMode.Left, tooltip.Placement);
					Assert.IsFalse(tooltip.StaysOpen);
					Assert.AreSame(completionWindow.CompletionList.ListBox, tooltip.PlacementTarget);
					Assert.AreEqual(24.0, tooltip.HorizontalOffset);
				}
			}
		}
	}

	[TestMethod]
	public void Tooltip_WithoutOptions_ReadsTheLightValuesOfItsKeys()
	{
		(CompletionController Controller, CompletionWindowPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CreateHostedController();

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					Assert.IsTrue(hosted.Completion.OpenOrRefresh([CreateItem("sample")], TextRange.FromBounds(0, 5)));

					CompletionPopup completionWindow =
						hosted.Presenter.ActiveWindow ?? throw new InvalidOperationException("The completion window was not tracked.");

					ToolTip tooltip = completionWindow.Tooltip;

					Assert.AreEqual(PlacementMode.Right, tooltip.Placement);
					Assert.AreEqual(10.0, tooltip.HorizontalOffset);
					Assert.AreEqual(Color.FromRgb(0xFF, 0xFF, 0xFF), ColorOf(tooltip.Background));
					Assert.AreEqual(Color.FromRgb(0x1E, 0x1E, 0x1E), ColorOf(tooltip.Foreground));
					Assert.AreEqual(Color.FromRgb(0xA0, 0xA0, 0xA0), ColorOf(tooltip.BorderBrush));
					Assert.AreEqual(new Thickness(1.0), tooltip.BorderThickness);
					Assert.AreEqual(new Thickness(left: 6.0, top: 4.0, right: 6.0, bottom: 4.0), tooltip.Padding);

					// The presenter sets no look of its own: the keys of the theme give it.
					Assert.AreEqual(DependencyProperty.UnsetValue, tooltip.ReadLocalValue(Control.BackgroundProperty));
					Assert.AreEqual(DependencyProperty.UnsetValue, tooltip.ReadLocalValue(Control.BorderBrushProperty));
				}
			}
		}
	}

	[TestMethod]
	public void Tooltip_OpenAcrossASwitchToDark_TakesTheDarkValuesWithoutANewWindow()
	{
		(CompletionController Controller, CompletionWindowPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CreateHostedController();

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					Assert.IsTrue(hosted.Completion.OpenOrRefresh([CreateItem("sample")], TextRange.FromBounds(0, 5)));

					CompletionPopup completionWindow =
						hosted.Presenter.ActiveWindow ?? throw new InvalidOperationException("The completion window was not tracked.");

					ToolTip tooltip = completionWindow.Tooltip;

					tooltip.Content = new TextBlock { Text = "documentation" };
					tooltip.IsOpen = true;

					hosted.HostWindow.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = LanguageFeaturesResourceKeys.DarkThemeUri });
					TestHost.PumpDispatcher(hosted.HostWindow.Dispatcher, DispatcherPriority.Background);

					Assert.AreEqual(Color.FromRgb(0x25, 0x25, 0x26), ColorOf(tooltip.Background));
					Assert.AreEqual(Color.FromRgb(0xD4, 0xD4, 0xD4), ColorOf(tooltip.Foreground));

					tooltip.IsOpen = false;
				}
			}
		}
	}
}
