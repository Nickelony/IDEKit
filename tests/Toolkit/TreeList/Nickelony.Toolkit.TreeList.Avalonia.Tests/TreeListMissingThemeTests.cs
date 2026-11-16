using Avalonia.Controls;
using Avalonia.Logging;
using Avalonia.Styling;

namespace Nickelony.Toolkit.TreeList.Avalonia.Tests;

/// <summary>
/// Verifies that a list or a row whose theme the host did not include logs one warning for its type that names
/// the theme to include.
/// </summary>
[STATestClass]
public sealed partial class TreeListMissingThemeTests
{
	[TestMethod]
	public void AListWithoutATemplate_LogsOneWarningForItsType_AndNamesTheThemeToInclude()
	{
		using ViewTestHost host = new([new FakeViewNode("a")]);
		using RecordingLogSink sink = new();

		// A theme with no template stands for an application that did not include the theme of the package.
		using TreeListView first = new(host.Controller) { Theme = new ControlTheme(typeof(TreeListView)) };
		using TreeListView second = new(host.Controller) { Theme = new ControlTheme(typeof(TreeListView)) };

		using (AvaloniaToolkitTestHost.ShowInHostWindow(first))
		using (AvaloniaToolkitTestHost.ShowInHostWindow(second))
		{
			Assert.HasCount(1, sink.Warnings);

			Assert.Contains(nameof(TreeListView), sink.Warnings[0]);
			Assert.Contains(TreeListResourceKeys.ThemeUri.ToString(), sink.Warnings[0]);

			Assert.IsNull(first.CanvasPart);
		}
	}

	[TestMethod]
	public void ARowWithoutATemplate_LogsOneWarningForItsType()
	{
		using ViewTestHost host = new([new FakeViewNode("a")]);
		using RecordingLogSink sink = new();

		TreeListRowElement row = new(host.View) { Theme = new ControlTheme(typeof(TreeListRowElement)) };

		using (AvaloniaToolkitTestHost.ShowInHostWindow(row))
		{
			Assert.HasCount(1, sink.Warnings);
			Assert.Contains(nameof(TreeListRowElement), sink.Warnings[0]);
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

		[System.Text.RegularExpressions.GeneratedRegex(@"\{[^}]+\}")]
		private static partial System.Text.RegularExpressions.Regex Placeholder();
	}
}
