using System.ComponentModel;
using System.Reflection;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using ICSharpCode.AvalonEdit.Editing;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

/// <summary>
/// Pins the high-contrast look of the editor: the Classic dictionary reads the system colors, selects with the system
/// highlight and its text color, and keeps the translucent tints at a strength where the window text still reads
/// on them.
/// </summary>
[STATestClass]
public sealed class EditorSurfaceClassicThemeTests
{
	// A pack address loads only after the Application type registered its scheme, which a host does by starting one and a test does by touching the type.
	static EditorSurfaceClassicThemeTests() => _ = Application.Current;

	private static ResourceDictionary Load(string name) =>
		new() { Source = new Uri($"pack://application:,,,/Nickelony.CodeKit.Editor.Wpf;component/Themes/{name}.xaml") };

	private static Style LoadTextAreaStyle() => (Style)Load("EditorSurface")[EditorResourceKeys.EditorSurfaceTextAreaStyle];

	[TestMethod]
	public void TheSelection_InClassic_IsTheOpaqueSystemHighlightWithItsTextColor()
	{
		ResourceDictionary classic = Load("Classic");

		var fill = (SolidColorBrush)classic[EditorResourceKeys.EditorSurfaceSelectionBrush];
		var text = (SolidColorBrush)classic[EditorResourceKeys.EditorSurfaceSelectionForeground];

		Assert.AreEqual(SystemColors.HighlightColor, fill.Color);
		Assert.AreEqual(1.0, fill.Opacity);
		Assert.AreEqual(SystemColors.HighlightTextColor, text.Color);
	}

	[TestMethod]
	[DataRow("Light")]
	[DataRow("Dark")]
	public void TheSelection_InLightAndDark_KeepsTheSyntaxColors(string variant) =>
		Assert.IsNull(Load(variant)[EditorResourceKeys.EditorSurfaceSelectionForeground]);

	[TestMethod]
	public void TheTextAreaStyle_ReadsTheSystemHighContrastSetting_ThroughOneTrigger()
	{
		var trigger = (DataTrigger)Assert.ContainsSingle(LoadTextAreaStyle().Triggers);
		var binding = (Binding)trigger.Binding;

		var setting = (PropertyInfo)Assert.ContainsSingle(binding.Path.PathParameters);

		Assert.AreEqual(typeof(SystemParameters), setting.DeclaringType);
		Assert.AreEqual(nameof(SystemParameters.HighContrast), setting.Name);
		Assert.AreEqual("True", trigger.Value?.ToString());
	}

	[TestMethod]
	public void TheTextAreaStyle_WhileTheTriggerHolds_RecolorsTheSelectedTextWithTheKeyOfTheTheme_AndOtherwiseKeepsTheSyntaxColors()
	{
		ResourceDictionary surface = Load("EditorSurface");
		var style = (Style)surface[EditorResourceKeys.EditorSurfaceTextAreaStyle];

		var trigger = (DataTrigger)Assert.ContainsSingle(style.Triggers);

		// The trigger reads the system setting, which no test can change, so the same trigger reads a source that the test switches.
		var highContrast = new HighContrastSource();

		trigger.Binding = new Binding(nameof(HighContrastSource.IsOn)) { Source = highContrast };

		var area = new TextArea();

		area.Resources.MergedDictionaries.Add(Load("Classic"));
		area.Resources.MergedDictionaries.Add(surface);

		area.Style = style;

		((ISupportInitialize)area).BeginInit();
		((ISupportInitialize)area).EndInit();

		Assert.IsNull(area.SelectionForeground);

		highContrast.IsOn = true;

		Assert.AreEqual(SystemColors.HighlightTextColor, ((SolidColorBrush)area.SelectionForeground).Color);

		highContrast.IsOn = false;

		Assert.IsNull(area.SelectionForeground);
	}

	[TestMethod]
	public void TheDiffTints_InClassic_AreTheHighlightAndTheWindowText_AtMostAsStrongAsTheTextStillReads()
	{
		ResourceDictionary classic = Load("Classic");

		var addedLine = (SolidColorBrush)classic[EditorResourceKeys.DiffPanelAddedLineBrush];
		var addedWord = (SolidColorBrush)classic[EditorResourceKeys.DiffPanelAddedInlineBrush];
		var removedLine = (SolidColorBrush)classic[EditorResourceKeys.DiffPanelRemovedLineBrush];
		var removedWord = (SolidColorBrush)classic[EditorResourceKeys.DiffPanelRemovedInlineBrush];

		Assert.AreEqual(SystemColors.HighlightColor, addedLine.Color);
		Assert.AreEqual(SystemColors.HighlightColor, addedWord.Color);
		Assert.AreEqual(SystemColors.WindowTextColor, removedLine.Color);
		Assert.AreEqual(SystemColors.WindowTextColor, removedWord.Color);

		// Below 0.4 a fill differs from the window by under 3:1 in a black theme, and above 0.6 the window text drops under 4.5:1 on it.
		foreach (SolidColorBrush tint in new[] { addedLine, addedWord, removedLine, removedWord })
			Assert.IsTrue(tint.Opacity is >= 0.4 and <= 0.6, $"{tint.Opacity}");

		Assert.IsLessThan(addedWord.Opacity, addedLine.Opacity);
		Assert.IsLessThan(removedWord.Opacity, removedLine.Opacity);
	}

	// A stand-in for SystemParameters.HighContrast that a test switches.
	private sealed class HighContrastSource : INotifyPropertyChanged
	{
		private bool _isOn;

		public event PropertyChangedEventHandler? PropertyChanged;

		public bool IsOn
		{
			get => _isOn;
			set
			{
				_isOn = value;
				PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsOn)));
			}
		}
	}
}
