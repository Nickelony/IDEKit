using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Logging;

namespace Nickelony.Toolkit.Theming.Avalonia.Tests;

/// <summary>
/// Verifies that a lookless control without a template logs one warning for its type, and that a control
/// with a template logs none.
/// </summary>
[TestClass]
public sealed partial class MissingTemplateReporterTests
{
	private static readonly Uri s_include = new("avares://Nickelony.Toolkit.Example/Themes/Generic.axaml");

	[TestMethod]
	public void ReportIfMissing_ForTwoControlsOfOneTypeWithoutATemplate_LogsOneWarning()
	{
		using var sink = new RecordingLogSink();

		using (AvaloniaToolkitTestHost.ShowInHostWindow(new UnthemedControl()))
		using (AvaloniaToolkitTestHost.ShowInHostWindow(new UnthemedControl()))
		{
			Assert.HasCount(1, sink.Warnings);

			Assert.Contains(nameof(UnthemedControl), sink.Warnings[0]);
			Assert.Contains(s_include.ToString(), sink.Warnings[0]);
		}
	}

	[TestMethod]
	public void ReportIfMissing_ForTwoTypesWithoutATemplate_LogsOneWarningForEach()
	{
		using var sink = new RecordingLogSink();

		using (AvaloniaToolkitTestHost.ShowInHostWindow(new FirstUnthemedControl()))
		using (AvaloniaToolkitTestHost.ShowInHostWindow(new SecondUnthemedControl()))
		{
			Assert.HasCount(2, sink.Warnings);

			Assert.Contains(nameof(FirstUnthemedControl), sink.Warnings[0]);
			Assert.Contains(nameof(SecondUnthemedControl), sink.Warnings[1]);
		}
	}

	[TestMethod]
	public void ReportIfMissing_ForAControlWithATemplate_LogsNothing()
	{
		using var sink = new RecordingLogSink();

		var control = new TemplatedUnthemedControl { Template = new FuncControlTemplate((_, _) => new Border()) };

		using (AvaloniaToolkitTestHost.ShowInHostWindow(control))
			Assert.IsEmpty(sink.Warnings);
	}

	[TestMethod]
	public void ReportIfMissing_ANullArgument_Throws()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => MissingTemplateReporter.ReportIfMissing(null!, s_include));
		Assert.ThrowsExactly<ArgumentNullException>(() => MissingTemplateReporter.ReportIfMissing(new UnthemedControl(), null!));
	}

	[TestMethod]
	public void ReportMissingPart_ForTwoControlsOfOneTypeAndPart_LogsOneWarning_AndAnotherPartLogsAnother()
	{
		using var sink = new RecordingLogSink();

		MissingTemplateReporter.ReportMissingPart(new PartlessControl(), "PART_Example");
		MissingTemplateReporter.ReportMissingPart(new PartlessControl(), "PART_Example");
		MissingTemplateReporter.ReportMissingPart(new PartlessControl(), "PART_Other");

		Assert.HasCount(2, sink.Warnings);

		Assert.Contains(nameof(PartlessControl), sink.Warnings[0]);
		Assert.Contains("PART_Example", sink.Warnings[0]);
		Assert.Contains("PART_Other", sink.Warnings[1]);
	}

	[TestMethod]
	public void ReportMissingPart_ANullArgument_Throws()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => MissingTemplateReporter.ReportMissingPart(null!, "PART_Example"));
		Assert.ThrowsExactly<ArgumentNullException>(() => MissingTemplateReporter.ReportMissingPart(new PartlessControl(), null!));
	}

	private sealed class PartlessControl : TemplatedControl;

	private abstract class ReportingControl : TemplatedControl
	{
		protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
		{
			base.OnAttachedToVisualTree(e);
			MissingTemplateReporter.ReportIfMissing(this, s_include);
		}
	}

	private sealed class UnthemedControl : ReportingControl;

	private sealed class FirstUnthemedControl : ReportingControl;

	private sealed class SecondUnthemedControl : ReportingControl;

	private sealed class TemplatedUnthemedControl : ReportingControl;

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
