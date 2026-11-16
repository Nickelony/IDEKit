using System.Text.RegularExpressions;
using Avalonia.Logging;
using Avalonia.Styling;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

/// <summary>
/// Verifies that a popup frame whose theme the host never included logs one warning that names the theme to include.
/// </summary>
[STATestClass]
public sealed partial class FeaturePopupChromeMissingThemeTests
{
	[TestMethod]
	public void AFrameWithoutATemplate_LogsOneWarningForItsType_AndNamesTheThemeToInclude()
	{
		using var sink = new RecordingLogSink();

		// An empty control theme stands for the theme that the host did not include: it selects the type and gives it no template.
		var first = new FeaturePopupChrome() { Theme = new ControlTheme(typeof(FeaturePopupChrome)) };
		var second = new FeaturePopupChrome() { Theme = new ControlTheme(typeof(FeaturePopupChrome)) };

		using (TestHost.ShowInHostWindow(first))
		using (TestHost.ShowInHostWindow(second))
		{
			Assert.IsNull(first.Template);
			Assert.HasCount(1, sink.Warnings);

			Assert.Contains(nameof(FeaturePopupChrome), sink.Warnings[0]);
			Assert.Contains(LanguageFeaturesResourceKeys.ThemeUri.ToString(), sink.Warnings[0]);
		}
	}

	[TestMethod]
	public void AFrameWithItsTheme_LogsNothing()
	{
		using var sink = new RecordingLogSink();

		using (TestHost.Realize(new FeaturePopupChrome()))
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
