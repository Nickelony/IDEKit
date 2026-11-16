using System.Text.RegularExpressions;
using Avalonia.Logging;
using Avalonia.Styling;
using Nickelony.CodeKit.Editor.Avalonia.Diff;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

/// <summary>
/// Verifies that a diff panel and a merge panel whose theme the host never included log one warning for each type
/// that names the theme to include.
/// </summary>
[STATestClass]
public sealed partial class DiffPanelMissingThemeTests
{
	[TestMethod]
	public void PanelsWithoutATemplate_LogOneWarningForEachType_AndNameTheThemeToInclude()
	{
		using var sink = new RecordingLogSink();

		// An empty control theme stands for the theme that the host did not include: it selects the type and gives it no template.
		var firstDiff = new DiffPanel { Theme = new ControlTheme(typeof(DiffPanel)) };
		var secondDiff = new DiffPanel { Theme = new ControlTheme(typeof(DiffPanel)) };
		var merge = new MergePanel { Theme = new ControlTheme(typeof(MergePanel)) };

		using (TestHost.ShowInHostWindow(firstDiff))
		using (TestHost.ShowInHostWindow(secondDiff))
		using (TestHost.ShowInHostWindow(merge))
		{
			Assert.IsNull(firstDiff.Template);
			Assert.HasCount(2, sink.Warnings);

			Assert.Contains(nameof(DiffPanel), sink.Warnings[0]);
			Assert.Contains(EditorResourceKeys.ThemeUri.ToString(), sink.Warnings[0]);
			Assert.Contains(nameof(MergePanel), sink.Warnings[1]);
		}
	}

	[TestMethod]
	public void PanelsWithTheirTheme_LogNothing()
	{
		using var sink = new RecordingLogSink();

		using (TestHost.Realize(new DiffPanel()))
		using (TestHost.Realize(new MergePanel()))
			Assert.IsEmpty(sink.Warnings);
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
