using System.Diagnostics;
using System.Globalization;
using System.Windows.Controls;

namespace Nickelony.Toolkit.Theming.Wpf.Tests;

/// <summary>
/// Verifies that a template without an essential part writes one trace warning for the type and the part, and no more.
/// </summary>
[STATestClass]
public sealed class MissingTemplateReporterTests
{
	[TestMethod]
	public void ReportMissingPart_ForTwoControlsOfOneTypeAndPart_WritesOneWarning_AndAnotherPartWritesAnother()
	{
		using var listener = new RecordingListener();

		MissingTemplateReporter.ReportMissingPart(new FirstControl(), "PART_Example");
		MissingTemplateReporter.ReportMissingPart(new FirstControl(), "PART_Example");
		MissingTemplateReporter.ReportMissingPart(new FirstControl(), "PART_Other");

		Assert.HasCount(2, listener.Warnings);

		Assert.Contains(nameof(FirstControl), listener.Warnings[0]);
		Assert.Contains("PART_Example", listener.Warnings[0]);
		Assert.Contains("PART_Other", listener.Warnings[1]);
	}

	[TestMethod]
	public void ReportMissingPart_ForTwoTypesWithTheSamePart_WritesOneWarningForEach()
	{
		using var listener = new RecordingListener();

		MissingTemplateReporter.ReportMissingPart(new SecondControl(), "PART_Example");
		MissingTemplateReporter.ReportMissingPart(new ThirdControl(), "PART_Example");

		Assert.HasCount(2, listener.Warnings);
	}

	[TestMethod]
	public void ReportMissingPart_ANullArgument_Throws()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => MissingTemplateReporter.ReportMissingPart(null!, "PART_Example"));
		Assert.ThrowsExactly<ArgumentNullException>(() => MissingTemplateReporter.ReportMissingPart(new FirstControl(), null!));
	}

	private sealed class FirstControl : Control;

	private sealed class SecondControl : Control;

	private sealed class ThirdControl : Control;

	/// <summary>Captures the warnings that go to <see cref="Trace"/> and removes itself when disposed.</summary>
	private sealed class RecordingListener : TraceListener
	{
		public RecordingListener() => Trace.Listeners.Add(this);

		public List<string> Warnings { get; } = [];

		public override void Write(string? message) { }

		public override void WriteLine(string? message) { }

		public override void TraceEvent(TraceEventCache? eventCache, string source, TraceEventType eventType, int id, string? message)
		{
			if (eventType == TraceEventType.Warning && message is not null)
				Warnings.Add(message);
		}

		public override void TraceEvent(
			TraceEventCache? eventCache,
			string source,
			TraceEventType eventType,
			int id,
			string? format,
			params object?[]? args
		)
		{
			if (eventType == TraceEventType.Warning && format is not null)
				Warnings.Add(args is { Length: > 0 } ? string.Format(CultureInfo.InvariantCulture, format, args) : format);
		}

		protected override void Dispose(bool disposing)
		{
			if (disposing)
				Trace.Listeners.Remove(this);

			base.Dispose(disposing);
		}
	}
}
