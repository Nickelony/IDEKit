using System.Buffers.Binary;
using System.ComponentModel;
using System.Runtime.Versioning;
using ResourceName = Nickelony.Toolkit.NativeIcons.Tests.Win32ResourceTestHelpers.ResourceName;

namespace Nickelony.Toolkit.NativeIcons.Tests;

/// <summary>
/// Compares the managed writer with the resource update of Windows, the oracle, on copies of system executables: the same
/// icon written by each leaves the same resources byte for byte, and both files load as images.
/// </summary>
/// <remarks>
/// The oracle plans its edit from the rules that the writer documents and the resources that Windows reads, not from the
/// output of the writer: the first group takes the new images under its first language, the images that only that group
/// used are deleted, and the new images take the lowest free ids from 1.
/// </remarks>
[TestClass]
[OSCondition(OperatingSystems.Windows)]
[TestCategory(TestCategories.Integration)]
[SupportedOSPlatform("windows")]
public sealed class ExecutableIconWriterParityTests
{
	private const string IconType = "#3";
	private const string GroupType = "#14";
	private const int GroupHeaderLength = 6;
	private const int GroupEntryLength = 14;
	private const int NotSupportedError = 50;

	private static readonly byte[] s_pngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

	public required TestContext TestContext { get; set; }

	// The executables of the .NET host and of Git carry icons and no MUI part; the system ones are tried as well.
	private static string[] Executables() =>
		[
			Path.Combine(Path.GetDirectoryName(Environment.ProcessPath)!, "testhost.exe"),
			Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "dotnet", "dotnet.exe"),
			Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Git", "git-bash.exe"),
			Path.Combine(Environment.SystemDirectory, "notepad.exe"),
			Path.Combine(Environment.SystemDirectory, "charmap.exe"),
			Path.Combine(Environment.SystemDirectory, "cmd.exe"),
			Path.Combine(Environment.SystemDirectory, "winver.exe"),
			Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "regedit.exe"),
		];

	// Bitmaps below 256 pixels and a PNG at 256, as ApplicationIconWriter prepares an executable icon.
	private static IconImageSet Icon() =>
		new(
			[
				IconImage.FromBitmap(IcnsTestHelpers.Pattern(16, 3)),
				IconImage.FromBitmap(IcnsTestHelpers.Pattern(32, 3)),
				IconImage.FromBitmap(IcnsTestHelpers.Pattern(48, 3)),
				IconImage.FromPng(IcnsTestHelpers.Pattern(256, 3)),
			]
		);

	[TestMethod]
	public async Task Replace_OfASystemExecutable_LeavesTheResourcesThatTheUpdateOfWindowsLeaves()
	{
		IconImageSet icon = Icon();
		List<string> compared = [];
		List<string> skipped = [];

		using var folder = new TemporaryFolder("icons-parity-");

		foreach (string source in Executables())
		{
			string name = Path.GetFileName(source);

			if (!File.Exists(source))
			{
				skipped.Add($"{name} does not exist.");
				continue;
			}

			string managed = folder.GetFilePath("managed-" + name);
			string oracle = folder.GetFilePath("oracle-" + name);

			File.Copy(source, managed);
			File.Copy(source, oracle);

			List<KeyValuePair<ResourceName, byte[]>> original = Win32ResourceTestHelpers.ReadAll(oracle);

			if (!original.Any(resource => resource.Key.Type == GroupType))
			{
				skipped.Add($"{name} has no group icon.");
				continue;
			}

			try
			{
				await ExecutableIconWriter.ReplaceAsync(managed, icon, new ExecutableIconWriteOptions { RemoveSignature = true }, TestContext.CancellationToken);
			}
			catch (NotSupportedException exception)
			{
				skipped.Add($"{name}: {exception.Message}");
				continue;
			}

			(List<ResourceName> deletions, List<KeyValuePair<ResourceName, byte[]>> writes) = PlanTheSameEdit(original, icon);

			try
			{
				Win32ResourceTestHelpers.Update(oracle, deletions, writes);
			}
			catch (Win32Exception exception) when (exception.NativeErrorCode == NotSupportedError)
			{
				// The update of Windows refuses a file whose resources have a language-neutral part and an MUI part.
				skipped.Add($"{name}: the update of Windows refuses it.");
				continue;
			}

			SortedDictionary<ResourceName, byte[]> fromManaged = new(Win32ResourceTestHelpers.ReadAll(managed).ToDictionary());
			SortedDictionary<ResourceName, byte[]> fromWindows = new(Win32ResourceTestHelpers.ReadAll(oracle).ToDictionary());

			Assert.AreSequenceEqual(fromWindows.Keys.ToArray(), fromManaged.Keys.ToArray(), $"{name} holds other resources than the update of Windows leaves.");

			foreach ((ResourceName resource, byte[] bytes) in fromWindows)
				Assert.AreSequenceEqual(bytes, fromManaged[resource], $"{name}: {resource} differs from the update of Windows.");

			// The 256 pixel image keeps its PNG bytes, as the icon set holds them.
			byte[] large = writes.Single(write => write.Key.Type == IconType && write.Value.AsSpan().StartsWith(s_pngSignature)).Value;

			Assert.AreSequenceEqual(large, fromManaged[writes.Single(write => write.Value == large).Key]);

			compared.Add(name);
		}

		TestContext.WriteLine($"Compared: {string.Join(", ", compared)}. Skipped: {string.Join(" ", skipped)}");

		if (compared.Count == 0)
			Assert.Inconclusive($"No system executable could be compared. {string.Join(" ", skipped)}");
	}

	private static (List<ResourceName> Deletions, List<KeyValuePair<ResourceName, byte[]>> Writes) PlanTheSameEdit(
		List<KeyValuePair<ResourceName, byte[]>> original,
		IconImageSet icon
	)
	{
		List<KeyValuePair<ResourceName, byte[]>> groups = [.. original.Where(resource => resource.Key.Type == GroupType)];

		// The directory lists named groups first and numbered ones by number, and Windows enumerates in that order.
		string groupName = groups[0].Key.Name;
		ushort language = groups[0].Key.Language;

		HashSet<int> replaced = [.. groups.Where(group => group.Key.Name == groupName).SelectMany(group => ReferencedIds(group.Value))];
		HashSet<int> kept = [.. groups.Where(group => group.Key.Name != groupName).SelectMany(group => ReferencedIds(group.Value))];

		replaced.ExceptWith(kept);

		List<ResourceName> deletions =
		[
			.. original.Where(resource => resource.Key.Type == IconType && replaced.Contains(IdOf(resource.Key.Name))).Select(resource => resource.Key),
			.. groups.Where(group => group.Key.Name == groupName && group.Key.Language != language).Select(group => group.Key),
		];

		HashSet<int> used = [.. original.Where(resource => resource.Key.Type == IconType && !replaced.Contains(IdOf(resource.Key.Name))).Select(resource => IdOf(resource.Key.Name))];

		List<KeyValuePair<ResourceName, byte[]>> writes = [];
		byte[] group = new byte[GroupHeaderLength + (icon.Count * GroupEntryLength)];

		BinaryPrimitives.WriteUInt16LittleEndian(group.AsSpan(2), 1);
		BinaryPrimitives.WriteUInt16LittleEndian(group.AsSpan(4), (ushort)icon.Count);

		int id = 0;

		for (int i = 0; i < icon.Count; i++)
		{
			IconImage image = icon[i];

			do
				id++;
			while (used.Contains(id));

			writes.Add(new(new ResourceName(IconType, $"#{id}", language), image.Data.ToArray()));

			Span<byte> entry = group.AsSpan(GroupHeaderLength + (i * GroupEntryLength), GroupEntryLength);

			entry[0] = (byte)(image.Width == 256 ? 0 : image.Width);
			entry[1] = (byte)(image.Height == 256 ? 0 : image.Height);

			BinaryPrimitives.WriteUInt16LittleEndian(entry[4..], 1);
			BinaryPrimitives.WriteUInt16LittleEndian(entry[6..], (ushort)image.BitsPerPixel);
			BinaryPrimitives.WriteUInt32LittleEndian(entry[8..], (uint)image.Data.Length);
			BinaryPrimitives.WriteUInt16LittleEndian(entry[12..], (ushort)id);
		}

		writes.Add(new(new ResourceName(GroupType, groupName, language), group));

		return (deletions, writes);
	}

	private static IEnumerable<int> ReferencedIds(byte[] group)
	{
		int count = group.Length < GroupHeaderLength ? 0 : Math.Min(BinaryPrimitives.ReadUInt16LittleEndian(group.AsSpan(4)), (group.Length - GroupHeaderLength) / GroupEntryLength);

		for (int i = 0; i < count; i++)
			yield return BinaryPrimitives.ReadUInt16LittleEndian(group.AsSpan(GroupHeaderLength + (i * GroupEntryLength) + 12));
	}

	private static int IdOf(string name) => name.StartsWith('#') ? int.Parse(name.AsSpan(1)) : -1;
}
