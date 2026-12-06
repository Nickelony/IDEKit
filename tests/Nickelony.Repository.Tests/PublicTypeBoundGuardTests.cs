using System;
using System.Collections.Generic;
using System.Linq;
using Nickelony.Testing;

namespace Nickelony.Repository.Tests;

/// <summary>
/// A namespace holds at most 30 public types, so a package with more takes feature namespaces and no host imports
/// the types of an audience it does not serve. A namespace that is larger by design is listed with its reason.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Repository)]
public sealed class PublicTypeBoundGuardTests
{
	private const string Guard = nameof(PublicTypeBoundGuardTests);

	private const int Bound = 30;

	// A namespace with more public types than the bound, keyed by the namespace.
	private static readonly AllowList s_largeNamespaces = new(
		"large namespaces",

		(
			"Nickelony.CodeKit.Documents",
			"The host-facing surface of the document store: its interfaces and its operations, each with a request, a result and an outcome, which a host imports with one import, as the root namespace rows say, while the failure, file-system, reload and replacement types sit in their own namespaces."
		),

		(
			"Nickelony.Lsp.Protocol",
			"The wire model: the records of the specification, which the protocol names flat and no host imports by audience."
		),

		(
			"Nickelony.Toolkit.TreeList",
			"The host-facing surface of a tree list: its source, controller, edit and drag policies and their records and enums, which a host wires together with one import."
		),

		(
			"Nickelony.Toolkit.KeyBindings",
			"The host-facing surface of the key bindings: the service, its results and its helpers, which one import serves, while the entries of the override document already sit in a namespace of their own."
		)
	);

	[TestMethod]
	public void ANamespaceHoldsNoMoreThanThirtyPublicTypes()
	{
		Dictionary<string, int> counts = new(StringComparer.Ordinal);

		foreach (string type in RepositoryModel.PublicTypeNames())
		{
			int lastDot = type.LastIndexOf('.');

			if (lastDot < 0)
				continue;

			string ns = type[..lastDot];
			counts[ns] = counts.GetValueOrDefault(ns) + 1;
		}

		Assert.IsNotEmpty(counts, "No public type sits in a namespace, so the guard counts nothing.");

		List<string> violations = [];

		foreach ((string ns, int count) in counts.Where(pair => pair.Value > Bound).OrderBy(pair => pair.Key, StringComparer.Ordinal))
		{
			if (!s_largeNamespaces.Allows(ns))
			{
				violations.Add(
					s_largeNamespaces.Rejection(
						$"{ns} holds {count} public types, and the bound is {Bound}. Split it by audience, or list it with the reason it stays whole.",
						Guard
					)
				);
			}
		}

		violations.AddRange(s_largeNamespaces.UnmatchedMessages(Guard));

		Assert.IsEmpty(violations, "Large namespaces:" + Environment.NewLine + string.Join(Environment.NewLine, violations));
	}
}
