using System.Text.RegularExpressions;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Logging;
using Avalonia.Styling;

namespace Nickelony.Toolkit.DragAndDrop.Avalonia.Tests;

/// <summary>
/// Verifies that a drag and drop control whose theme the host did not include logs one warning for its type that names
/// the theme to include.
/// </summary>
[STATestClass]
public sealed partial class DragAndDropMissingThemeTests
{
	[TestMethod]
	public void AControlWithoutATemplate_LogsOneWarningForItsType_AndNamesTheThemeToInclude()
	{
		using RecordingLogSink sink = new();

		// A theme with no template stands for an application that did not include the theme of the package.
		DropLine first = new() { Theme = new ControlTheme(typeof(DropLine)) };
		DropLine second = new() { Theme = new ControlTheme(typeof(DropLine)) };

		using (AvaloniaToolkitTestHost.ShowInHostWindow(first))
		using (AvaloniaToolkitTestHost.ShowInHostWindow(second))
		{
			Assert.HasCount(1, sink.Warnings);

			Assert.Contains(nameof(DropLine), sink.Warnings[0]);
			Assert.Contains(DragAndDropResourceKeys.ThemeUri.ToString(), sink.Warnings[0]);

			Assert.AreEqual(0, first.TemplateApplyCount);
		}
	}

	[TestMethod]
	[DataRow(typeof(DropHighlight))]
	[DataRow(typeof(DropHint))]
	[DataRow(typeof(DragPreview))]
	public void EveryOtherControlOfThePackage_LogsItsOwnWarning(Type type)
	{
		using RecordingLogSink sink = new();

		var control = (TemplatedControl)Activator.CreateInstance(type)!;

		control.Theme = new ControlTheme(type);

		using (AvaloniaToolkitTestHost.ShowInHostWindow(control))
		{
			Assert.HasCount(1, sink.Warnings);
			Assert.Contains(type.Name, sink.Warnings[0]);
		}
	}

	/// <summary>
	/// Captures the warnings of the Avalonia logger for the control area and restores the previous sink when disposed.
	/// </summary>
	private sealed partial class RecordingLogSink : ILogSink, IDisposable
	{
		private readonly ILogSink? _previous = Logger.Sink;

		public RecordingLogSink() => Logger.Sink = this;

		public List<string> Warnings { get; } = [];

		public bool IsEnabled(LogEventLevel level, string area) => level == LogEventLevel.Warning && area == LogArea.Control;

		public void Log(LogEventLevel level, string area, object? source, string messageTemplate) => Record(level, area, messageTemplate);

		public void Log(LogEventLevel level, string area, object? source, string messageTemplate, params object?[] propertyValues) =>
			Record(level, area, messageTemplate, propertyValues);

		public void Dispose() => Logger.Sink = _previous;

		private void Record(LogEventLevel level, string area, string template, params object?[] values)
		{
			if (level != LogEventLevel.Warning || area != LogArea.Control)
				return;

			int index = 0;
			string text = Placeholder().Replace(template, _ => values[index++]?.ToString() ?? string.Empty);

			Warnings.Add(text);
		}

		[GeneratedRegex(@"\{[^}]+\}")]
		private static partial Regex Placeholder();
	}
}
