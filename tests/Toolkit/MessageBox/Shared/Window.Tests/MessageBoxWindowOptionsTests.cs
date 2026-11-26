#if AVALONIA
using System.Reflection;

namespace Nickelony.Toolkit.MessageBox.Avalonia.Tests;

#else
using System.Reflection;

namespace Nickelony.Toolkit.MessageBox.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Verifies the options record of a box: every option has the documented default, a <c>with</c> expression
/// copies the record, and an option that does not fit its type fails where it is assigned. The record holds what a box
/// says and does and no look.
/// </summary>
[STATestClass]
public sealed class MessageBoxWindowOptionsTests
{
	private static readonly MessageBoxWindowOptions s_default = MessageBoxWindowOptions.Default;

	[TestMethod]
	public void Default_EveryOption_HasItsDocumentedDefault()
	{
		Dictionary<string, Action<object?>> expected = ExpectedDefaults();

		string[] settings =
		[
			.. typeof(MessageBoxWindowOptions)
				.GetProperties(BindingFlags.Public | BindingFlags.Instance)
				.Select(property => property.Name)
				.Where(name => name != "EqualityContract")
				.Order(StringComparer.Ordinal),
		];

		Assert.AreSequenceEqual(expected.Keys.Order(StringComparer.Ordinal), settings);

		foreach (string setting in settings)
		{
			object? actual = typeof(MessageBoxWindowOptions).GetProperty(setting)!.GetValue(s_default);

			try
			{
				expected[setting](actual);
			}
			catch (AssertFailedException exception)
			{
				throw new AssertFailedException($"The default of {setting} is wrong. {exception.Message}", exception);
			}
		}
	}

	[TestMethod]
	public void Default_IsTheInstanceOfTheDefaultsOfEveryOption() => Assert.AreEqual(new MessageBoxWindowOptions(), s_default);

	[TestMethod]
	public void TheRecord_HoldsNoLook()
	{
		string[] lookNames = ["Brush", "Geometry", "Padding", "Spacing", "Orientation", "Alignment", "Width", "Height", "Background", "StyleKey"];

		string[] looks =
		[
			.. typeof(MessageBoxWindowOptions)
				.GetProperties(BindingFlags.Public | BindingFlags.Instance)
				.Select(property => property.Name)
				.Where(name => lookNames.Any(look => name.Contains(look, StringComparison.Ordinal))),
		];

		Assert.IsEmpty(looks, "A look is a property or a key of the content: " + string.Join(", ", looks));
	}

	[TestMethod]
	public void With_CopiesTheOptionsAndLeavesTheOriginalAlone()
	{
		MessageBoxWindowOptions changed = s_default with
		{
			Modal = ModalOptions.Default with { ShowInTaskbar = true, Presentation = ModalPresentationMode.Overlay },
		};

		Assert.IsTrue(changed.Modal.ShowInTaskbar);
		Assert.AreEqual(ModalPresentationMode.Overlay, changed.Modal.Presentation);
		Assert.IsFalse(s_default.Modal.ShowInTaskbar);
		Assert.AreEqual(ModalPresentationMode.Automatic, s_default.Modal.Presentation);
	}

	[TestMethod]
	public void ANullLabels_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => _ = s_default with { Labels = null! });

	[TestMethod]
	public void ANullModal_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => _ = s_default with { Modal = null! });

	private static Action<object?> Is(object? expected) => actual => Assert.AreEqual(expected, actual);

	private static Dictionary<string, Action<object?>> ExpectedDefaults()
	{
		Dictionary<string, Action<object?>> expected = new(StringComparer.Ordinal)
		{
			[nameof(MessageBoxWindowOptions.Labels)] = actual => Assert.AreSame(MessageBoxLabels.Default, actual),
			[nameof(MessageBoxWindowOptions.Modal)] = actual => Assert.AreSame(ModalOptions.Default, actual),
			[nameof(MessageBoxWindowOptions.CustomIcon)] = Is(null),
			[nameof(MessageBoxWindowOptions.QuestionIconOverride)] = Is(null),
			[nameof(MessageBoxWindowOptions.ErrorIconOverride)] = Is(null),
			[nameof(MessageBoxWindowOptions.WarningIconOverride)] = Is(null),
			[nameof(MessageBoxWindowOptions.InformationIconOverride)] = Is(null),
			[nameof(MessageBoxWindowOptions.ConfigureContent)] = Is(null),
#if !AVALONIA
			[nameof(MessageBoxWindowOptions.UsePathIcons)] = Is(false),
			[nameof(MessageBoxWindowOptions.PlaysSound)] = Is(true),
			[nameof(MessageBoxWindowOptions.SoundOverride)] = Is(null),
#endif // AVALONIA
		};

		return expected;
	}
}
