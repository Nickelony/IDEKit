#if AVALONIAMESSAGEBOX
using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Styling;
using Brush = Avalonia.Media.IBrush;
using Element = Avalonia.Controls.Control;
using IconImage = Avalonia.Media.IImage;

namespace Nickelony.Toolkit.MessageBox.Avalonia.Tests;

#else
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Brush = System.Windows.Media.Brush;
using Element = System.Windows.FrameworkElement;
using IconImage = System.Windows.Media.ImageSource;

namespace Nickelony.Toolkit.MessageBox.Wpf.Tests;

#endif // AVALONIAMESSAGEBOX

/// <summary>
/// Verifies that each setting of <see cref="MessageBoxWindowOptions"/> reaches the window: the table below names a setting, the options that
/// change it and what the window then shows, and one test runs every row. A setting without a row fails the completeness test.
/// </summary>
[STATestClass]
public sealed class MessageBoxWindowSettingsTests
{
	private static readonly SettingCase[] s_cases = BuildCases();

	/// <summary>The indexes of the rows, which MSTest turns into one test case each.</summary>
	public static IEnumerable<object[]> CaseIndexes()
	{
		for (int index = 0; index < s_cases.Length; index++)
			yield return [index];
	}

	/// <summary>The name of the setting of a row, which the test explorer shows for the case.</summary>
	public static string CaseName(MethodInfo method, object[] data) => s_cases[(int)data[0]].Setting;

	[TestMethod]
	[DynamicData(nameof(CaseIndexes), DynamicDataDisplayName = nameof(CaseName))]
	public void Setting_ReachesTheWindow(int index)
	{
		Arrangement arrangement = s_cases[index].Arrange();

		MessageBoxWindow window = MessageBoxWindowTestHelpers.Open(
			options: arrangement.Options,
			buttons: MessageBoxButtons.YesNoCancel,
			outcome: out _,
			defaultButton: MessageBoxDefaultButton.Button1,
			icon: arrangement.Icon,
			message: null,
			prepare: arrangement.Prepare,
			owner: arrangement.Owner
		);

		try
		{
			arrangement.Verify(window);
		}
		finally
		{
			window.Close();
			arrangement.Owner?.Close();
		}
	}

	[TestMethod]
	public void EverySetting_HasARowInTheTable()
	{
		string[] settings = typeof(MessageBoxWindowOptions)
			.GetProperties(BindingFlags.Public | BindingFlags.Instance)
			.Select(property => property.Name)
			.Where(name => name != "EqualityContract")
			.Order(StringComparer.Ordinal)
			.ToArray();

		string[] rows = s_cases.Select(row => row.Setting).Order(StringComparer.Ordinal).ToArray();

		Assert.AreSequenceEqual(settings, rows);
	}

	[TestMethod]
	public void IconToMessageSpacing_FollowsTheOrientationOfTheMessagePanel()
	{
		MessageBoxWindowOptions options = MessageBoxWindowOptions.Default with
		{
			MessagePanelOrientation = Orientation.Vertical,
			IconToMessageSpacing = 7.0,
		};

		MessageBoxWindow window = MessageBoxWindowTestHelpers.Open(options);

		try
		{
#if AVALONIAMESSAGEBOX
			Assert.AreEqual(Orientation.Vertical, window.MessagePanel.Orientation);
			Assert.AreEqual(7.0, window.MessagePanel.Spacing);
#else
			Assert.AreEqual(new Thickness(left: 0, top: 0, right: 0, bottom: 7.0), window.IconGrid.Margin);
#endif // AVALONIAMESSAGEBOX
		}
		finally
		{
			window.Close();
		}
	}

	[TestMethod]
	public void ButtonSpacing_FollowsTheOrientationOfTheButtons_AndLeavesTheLastButtonAlone()
	{
		MessageBoxWindowOptions options = MessageBoxWindowOptions.Default with
		{
			ButtonsPanelOrientation = Orientation.Vertical,
			ButtonSpacing = 9.0,
		};

		MessageBoxWindow window = MessageBoxWindowTestHelpers.Open(options);

		try
		{
#if AVALONIAMESSAGEBOX
			Assert.AreEqual(Orientation.Vertical, window.ButtonsPanel.Orientation);
			Assert.AreEqual(9.0, window.ButtonsPanel.Spacing);
#else
			Assert.AreSequenceEqual(
				[new Thickness(left: 0, top: 0, right: 0, bottom: 9.0), new Thickness(left: 0, top: 0, right: 0, bottom: 9.0), new Thickness(0)],
				window.Buttons.Select(button => button.Margin)
			);
#endif // AVALONIAMESSAGEBOX
		}
		finally
		{
			window.Close();
		}
	}

	[TestMethod]
	public void CustomIcon_ShowsEvenForABoxWithoutAnIcon_AndWinsOverTheIcon()
	{
		IconImage image = MessageBoxWindowTestHelpers.CreateImage();
		MessageBoxWindowOptions options = MessageBoxWindowOptions.Default with { CustomIcon = image };

		MessageBoxWindow none = MessageBoxWindowTestHelpers.Open(options, icon: MessageBoxIcon.None);
		MessageBoxWindow error = MessageBoxWindowTestHelpers.Open(options, icon: MessageBoxIcon.Error);

		try
		{
			foreach (MessageBoxWindow window in new[] { none, error })
			{
				Assert.AreSame(image, window.ImageIcon.Source);
				Assert.IsTrue(IsShown(window.IconGrid));
				Assert.IsTrue(IsShown(window.ImageIcon));
				Assert.IsFalse(IsShown(window.PathIcon));
			}
		}
		finally
		{
			none.Close();
			error.Close();
		}
	}

	[TestMethod]
	public void NoIcon_CollapsesTheIconArea()
	{
		MessageBoxWindow window = MessageBoxWindowTestHelpers.Open(MessageBoxWindowOptions.Default, icon: MessageBoxIcon.None);

		try
		{
			Assert.IsFalse(IsShown(window.IconGrid));
		}
		finally
		{
			window.Close();
		}
	}

	[TestMethod]
	public void AMessage_ThatIsText_WrapsAtTheMaxTextWidth_AndOneThatIsNotTextIsShownAsContent()
	{
		var content = new Button();

		MessageBoxWindow text = MessageBoxWindowTestHelpers.Open(
			options: MessageBoxWindowOptions.Default with
			{
				MaxTextWidth = 123.0,
			},

			buttons: MessageBoxButtons.OK,
			outcome: out _,
			message: "A long message"
		);

		MessageBoxWindow control = MessageBoxWindowTestHelpers.Open(options: MessageBoxWindowOptions.Default, buttons: MessageBoxButtons.OK, outcome: out _, message: content);

		try
		{
			var block = (TextBlock)text.MessageHost.Child!;

			Assert.AreEqual("A long message", block.Text);
			Assert.AreEqual(123.0, block.MaxWidth);
			Assert.AreEqual(TextWrapping.Wrap, block.TextWrapping);
			Assert.AreSame(content, ((ContentPresenter)control.MessageHost.Child!).Content);
		}
		finally
		{
			text.Close();
			control.Close();
		}
	}

	[TestMethod]
	public void WindowStartupLocation_CenterOwner_WithoutAnOwner_CentersOnTheScreen()
	{
		MessageBoxWindow window = MessageBoxWindowTestHelpers.Open(MessageBoxWindowOptions.Default);

		try
		{
			Assert.AreEqual(WindowStartupLocation.CenterScreen, window.WindowStartupLocation);
		}
		finally
		{
			window.Close();
		}
	}

	private static bool IsShown(Element element)
	{
#if AVALONIAMESSAGEBOX
		return element.IsVisible;
#else
		return element.Visibility == Visibility.Visible;
#endif // AVALONIAMESSAGEBOX
	}

	private static MessageBoxWindowOptions PathIcons(MessageBoxWindowOptions options)
	{
#if AVALONIAMESSAGEBOX
		return options;
#else
		return options with { UsePathIcons = true };
#endif // AVALONIAMESSAGEBOX
	}

	private static Brush PathFill(MessageBoxWindow window)
	{
#if AVALONIAMESSAGEBOX
		return window.PathIcon.Foreground!;
#else
		return window.PathIcon.Fill;
#endif // AVALONIAMESSAGEBOX
	}

	private static SettingCase Row(
		string setting,
		Func<MessageBoxWindowOptions, MessageBoxWindowOptions> change,
		Action<MessageBoxWindow> verify,
		MessageBoxIcon icon = MessageBoxIcon.Question
	)
	{
		return new(setting, () => new Arrangement(change(MessageBoxWindowOptions.Default), verify, icon));
	}

	private static SettingCase GeometryRow(string setting, MessageBoxIcon icon, Func<MessageBoxWindowOptions, Geometry, MessageBoxWindowOptions> apply)
	{
		return new(
			setting,

			() =>
			{
				Geometry geometry = Geometry.Parse("M0,0 L10,10 L0,10 Z");

				return new Arrangement(
					apply(PathIcons(MessageBoxWindowOptions.Default), geometry),

					window =>
					{
						Assert.AreSame(geometry, window.PathIcon.Data);
						Assert.IsTrue(IsShown(window.PathIcon));
						Assert.IsFalse(IsShown(window.ImageIcon));
					},

					icon
				);
			}
		);
	}

	private static SettingCase BrushRow(string setting, MessageBoxIcon icon, Func<MessageBoxWindowOptions, Brush, MessageBoxWindowOptions> apply)
	{
		return new(
			setting,

			() =>
			{
				var brush = new SolidColorBrush(Colors.Magenta);

				return new Arrangement(
					apply(PathIcons(MessageBoxWindowOptions.Default), brush),
					window => Assert.AreSame(brush, PathFill(window)),
					icon
				);
			}
		);
	}

	private static SettingCase OverrideRow(
		string setting,
		MessageBoxIcon icon,
		Func<MessageBoxWindowOptions, IconImage, MessageBoxWindowOptions> apply
	)
	{
		return new(
			setting,

			() =>
			{
				IconImage image = MessageBoxWindowTestHelpers.CreateImage();

				return new Arrangement(
					apply(MessageBoxWindowOptions.Default, image),

					window =>
					{
						Assert.AreSame(image, window.ImageIcon.Source);
						Assert.IsTrue(IsShown(window.ImageIcon));
						Assert.IsFalse(IsShown(window.PathIcon));
					},

					icon
				);
			}
		);
	}

	private static SettingCase[] BuildCases()
	{
		List<SettingCase> cases =
		[
			Row(
				nameof(MessageBoxWindowOptions.Labels),
				options => options with { Labels = MessageBoxLabels.Default with { Yes = "_Ja", No = "_Nein", Cancel = "Abbrechen" } },
				window => Assert.AreSequenceEqual(["_Ja", "_Nein", "Abbrechen"], window.Buttons.Select(MessageBoxWindowTestHelpers.CaptionOf))
			),

			GeometryRow(nameof(MessageBoxWindowOptions.QuestionPathIconGeometry), MessageBoxIcon.Question, (o, g) => o with { QuestionPathIconGeometry = g }),
			GeometryRow(nameof(MessageBoxWindowOptions.ErrorPathIconGeometry), MessageBoxIcon.Error, (o, g) => o with { ErrorPathIconGeometry = g }),
			GeometryRow(nameof(MessageBoxWindowOptions.WarningPathIconGeometry), MessageBoxIcon.Warning, (o, g) => o with { WarningPathIconGeometry = g }),

			GeometryRow(
				nameof(MessageBoxWindowOptions.InformationPathIconGeometry),
				MessageBoxIcon.Information,
				(o, g) => o with { InformationPathIconGeometry = g }
			),

			BrushRow(nameof(MessageBoxWindowOptions.QuestionPathIconBrush), MessageBoxIcon.Question, (o, b) => o with { QuestionPathIconBrush = b }),
			BrushRow(nameof(MessageBoxWindowOptions.ErrorPathIconBrush), MessageBoxIcon.Error, (o, b) => o with { ErrorPathIconBrush = b }),
			BrushRow(nameof(MessageBoxWindowOptions.WarningPathIconBrush), MessageBoxIcon.Warning, (o, b) => o with { WarningPathIconBrush = b }),

			BrushRow(
				nameof(MessageBoxWindowOptions.InformationPathIconBrush),
				MessageBoxIcon.Information,
				(o, b) => o with { InformationPathIconBrush = b }
			),

			OverrideRow(nameof(MessageBoxWindowOptions.QuestionIconOverride), MessageBoxIcon.Question, (o, i) => o with { QuestionIconOverride = i }),
			OverrideRow(nameof(MessageBoxWindowOptions.ErrorIconOverride), MessageBoxIcon.Error, (o, i) => o with { ErrorIconOverride = i }),
			OverrideRow(nameof(MessageBoxWindowOptions.WarningIconOverride), MessageBoxIcon.Warning, (o, i) => o with { WarningIconOverride = i }),

			OverrideRow(
				nameof(MessageBoxWindowOptions.InformationIconOverride),
				MessageBoxIcon.Information,
				(o, i) => o with { InformationIconOverride = i }
			),

			new(
				nameof(MessageBoxWindowOptions.CustomIcon),

				() =>
				{
					IconImage image = MessageBoxWindowTestHelpers.CreateImage();

					return new Arrangement(
						MessageBoxWindowOptions.Default with
						{
							CustomIcon = image,
						},

						window => Assert.AreSame(image, window.ImageIcon.Source)
					);
				}
			),

			Row(
				nameof(MessageBoxWindowOptions.MaxIconWidth),
				options => options with { MaxIconWidth = 48.5 },

				window =>
				{
					Assert.AreEqual(48.5, window.IconGrid.Width);
					Assert.AreEqual(48.5, window.IconGrid.MaxWidth);
				}
			),

			Row(
				nameof(MessageBoxWindowOptions.MaxIconHeight),
				options => options with { MaxIconHeight = 40.5 },

				window =>
				{
					Assert.AreEqual(40.5, window.IconGrid.Height);
					Assert.AreEqual(40.5, window.IconGrid.MaxHeight);
				}
			),

			Row(
				nameof(MessageBoxWindowOptions.MinButtonWidth),
				options => options with { MinButtonWidth = 131.0 },
				window => Assert.IsTrue(window.Buttons.All(button => button.MinWidth == 131.0))
			),

			Row(
				nameof(MessageBoxWindowOptions.MinButtonHeight),
				options => options with { MinButtonHeight = 37.0 },
				window => Assert.IsTrue(window.Buttons.All(button => button.MinHeight == 37.0))
			),

			Row(
				nameof(MessageBoxWindowOptions.MaxTextWidth),
				options => options with { MaxTextWidth = 211.0 },
				window => Assert.AreEqual(211.0, ((TextBlock)window.MessageHost.Child!).MaxWidth)
			),

			Row(
				nameof(MessageBoxWindowOptions.IconToMessageSpacing),
				options => options with { IconToMessageSpacing = 7.0 },

				window =>
				{
#if AVALONIAMESSAGEBOX
					Assert.AreEqual(7.0, window.MessagePanel.Spacing);
#else
					Assert.AreEqual(new Thickness(left: 0, top: 0, right: 7.0, bottom: 0), window.IconGrid.Margin);
#endif // AVALONIAMESSAGEBOX
				}
			),

			Row(
				nameof(MessageBoxWindowOptions.ButtonSpacing),
				options => options with { ButtonSpacing = 9.0 },

				window =>
				{
#if AVALONIAMESSAGEBOX
					Assert.AreEqual(9.0, window.ButtonsPanel.Spacing);
#else
					Assert.AreSequenceEqual(
						[new Thickness(left: 0, top: 0, right: 9.0, bottom: 0), new Thickness(left: 0, top: 0, right: 9.0, bottom: 0), new Thickness(0)],
						window.Buttons.Select(button => button.Margin)
					);
#endif // AVALONIAMESSAGEBOX
				}
			),

			Row(
				nameof(MessageBoxWindowOptions.WindowPadding),
				options => options with { WindowPadding = new Thickness(left: 3, top: 4, right: 5, bottom: 6) },
				window => Assert.AreEqual(new Thickness(left: 3, top: 4, right: 5, bottom: 6), window.Padding)
			),

			Row(
				nameof(MessageBoxWindowOptions.DialogContentOrientation),
				options => options with { DialogContentOrientation = Orientation.Horizontal },
				window => Assert.AreEqual(Orientation.Horizontal, window.DialogPanel.Orientation)
			),

			Row(
				nameof(MessageBoxWindowOptions.MessagePanelOrientation),
				options => options with { MessagePanelOrientation = Orientation.Vertical },
				window => Assert.AreEqual(Orientation.Vertical, window.MessagePanel.Orientation)
			),

			Row(
				nameof(MessageBoxWindowOptions.ButtonsPanelOrientation),
				options => options with { ButtonsPanelOrientation = Orientation.Vertical },
				window => Assert.AreEqual(Orientation.Vertical, window.ButtonsPanel.Orientation)
			),

			Row(
				nameof(MessageBoxWindowOptions.HorizontalMessagePanelAlignment),
				options => options with { HorizontalMessagePanelAlignment = HorizontalAlignment.Left },
				window => Assert.AreEqual(HorizontalAlignment.Left, window.MessagePanel.HorizontalAlignment)
			),

			Row(
				nameof(MessageBoxWindowOptions.VerticalMessagePanelAlignment),
				options => options with { VerticalMessagePanelAlignment = VerticalAlignment.Top },
				window => Assert.AreEqual(VerticalAlignment.Top, window.MessagePanel.VerticalAlignment)
			),

			Row(
				nameof(MessageBoxWindowOptions.HorizontalButtonsPanelAlignment),
				options => options with { HorizontalButtonsPanelAlignment = HorizontalAlignment.Left },
				window => Assert.AreEqual(HorizontalAlignment.Left, window.ButtonsPanel.HorizontalAlignment)
			),

			Row(
				nameof(MessageBoxWindowOptions.VerticalButtonsPanelAlignment),
				options => options with { VerticalButtonsPanelAlignment = VerticalAlignment.Bottom },
				window => Assert.AreEqual(VerticalAlignment.Bottom, window.ButtonsPanel.VerticalAlignment)
			),

			Row(
				nameof(MessageBoxWindowOptions.HorizontalIconAlignment),
				options => options with { HorizontalIconAlignment = HorizontalAlignment.Right },
				window => Assert.AreEqual(HorizontalAlignment.Right, window.IconGrid.HorizontalAlignment)
			),

			Row(
				nameof(MessageBoxWindowOptions.VerticalIconAlignment),
				options => options with { VerticalIconAlignment = VerticalAlignment.Top },
				window => Assert.AreEqual(VerticalAlignment.Top, window.IconGrid.VerticalAlignment)
			),

			Row(
				nameof(MessageBoxWindowOptions.HorizontalMessageAlignment),
				options => options with { HorizontalMessageAlignment = HorizontalAlignment.Left },
				window => Assert.AreEqual(HorizontalAlignment.Left, window.MessageHost.HorizontalAlignment)
			),

			Row(
				nameof(MessageBoxWindowOptions.VerticalMessageAlignment),
				options => options with { VerticalMessageAlignment = VerticalAlignment.Bottom },
				window => Assert.AreEqual(VerticalAlignment.Bottom, window.MessageHost.VerticalAlignment)
			),

			Row(
				nameof(MessageBoxWindowOptions.WindowStartupLocation),
				options => options with { WindowStartupLocation = WindowStartupLocation.Manual },
				window => Assert.AreEqual(WindowStartupLocation.Manual, window.WindowStartupLocation)
			),

			Row(
				nameof(MessageBoxWindowOptions.ShowInTaskbar),
				options => options with { ShowInTaskbar = true },
				window => Assert.IsTrue(window.ShowInTaskbar)
			),

			Row(
				nameof(MessageBoxWindowOptions.Topmost),
				options => options with { Topmost = true },
				window => Assert.IsTrue(window.Topmost)
			),

			new(
				nameof(MessageBoxWindowOptions.WindowStyleOverrideKey),

				() =>
				{
					Style style = MessageBoxWindowTestHelpers.CreateWindowStyle();

					return new Arrangement(
						MessageBoxWindowOptions.Default with
						{
							WindowStyleOverrideKey = "custom",
						},

						window =>
						{
#if AVALONIAMESSAGEBOX
							Assert.IsTrue(window.Classes.Contains("custom"));
#else
							Assert.AreSame(style, window.Style);
#endif // AVALONIAMESSAGEBOX
						},

						Prepare: window =>
						{
#if !AVALONIAMESSAGEBOX
							window.Resources["custom"] = style;
#endif // AVALONIAMESSAGEBOX
						}
					);
				}
			),

			new(
				nameof(MessageBoxWindowOptions.ButtonStyleOverrideKey),

				() =>
				{
					Style style = MessageBoxWindowTestHelpers.CreateButtonStyle();

					return new Arrangement(
						MessageBoxWindowOptions.Default with
						{
							ButtonStyleOverrideKey = "custom",
						},

						window =>
						{
#if AVALONIAMESSAGEBOX
							Assert.IsTrue(window.Buttons.All(button => button.Classes.Contains("custom")));
#else
							Assert.IsTrue(window.Buttons.All(button => ReferenceEquals(style, button.Style)));
#endif // AVALONIAMESSAGEBOX
						},

						Prepare: window =>
						{
#if !AVALONIAMESSAGEBOX
							window.Resources["custom"] = style;
#endif // AVALONIAMESSAGEBOX
						}
					);
				}
			),

			new(
				nameof(MessageBoxWindowOptions.DefaultButtonStyleKey),

				() =>
				{
					Style style = MessageBoxWindowTestHelpers.CreateButtonStyle();

					return new Arrangement(
						MessageBoxWindowOptions.Default with
						{
							DefaultButtonStyleKey = "accent",
						},

						window =>
						{
#if AVALONIAMESSAGEBOX
							Assert.AreSequenceEqual([true, false, false], window.Buttons.Select(button => button.Classes.Contains("accent")));
#else
							Assert.AreSequenceEqual([true, false, false], window.Buttons.Select(button => ReferenceEquals(style, button.Style)));
#endif // AVALONIAMESSAGEBOX
						},

						Prepare: window =>
						{
#if !AVALONIAMESSAGEBOX
							window.Resources["accent"] = style;
#endif // AVALONIAMESSAGEBOX
						}
					);
				}
			),

			new(nameof(MessageBoxWindowOptions.ShowTitleBarIcon), BuildTitleBarIconArrangement),
		];

#if AVALONIAMESSAGEBOX
		cases.AddRange(BuildAvaloniaCases());
#else
		cases.AddRange(BuildWpfCases());
#endif // AVALONIAMESSAGEBOX

		return [.. cases];
	}

#if AVALONIAMESSAGEBOX
	private static Window CreateOwnerWithAnIcon()
	{
		var bitmap = new WriteableBitmap(
			size: new PixelSize(1, 1),
			dpi: new Vector(96.0, 96.0),
			format: PixelFormat.Bgra8888,
			alphaFormat: AlphaFormat.Premul
		);

		var owner = new Window { Icon = new WindowIcon(bitmap) };

		owner.Show();

		return owner;
	}

	private static Arrangement BuildTitleBarIconArrangement()
	{
		return new Arrangement(
			MessageBoxWindowOptions.Default with
			{
				ShowTitleBarIcon = false,
			},

			window => Assert.IsNull(window.Icon),
			Owner: CreateOwnerWithAnIcon()
		);
	}

	[TestMethod]
	public void ShowTitleBarIcon_True_ShowsTheIconOfTheOwner()
	{
		Window owner = CreateOwnerWithAnIcon();
		MessageBoxWindow window = MessageBoxWindowTestHelpers.Open(MessageBoxWindowOptions.Default, owner: owner);

		try
		{
			Assert.IsNotNull(owner.Icon);
			Assert.AreSame(owner.Icon, window.Icon);
		}
		finally
		{
			window.Close();
			owner.Close();
		}
	}

	private static List<SettingCase> BuildAvaloniaCases()
	{
		return
		[
			Row(
				nameof(MessageBoxWindowOptions.MessagePanelToButtonsPanelSpacing),
				options => options with { MessagePanelToButtonsPanelSpacing = 31.0 },
				window => Assert.AreEqual(31.0, window.DialogPanel.Spacing)
			),

			Row(
				nameof(MessageBoxWindowOptions.HorizontalButtonContentAlignment),
				options => options with { HorizontalButtonContentAlignment = HorizontalAlignment.Left },
				window => Assert.IsTrue(window.Buttons.All(button => button.HorizontalContentAlignment == HorizontalAlignment.Left))
			),

			Row(
				nameof(MessageBoxWindowOptions.VerticalButtonContentAlignment),
				options => options with { VerticalButtonContentAlignment = VerticalAlignment.Top },
				window => Assert.IsTrue(window.Buttons.All(button => button.VerticalContentAlignment == VerticalAlignment.Top))
			),
		];
	}
#else
	[DllImport("user32.dll")]
	private static extern int GetWindowLong(IntPtr window, int index);

	private static bool IsTitleBarIconHidden(MessageBoxWindow window)
	{
		// WS_EX_DLGMODALFRAME, the extended style that leaves the icon out of the title bar.
		return (GetWindowLong(new WindowInteropHelper(window).Handle, -20) & 0x0001) != 0;
	}

	private static Arrangement BuildTitleBarIconArrangement()
	{
		return new Arrangement(
			MessageBoxWindowOptions.Default with
			{
				ShowTitleBarIcon = true,
			},

			window => Assert.IsFalse(IsTitleBarIconHidden(window), "The icon of the title bar is hidden although the options show it.")
		);
	}

	[TestMethod]
	public void ShowTitleBarIcon_False_HidesTheIconOfTheTitleBar()
	{
		MessageBoxWindow window = MessageBoxWindowTestHelpers.Open(MessageBoxWindowOptions.Default);

		try
		{
			Assert.IsTrue(IsTitleBarIconHidden(window));
		}
		finally
		{
			window.Close();
		}
	}

	private static List<SettingCase> BuildWpfCases()
	{
		return
		[
			Row(
				setting: nameof(MessageBoxWindowOptions.UsePathIcons),
				change: options => options with { UsePathIcons = true },

				verify: window =>
				{
					Assert.IsTrue(IsShown(window.PathIcon));
					Assert.IsFalse(IsShown(window.ImageIcon));
				},

				icon: MessageBoxIcon.Error
			),

			// The sound rows read the sound of a window that is not presented, because the presented window of the table is quiet.
			new(
				nameof(MessageBoxWindowOptions.PlaysSound),

				() =>
				{
					MessageBoxWindowOptions options = MessageBoxWindowOptions.Default with { PlaysSound = false };

					return new Arrangement(
						options,
						_ => Assert.IsNull(MessageBoxWindow.Create(message: "Text", caption: null, icon: MessageBoxIcon.Error, options).ChooseSound()),
						MessageBoxIcon.Error
					);
				}
			),

			new(
				nameof(MessageBoxWindowOptions.SoundOverride),

				() =>
				{
					System.Media.SystemSound sound = System.Media.SystemSounds.Beep;
					MessageBoxWindowOptions options = MessageBoxWindowOptions.Default with { SoundOverride = sound };

					return new Arrangement(
						options,
						_ => Assert.AreSame(sound, MessageBoxWindow.Create(message: "Text", caption: null, icon: MessageBoxIcon.None, options).ChooseSound())
					);
				}
			),

			new(
				nameof(MessageBoxWindowOptions.OwnerHandle),

				() =>
				{
					var host = new System.Windows.Forms.Form { ShowInTaskbar = false };

					host.Show();

					return new Arrangement(
						MessageBoxWindowOptions.Default with { OwnerHandle = host.Handle },

						window =>
						{
							try
							{
								Assert.AreEqual(host.Handle, new WindowInteropHelper(window).Owner);
							}
							finally
							{
								host.Dispose();
							}
						}
					);
				}
			),

			Row(
				nameof(MessageBoxWindowOptions.MessagePanelPadding),
				options => options with { MessagePanelPadding = new Thickness(left: 1, top: 2, right: 3, bottom: 4) },
				window => Assert.AreEqual(new Thickness(left: 1, top: 2, right: 3, bottom: 4), window.MessagePanel.Margin)
			),

			Row(
				nameof(MessageBoxWindowOptions.ButtonsPanelPadding),
				options => options with { ButtonsPanelPadding = new Thickness(left: 4, top: 3, right: 2, bottom: 1) },
				window => Assert.AreEqual(new Thickness(left: 4, top: 3, right: 2, bottom: 1), window.ButtonsBar.Padding)
			),

			new(
				nameof(MessageBoxWindowOptions.ButtonsPanelBackground),

				() =>
				{
					var brush = new SolidColorBrush(Colors.Magenta);

					return new Arrangement(
						MessageBoxWindowOptions.Default with
						{
							ButtonsPanelBackground = brush,
						},

						window => Assert.AreSame(brush, window.ButtonsBar.Background)
					);
				}
			),
		];
	}
#endif // AVALONIAMESSAGEBOX

	private readonly record struct Arrangement(
		MessageBoxWindowOptions Options,
		Action<MessageBoxWindow> Verify,
		MessageBoxIcon Icon = MessageBoxIcon.Question,
		Action<MessageBoxWindow>? Prepare = null,
		Window? Owner = null
	);

	private sealed record SettingCase(string Setting, Func<Arrangement> Arrange);
}
