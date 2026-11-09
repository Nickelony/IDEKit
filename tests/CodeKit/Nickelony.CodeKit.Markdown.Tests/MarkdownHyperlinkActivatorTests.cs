using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.Markdown.Tests;

[TestClass]
public sealed class MarkdownHyperlinkActivatorTests
{
	[TestMethod]
	public void TryOpenHyperlink_AShortTargetThatFailsToOpen_IsLoggedWhole()
	{
		var logger = new RecordingLogger();
		var options = new MarkdownRenderOptions { OpenExternalUri = _ => throw new InvalidOperationException("opener failure"), Logger = logger };

		Assert.IsFalse(MarkdownHyperlinkActivator.TryOpenHyperlink(new Uri("https://example.com/docs"), options));

		RecordingLogger.LogEntry entry = logger.Entries.Single();

		Assert.AreEqual(2001, entry.EventId.Id);
		Assert.AreEqual(LogLevel.Warning, entry.Level);
		Assert.Contains("'https://example.com/docs'", entry.Message);
		Assert.DoesNotContain("[cut:", entry.Message);
	}

	[TestMethod]
	public void TryOpenHyperlink_ATargetPastTheLoggedBound_IsLoggedCutWithANote()
	{
		var logger = new RecordingLogger();
		var options = new MarkdownRenderOptions { OpenHyperlink = _ => throw new InvalidOperationException("opener failure"), Logger = logger };

		string target = "https://example.com/" + new string('a', 10 * TextTruncator.DefaultMaxLoggedCharacters);

		Assert.IsFalse(MarkdownHyperlinkActivator.TryOpenHyperlink(new Uri(target), options));

		string message = logger.Entries.Single().Message;

		Assert.StartsWith("Opening hyperlink 'https://example.com/aaaa", message);
		Assert.Contains($"[cut: {target.Length} characters]", message);
		Assert.IsLessThan(TextTruncator.DefaultMaxLoggedCharacters + 200, message.Length);
	}
}
