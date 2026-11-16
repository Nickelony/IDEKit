using System.Globalization;
using Nickelony.Toolkit.KeyBindings.Testing;

namespace Nickelony.Toolkit.KeyBindings.Wpf.Tests;

/// <summary>
/// Covers what the WPF gesture formatter shows under a keyboard layout: a stroke by position, and the label
/// of a punctuation key.
/// </summary>
[STATestClass]
public sealed class KeyGestureDisplayTextFormatterLayoutTests
{
	private static readonly KeyGestureDisplayTextFormatter s_formatter = new(CultureInfo.InvariantCulture);

	[TestMethod]
	public void GetDisplayText_AStrokeByPosition_ShowsTheGestureOfTheKeyTheLayoutGivesThePlace()
	{
		var stroke = new KeyStroke(KeyCode.W, KeyModifiers.Control, KeyStrokeKind.Position);

		Assert.AreEqual("Ctrl+Z", s_formatter.GetDisplayText(stroke, TestKeyLayouts.Azerty));
		Assert.AreEqual("Ctrl+W", s_formatter.GetDisplayText(stroke, TestKeyLayouts.Qwerty));
		Assert.AreEqual("Control+[W]", s_formatter.GetDisplayText(stroke, layout: null), "The canonical text carries the canonical modifier names.");
	}

	/// <summary>
	/// The label of the cap replaces what WPF's own key text says, which is <c>OemQuestion</c> for the slash key.
	/// </summary>
	[TestMethod]
	public void GetDisplayText_APunctuationKeyWithALabel_ShowsTheLabelWhereWpfSaysOemQuestion()
	{
		var stroke = new KeyStroke(KeyCode.Slash, KeyModifiers.Control);

		Assert.AreEqual("Ctrl+#", s_formatter.GetDisplayText(stroke, TestKeyLayouts.German));
		Assert.AreEqual("Ctrl+OemQuestion", s_formatter.GetDisplayText(stroke, TestKeyLayouts.Qwerty));
		Assert.AreEqual("Ctrl+OemQuestion", s_formatter.GetDisplayText(stroke, layout: null));
	}

	[TestMethod]
	public void GetDisplayText_AKeyWithALabelAndNoModifiers_ShowsTheLabelAlone() =>
		Assert.AreEqual("^", s_formatter.GetDisplayText(new KeyStroke(KeyCode.Backslash, KeyModifiers.None), TestKeyLayouts.German));

	/// <summary>A memo keyed by key, modifiers and culture alone would serve the text of an earlier layout.</summary>
	[TestMethod]
	public void GetDisplayText_AfterTheLayoutChanged_DoesNotServeTheTextOfTheEarlierLayout()
	{
		var stroke = new KeyStroke(KeyCode.Slash, KeyModifiers.Control);

		Assert.AreEqual("Ctrl+OemQuestion", s_formatter.GetDisplayText(stroke, TestKeyLayouts.Qwerty));
		Assert.AreEqual("Ctrl+#", s_formatter.GetDisplayText(stroke, TestKeyLayouts.German));
		Assert.AreEqual("Ctrl+OemQuestion", s_formatter.GetDisplayText(stroke, TestKeyLayouts.Qwerty));
	}

	[TestMethod]
	public void GetDisplayText_ALetterWithALabelInTheLayout_ShowsItsKeyName()
	{
		var layout = new KeyLayout(new Dictionary<KeyCode, KeyCode>(), new Dictionary<KeyCode, string> { [KeyCode.A] = "ф" });
		Assert.AreEqual("Ctrl+A", s_formatter.GetDisplayText(new KeyStroke(KeyCode.A, KeyModifiers.Control), layout));
	}
}
