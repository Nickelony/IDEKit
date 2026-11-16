using System;
using System.Linq;
using System.Xml.Linq;

namespace Nickelony.Repository.Tests;

/// <summary>
/// Reads <c>Directory.Build.targets</c> as XML, so a guard asserts on the targets, groups and conditions that the build
/// evaluates and not on the text of the file.
/// </summary>
internal static class BuildTargets
{
	/// <summary>The root file of the build targets, which every project below the repository imports.</summary>
	internal static XDocument Load() => XDocument.Load(RepositoryPaths.Below("Directory.Build.targets"));

	/// <summary>The target with a name, which hooks into the build before or after another target.</summary>
	/// <param name="name">The <c>Name</c> of the target.</param>
	/// <param name="hook">The attribute that places the target, <c>BeforeTargets</c> or <c>AfterTargets</c>.</param>
	/// <param name="hookedTarget">The target that the hook names.</param>
	/// <remarks>
	/// The call fails when the target is missing or hooks into another point, because the rule it carries
	/// would then never run.
	/// </remarks>
	internal static XElement Target(string name, string hook, string hookedTarget)
	{
		XElement? target = Load().Descendants("Target").FirstOrDefault(element => (string?)element.Attribute("Name") == name);

		Assert.IsNotNull(target, $"Directory.Build.targets defines no {name} target, so the build does not enforce the rule it carries.");

		Assert.AreEqual(
			hookedTarget,
			(string?)target.Attribute(hook),
			$"The {name} target of Directory.Build.targets does not run with {hook}=\"{hookedTarget}\", so it does not fire where the rule needs it."
		);

		return target;
	}

	/// <summary>The <c>Condition</c> of an element, with each run of white space collapsed to one space.</summary>
	internal static string Condition(XElement element) =>
		string.Join(' ', ((string?)element.Attribute("Condition") ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

	/// <summary>Reports whether the <c>Condition</c> of an element holds every fragment.</summary>
	internal static bool ConditionHolds(XElement element, params string[] fragments)
	{
		string condition = Condition(element);
		return fragments.All(fragment => condition.Contains(fragment, StringComparison.Ordinal));
	}
}
