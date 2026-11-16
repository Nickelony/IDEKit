using System.Text.RegularExpressions;
using Avalonia.Logging;
using Avalonia.Styling;
using Nickelony.CodeKit.Editor.Avalonia.FindReplace;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

/// <summary>
/// Verifies that a find bar whose theme the host never included logs one warning that names the theme to include.
/// </summary>
[STATestClass]
public sealed partial class FindBarMissingThemeTests
{
	[TestMethod]
	public void ABarWithoutATemplate_LogsOneWarningForItsType_AndNamesTheThemeToInclude()
	{
		using var sink = new RecordingLogSink();

		// An empty control theme stands for the theme that the host did not include: it selects the type and gives it no template.
		var first = new FindBar(TestHost.CreateEditor("foo")) { Theme = new ControlTheme(typeof(FindBar)) };
		var second = new FindBar(TestHost.CreateEditor("foo")) { Theme = new ControlTheme(typeof(FindBar)) };

		using (TestHost.ShowInHostWindow(first))
		using (TestHost.ShowInHostWindow(second))
		{
			Assert.IsNull(first.Template);
			Assert.HasCount(1, sink.Warnings);

			Assert.Contains(nameof(FindBar), sink.Warnings[0]);
			Assert.Contains(EditorResourceKeys.ThemeUri.ToString(), sink.Warnings[0]);
		}
	}

	[TestMethod]
	public void ABarWithItsTheme_LogsNothing()
	{
		using var sink = new RecordingLogSink();

		using (TestHost.Realize(new FindBar(TestHost.CreateEditor("foo"))))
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
