using System.Globalization;

namespace Nickelony.Toolkit.Undo.Tests;

/// <summary>Makes random sessions, and shrinks one that breaks a property to the shortest that still does.</summary>
internal static class ScriptedSessionGenerator
{
	private static readonly string?[] s_authors = ["ada", "grace", "linus", null];

	private static readonly UndoPlaces[] s_places =
	[
		UndoPlaces.Of("r1/a"),
		UndoPlaces.Of("r1/b"),
		UndoPlaces.Of("r2/a"),
		UndoPlaces.Of("r1"),
		UndoPlaces.Of("r1/a", "r2/a"),
		UndoPlaces.Everything,
	];

	// Two places that do not touch, and one that holds both.
	private static readonly UndoPlaces[][] s_partsAndWholes =
	[
		[UndoPlaces.Of("r1/a"), UndoPlaces.Of("r1/b"), UndoPlaces.Of("r1")],
		[UndoPlaces.Of("r1/a"), UndoPlaces.Of("r2/a"), UndoPlaces.Of("r1/a", "r2/a")],
		[UndoPlaces.Of("r1"), UndoPlaces.Of("r2/a"), UndoPlaces.Everything],
	];

	private static readonly ScriptedCallKind[] s_common =
	[
		ScriptedCallKind.Record,
		ScriptedCallKind.Record,
		ScriptedCallKind.Record,
		ScriptedCallKind.Undo,
		ScriptedCallKind.Redo,
		ScriptedCallKind.UndoOwn,
		ScriptedCallKind.UndoOwn,
		ScriptedCallKind.RedoOwn,
		ScriptedCallKind.UndoStep,
		ScriptedCallKind.RedoStep,
		ScriptedCallKind.Save,
	];

	// Only the rules can say when the wait of a group ends.
	private static readonly ScriptedCallKind[] s_waiting = [ScriptedCallKind.WaitForGroup, ScriptedCallKind.StopWaiting];

	// Each kind of session mixes the common calls with others, because a session with every kind of call reaches few long chains of one kind.
	private static readonly ScriptedCallKind[][] s_themes =
	[
		[ScriptedCallKind.Record, ScriptedCallKind.Amend, ScriptedCallKind.Barrier],
		[ScriptedCallKind.BeginGroup, ScriptedCallKind.BeginGroup, ScriptedCallKind.CloseGroup, ScriptedCallKind.RevertGroup, ScriptedCallKind.Barrier],
		[ScriptedCallKind.BeginGroup, ScriptedCallKind.CloseGroup, ScriptedCallKind.Record, ScriptedCallKind.Amend, ScriptedCallKind.Amend],
		[ScriptedCallKind.BeginCapture, ScriptedCallKind.BeginCapture, ScriptedCallKind.CommitCapture, ScriptedCallKind.CommitCapture, ScriptedCallKind.DropCapture],
		[ScriptedCallKind.BeginCapture, ScriptedCallKind.CommitCapture, ScriptedCallKind.BeginGroup, ScriptedCallKind.CloseGroup, ScriptedCallKind.RevertGroup],
		[ScriptedCallKind.RecordSpanning, ScriptedCallKind.RecordSpanning, ScriptedCallKind.UndoHereOnly, ScriptedCallKind.Discard, ScriptedCallKind.Clear, ScriptedCallKind.Barrier],
		[ScriptedCallKind.RecordSpanning, ScriptedCallKind.BeginGroup, ScriptedCallKind.CloseGroup, ScriptedCallKind.UndoHereOnly, ScriptedCallKind.Clear],
		[ScriptedCallKind.ClearOwnEntries, ScriptedCallKind.ChangeOutside, ScriptedCallKind.RecordSpanning, ScriptedCallKind.BeginGroup, ScriptedCallKind.CloseGroup],
		[ScriptedCallKind.ChangeOutside, ScriptedCallKind.Amend, ScriptedCallKind.Amend, ScriptedCallKind.BeginGroup, ScriptedCallKind.CloseGroup],
		[ScriptedCallKind.Clear, ScriptedCallKind.BeginCapture, ScriptedCallKind.CommitCapture, ScriptedCallKind.DropCapture, ScriptedCallKind.BeginGroup, ScriptedCallKind.CloseGroup],
		[ScriptedCallKind.BeginSave, ScriptedCallKind.ReadSave, ScriptedCallKind.EndSave, ScriptedCallKind.Amend, ScriptedCallKind.BeginCapture, ScriptedCallKind.CommitCapture],
		[ScriptedCallKind.BeginSave, ScriptedCallKind.CopySave, ScriptedCallKind.ReadSave, ScriptedCallKind.EndSave, ScriptedCallKind.BeginCapture, ScriptedCallKind.DropCapture, ScriptedCallKind.Clear],
		[.. Enum.GetValues<ScriptedCallKind>().Except(s_waiting)],
	];

	private static readonly ScriptedCallKind[] s_groupsAmongSteps =
	[
		ScriptedCallKind.Record,
		ScriptedCallKind.Record,
		ScriptedCallKind.Record,
		ScriptedCallKind.Record,
		ScriptedCallKind.Record,
		ScriptedCallKind.Undo,
		ScriptedCallKind.Redo,
		ScriptedCallKind.UndoOwn,
		ScriptedCallKind.RedoOwn,
		ScriptedCallKind.UndoStep,
		ScriptedCallKind.BeginGroup,
		ScriptedCallKind.BeginGroup,
		ScriptedCallKind.CloseGroup,
		ScriptedCallKind.RevertGroup,
	];

	private static readonly ScriptedCallKind[][] s_besideGroups =
	[
		[],
		[ScriptedCallKind.BeginCapture, ScriptedCallKind.CommitCapture, ScriptedCallKind.DropCapture, ScriptedCallKind.Barrier],
		[ScriptedCallKind.WaitForGroup, ScriptedCallKind.StopWaiting],
		[ScriptedCallKind.BeginCapture, ScriptedCallKind.CommitCapture, ScriptedCallKind.WaitForGroup, ScriptedCallKind.WaitForGroup],
		[ScriptedCallKind.RecordSpanning, ScriptedCallKind.RecordSpanning, ScriptedCallKind.UndoHereOnly, ScriptedCallKind.RedoStep],
		[ScriptedCallKind.Barrier, ScriptedCallKind.Discard, ScriptedCallKind.Clear],
		[ScriptedCallKind.Save, ScriptedCallKind.BeginSave, ScriptedCallKind.ReadSave, ScriptedCallKind.EndSave],
	];

	private static readonly ScriptedCallKind[] s_acrossHistories =
	[
		ScriptedCallKind.Record,
		ScriptedCallKind.Record,
		ScriptedCallKind.Record,
		ScriptedCallKind.Record,
		ScriptedCallKind.BeginGroup,
		ScriptedCallKind.BeginGroup,
		ScriptedCallKind.CloseGroup,
		ScriptedCallKind.UndoHereOnly,
		ScriptedCallKind.FollowRefusals,
		ScriptedCallKind.Undo,
		ScriptedCallKind.Redo,
	];

	/// <summary>Makes the session of a seed.</summary>
	public static ScriptedSession Create(int seed)
	{
		Random random = new(seed);
		ScriptedCallKind[] kinds = [.. s_common, .. Pick(random, s_themes)];

		return new ScriptedSession(
			new UndoHistoryOptions { MaxDepth = Pick(random, 2, 3, 50, 50), MaxEstimatedBytes = Pick<long?>(random, null, null, 4) },
			[.. Enumerable.Range(0, random.Next(4, 26)).Select(_ => CreateCallWithOthers(random, kinds))]
		)
		{
			IsOtherOff = random.Next(8) == 0,
		};
	}

	/// <summary>
	/// Makes the session of a seed in which groups of several authors go over two histories, where each history sees only a
	/// part of what lies in the way.
	/// </summary>
	public static ScriptedSession CreateAcrossHistories(int seed)
	{
		Random random = new(seed);

		return new ScriptedSession(
			new UndoHistoryOptions { MaxDepth = Pick(random, 1, 2, 50, 50), MaxEstimatedBytes = Pick<long?>(random, null, null, 4) },
			[
				.. Enumerable
					.Range(0, random.Next(8, 26))
					.Select(_ => CreateCallWithOthers(random, s_acrossHistories))
					.Select(call => call with { History = random.Next(2), Slot = call.Slot ?? (random.Next(2) == 0 ? Pick(random, "G", "H", "K") : null) }),
			]
		)
		{
			IsOtherOff = random.Next(6) == 0,
		};
	}

	/// <summary>
	/// Makes the session of a seed out of the calls that <see cref="FakeRuleHistories"/> knows. It has few authors, places and
	/// names of groups, so the calls meet each other all the time.
	/// </summary>
	public static ScriptedSession CreateForRules(int seed)
	{
		Random random = new(seed);
		ScriptedCallKind[] kinds = [.. s_groupsAmongSteps, .. Pick(random, s_besideGroups)];
		UndoPlaces[] places = Pick(random, s_partsAndWholes);

		return new ScriptedSession(
			new UndoHistoryOptions { MaxDepth = Pick(random, 1, 2, 50, 50) },
			[.. Enumerable.Range(0, random.Next(8, 26)).Select(_ => CreateKnownCall())]
		);

		ScriptedCall CreateKnownCall()
		{
			ScriptedCall call = CreateCall(random, kinds);
			bool isRecord = call.Kind is ScriptedCallKind.Record or ScriptedCallKind.RecordSpanning;
			bool canBeInGroup = isRecord || IsRun(call.Kind) || call.Kind is ScriptedCallKind.BeginSave or ScriptedCallKind.Barrier;

			return call with
			{
				Author = Pick(random, "ada", "grace"),
				Places = Pick(random, places),
				Slot = canBeInGroup && random.Next(2) == 0 ? Pick(random, "G", "H") : call.Slot,
				Group = random.Next(2) == 0 ? Pick(random, "G", "H") : null,
				MergeKey = null,
				Fault = random.Next(3) == 0 ? call.Fault : ScriptedFault.None,
			};
		}
	}

	/// <summary>
	/// Makes the session of a seed for one author who names no places, records into a group while one is open, and shares
	/// steps of two histories only where no limit drops one.
	/// </summary>
	public static ScriptedSession CreateForOneAuthor(int seed)
	{
		Random random = new(seed);
		bool isSpanning = random.Next(2) == 0;

		ScriptedCallKind[] kinds =
		[
			ScriptedCallKind.Record,
			ScriptedCallKind.Record,
			isSpanning ? ScriptedCallKind.RecordSpanning : ScriptedCallKind.Record,
			ScriptedCallKind.Undo,
			ScriptedCallKind.UndoOwn,
			ScriptedCallKind.Redo,
			ScriptedCallKind.RedoOwn,
			.. Pick<ScriptedCallKind[]>(random, [], [ScriptedCallKind.BeginGroup, ScriptedCallKind.CloseGroup]),
			.. Pick<ScriptedCallKind[]>(random, [], [ScriptedCallKind.Save, ScriptedCallKind.Discard], [ScriptedCallKind.Save, ScriptedCallKind.Barrier, ScriptedCallKind.Clear]),
		];

		return new ScriptedSession(
			new UndoHistoryOptions { MaxDepth = Pick(random, 1, 2, 3, 50) },
			[
				.. Enumerable
					.Range(0, random.Next(4, 26))
					.Select(_ => CreateCall(random, kinds))
					.Select(call => call with { Author = null, Places = UndoPlaces.Everything, Slot = "G", Group = null, IsAlternative = false }),
			]
		)
		{
			IsByOneAuthor = true,
		};
	}

	/// <summary>Shortens a session as long as it breaks the same property.</summary>
	/// <param name="session">A session that breaks the property.</param>
	/// <param name="broken">The property, as <see cref="ScriptedSession.PlayAsync"/> reports it.</param>
	public static async Task<ScriptedSession> ShrinkAsync(ScriptedSession session, string broken)
	{
		bool isShorter = true;

		while (isShorter)
		{
			isShorter = false;

			foreach (int length in (int[])[8, 4, 2, 1])
			{
				for (int start = 0; start < session.Calls.Count; )
				{
					ScriptedSession shorter = session with { Calls = [.. session.Calls.Take(start), .. session.Calls.Skip(start + length)] };

					if (await shorter.PlayAsync().ConfigureAwait(false) == broken)
						(session, isShorter) = (shorter, true);
					else
						start++;
				}
			}

			for (int index = 0; index < session.Calls.Count; index++)
			{
				foreach (ScriptedCall simpler in Simplify(session.Calls[index], session.IsByOneAuthor))
				{
					ScriptedSession changed = session with { Calls = [.. session.Calls.Take(index), simpler, .. session.Calls.Skip(index + 1)] };

					if (await changed.PlayAsync().ConfigureAwait(false) == broken)
					{
						(session, isShorter) = (changed, true);
						break;
					}
				}
			}
		}

		return session;
	}

	/// <summary>Makes a call and, for some runs, the calls that other flows make while it runs.</summary>
	private static ScriptedCall CreateCallWithOthers(Random random, ScriptedCallKind[] kinds)
	{
		ScriptedCall call = CreateCall(random, kinds);
		return (IsRun(call.Kind) || IsAsking(call)) && random.Next(4) == 0 ? call with { During = CreateChain(random, kinds) } : call;
	}

	private static ScriptedCall CreateChain(Random random, ScriptedCallKind[] kinds)
	{
		ScriptedCall call = CreateCall(random, kinds) with { Delay = random.Next(4) };
		return random.Next(2) == 0 ? call with { Next = CreateChain(random, kinds) } : call;
	}

	/// <summary>
	/// Whether the call runs code of the host while others go on: a capture that reads, or an entry that merges.
	/// </summary>
	private static bool IsAsking(ScriptedCall call) =>
		call.Kind is ScriptedCallKind.BeginCapture or ScriptedCallKind.CommitCapture or ScriptedCallKind.DropCapture
		|| (call.Kind == ScriptedCallKind.Record && call.MergeKey is not null);

	private static bool IsRun(ScriptedCallKind kind) =>
		kind is (>= ScriptedCallKind.Undo and <= ScriptedCallKind.UndoHereOnly) or ScriptedCallKind.RevertGroup;

	private static ScriptedCall CreateCall(Random random, ScriptedCallKind[] kinds)
	{
		ScriptedCallKind kind = Pick(random, kinds);
		bool isRecord = kind is ScriptedCallKind.Record or ScriptedCallKind.RecordSpanning or ScriptedCallKind.Amend;
		bool isGroup = kind is >= ScriptedCallKind.BeginGroup and <= ScriptedCallKind.RevertGroup;
		bool isCapture = kind is ScriptedCallKind.BeginCapture or ScriptedCallKind.CommitCapture or ScriptedCallKind.DropCapture;
		bool canBeInside = isCapture || kind is ScriptedCallKind.BeginGroup or ScriptedCallKind.WaitForGroup;

		return new ScriptedCall(kind)
		{
			Author = Pick(random, s_authors),
			History = random.Next(5) == 0 ? 1 : 0,
			Places = Pick(random, s_places),
			Slot = isCapture ? Pick(random, "C", "D") : isGroup || (isRecord && random.Next(3) == 0) || (IsRun(kind) && random.Next(8) == 0) ? Pick(random, "G", "H", "K") : null,
			Group = canBeInside && random.Next(3) == 0 ? Pick(random, "G", "H") : null,
			MergeKey = isRecord && random.Next(3) == 0 ? "k" : null,
			Fault = isRecord && random.Next(5) == 0 ? (ScriptedFault)random.Next(1, 7) : ScriptedFault.None,
			IsAlternative = random.Next(2) == 0,
			StepIndex = random.Next(4),
		};
	}

	private static IEnumerable<ScriptedCall> Simplify(ScriptedCall call, bool isByOneAuthor)
	{
		if (call.During is { } during)
		{
			yield return call with { During = null };

			foreach (ScriptedCall simpler in Simplify(during, isByOneAuthor))
				yield return call with { During = simpler };
		}

		if (call.Next is { } next)
		{
			yield return next with { Delay = call.Delay + next.Delay };
			yield return call with { Next = null };

			foreach (ScriptedCall simpler in Simplify(next, isByOneAuthor))
				yield return call with { Next = simpler };
		}

		if (call.Delay > 0)
			yield return call with { Delay = call.Delay - 1 };

		if (call.Fault != ScriptedFault.None)
			yield return call with { Fault = ScriptedFault.None };

		if (call.MergeKey is not null)
			yield return call with { MergeKey = null };

		if (call.Kind == ScriptedCallKind.RecordSpanning)
			yield return call with { Kind = ScriptedCallKind.Record };

		if (call.Slot is not null && call.Kind is ScriptedCallKind.Record or ScriptedCallKind.RecordSpanning)
			yield return call with { Slot = null };

		if (call.Group is not null)
			yield return call with { Group = null };

		if (call.IsAlternative)
			yield return call with { IsAlternative = false };

		if (call.History != 0)
			yield return call with { History = 0 };

		if (call.StepIndex != 0)
			yield return call with { StepIndex = 0 };

		if (isByOneAuthor)
			yield break;

		foreach (UndoPlaces places in s_places.TakeWhile(places => places != call.Places))
			yield return call with { Places = places };

		foreach (string? author in s_authors.TakeWhile(author => author != call.Author))
			yield return call with { Author = author };
	}

	private static T Pick<T>(Random random, params T[] choices) => choices[random.Next(choices.Length)];
}

/// <summary>The calls of a random session with the limits of its histories.</summary>
internal sealed record ScriptedSession(UndoHistoryOptions Options, IReadOnlyList<ScriptedCall> Calls)
{
	/// <summary>Whether one author who names no places makes the calls, so two plain lists show the same.</summary>
	public bool IsByOneAuthor { get; init; }

	/// <summary>Whether the second history keeps no steps.</summary>
	public bool IsOtherOff { get; init; }

	/// <summary>Whether <see cref="FakeRuleHistories"/> can play the session as well.</summary>
	private bool IsKnownToRules => !IsOtherOff && Options.MaxEstimatedBytes is null && Calls.All(FakeRuleHistories.Knows);

	/// <summary>Plays the session, and returns the property that broke, or <see langword="null"/> when all held.</summary>
	public async Task<string?> PlayAsync()
	{
		SessionTestHost world = new(Options, otherOptions: IsOtherOff ? Options with { MaxDepth = 0 } : null);
		string? difference = null;

		FakeHistories? model =
			IsByOneAuthor ? new FakeTwoListHistories(Options.MaxDepth)
			: IsKnownToRules ? new FakeRuleHistories(Options.MaxDepth)
			: null;

		string? broken = await world.PlayAsync(Calls, model is null ? null : CompareAsync).ConfigureAwait(false) ?? difference;

		// The numbers of the entries change while a session shrinks, so the property reads the same without them.
		return broken is null ? null : string.Concat(broken.Where(character => !char.IsAsciiDigit(character)));

		async Task CompareAsync(ScriptedCall call, UndoResult? result) =>
			difference ??= await model.CompareAsync(world, call, result).ConfigureAwait(false);
	}

	public override string ToString() =>
		$"depth {Options.MaxDepth}, budget {Options.MaxEstimatedBytes?.ToString(CultureInfo.InvariantCulture) ?? "none"}{(IsOtherOff ? ", y keeps no steps" : string.Empty)}\n"
		+ string.Join('\n', Calls.Select((call, index) => $"{index + 1, 3}. {call}"));
}
