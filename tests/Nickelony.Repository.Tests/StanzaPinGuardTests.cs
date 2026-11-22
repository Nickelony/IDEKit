using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Nickelony.Testing;

namespace Nickelony.Repository.Tests;

/// <summary>
/// Holds the <c>ZA</c> severity pins of <c>.editorconfig</c> to the rules of the Stanza checkout, because an id
/// that names no rule is ignored without a report.
/// </summary>
/// <remarks>
/// The checkout is the one the build loaded its analyzers from: the test project bakes the evaluated
/// <c>StanzaRepoRoot</c> property into the assembly, so a <c>-p:StanzaRepoRoot</c> argument moves the guard together
/// with the analyzers. The guard is inconclusive when the build loaded no Stanza analyzers, which is when the analyzer
/// project of that checkout is missing, as <c>Directory.Build.props</c> decides. When the analyzers did load, a missing rule
/// folder or a folder without a rule page fails the guard.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Repository)]
public sealed partial class StanzaPinGuardTests
{
	private const string CheckoutMetadataKey = "StanzaRepoRoot";
	private const string PinnedSection = "*.cs";

	[TestMethod]
	public void EditorConfig_PinsEachRuleOfTheStanzaCheckoutOnce()
	{
		string checkout = Path.GetFullPath(BuiltCheckout(), RepositoryPaths.Root());
		string analyzerProject = Path.Combine(checkout, "src", "Nickelony.Stanza.Analyzers", "Nickelony.Stanza.Analyzers.csproj");

		if (!File.Exists(analyzerProject))
			Assert.Inconclusive($"The build loaded no Stanza analyzers, because '{analyzerProject}' does not exist, so the pins cannot be compared with its rules.");

		string rules = Path.Combine(checkout, "docs", "rules");

		Assert.IsTrue(Directory.Exists(rules), $"The Stanza checkout '{checkout}' supplied the analyzers to the build but holds no rule folder '{rules}'.");

		string[] ruleIds = [.. Directory.EnumerateFiles(rules, "ZA*.md").Select(file => RuleFileRegex().Match(Path.GetFileName(file)).Groups[1].Value)];

		Assert.IsNotEmpty(ruleIds, $"The checkout holds no rule page in '{rules}'.");

		string[] drift = [.. FindDrift(PinsBySection(File.ReadAllText(RepositoryPaths.Below(".editorconfig"))), ruleIds)];

		Assert.IsEmpty(
			drift,
			"Each rule of the Stanza checkout needs one pin in the [*.cs] section of .editorconfig, and a pin in any section names a rule:"
				+ Environment.NewLine
				+ string.Join(Environment.NewLine, drift)
		);
	}

	// The sample pins one rule twice, pins one that no rule has, leaves one rule unpinned, and holds a later section that pins a rule
	// that is already pinned above and one that does not exist.
	[TestMethod]
	public void FindDrift_ReportsAnUnpinnedRuleAnUnknownPinAndARepeatedPin()
	{
		const string sample = """
			root = true

			[*.cs]
			dotnet_diagnostic.ZA0001.severity = warning
			dotnet_diagnostic.ZA0001.severity = none
			dotnet_diagnostic.ZA0002.severity = warning
			dotnet_diagnostic.ZA9999.severity = warning
			dotnet_diagnostic.IDE0005.severity = warning

			[tests/**/*.cs]
			dotnet_diagnostic.ZA0002.severity = none
			dotnet_diagnostic.ZA8888.severity = none
			""";

		string[] drift = [.. FindDrift(PinsBySection(sample), ["ZA0001", "ZA0002", "ZA0003"])];

		CollectionAssert.AreEqual(
			new[] { "ZA0001 is pinned 2 times.", "ZA0003 has no pin.", "ZA8888 names no rule in [tests/**/*.cs].", "ZA9999 names no rule in [*.cs]." },
			drift,
			string.Join(Environment.NewLine, drift)
		);
	}

	[GeneratedRegex(@"^dotnet_diagnostic\.(ZA\d{4})\.severity\s*=", RegexOptions.Multiline)]
	private static partial Regex PinLineRegex();

	[GeneratedRegex(@"^(ZA\d{4})-")]
	private static partial Regex RuleFileRegex();

	private static string BuiltCheckout()
	{
		string? configured = typeof(StanzaPinGuardTests)
			.Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
			.FirstOrDefault(attribute => attribute.Key == CheckoutMetadataKey)
			?.Value;

		if (string.IsNullOrWhiteSpace(configured))
			Assert.Fail($"The test project bakes no '{CheckoutMetadataKey}' metadata, so the guard cannot tell which checkout the build used.");

		return configured;
	}

	// A section runs from its header to the next one, and the preamble before the first header holds no pin.
	private static (string Section, string[] Pins)[] PinsBySection(string editorConfig)
	{
		return
		[
			.. Regex
				.Split(editorConfig, @"^\[", RegexOptions.Multiline)
				.Skip(1)
				.Select(text => (Section: text[..text.IndexOf(']')], Pins: PinIds(text))),
		];
	}

	private static string[] PinIds(string section) => [.. PinLineRegex().Matches(section).Select(match => match.Groups[1].Value)];

	// Only the [*.cs] section holds one pin for each rule; a later section only overrides a pin for some files, so it needs no pin for a rule.
	private static IEnumerable<string> FindDrift((string Section, string[] Pins)[] sections, string[] ruleIds)
	{
		string[] pins = [.. sections.Where(section => section.Section == PinnedSection).SelectMany(section => section.Pins)];

		foreach (string id in ruleIds.Order(StringComparer.Ordinal))
		{
			int count = pins.Count(pin => pin == id);

			if (count == 0)
				yield return id + " has no pin.";
			else if (count > 1)
				yield return id + " is pinned " + count + " times.";
		}

		IEnumerable<string> unknown = sections
			.SelectMany(section => section.Pins.Distinct().Where(pin => !ruleIds.Contains(pin)).Select(pin => (section.Section, Pin: pin)))
			.Distinct()
			.OrderBy(entry => entry.Pin, StringComparer.Ordinal)
			.ThenBy(entry => entry.Section, StringComparer.Ordinal)
			.Select(entry => $"{entry.Pin} names no rule in [{entry.Section}].");

		foreach (string message in unknown)
			yield return message;
	}
}
