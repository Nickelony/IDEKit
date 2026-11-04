using System.IO;
using System.Text.Json;
using Nickelony.Toolkit.KeyBindings;

namespace Nickelony.Samples;

/// <summary>Keeps the key-binding overrides of the sample in a JSON file next to the documents.</summary>
/// <remarks>
/// A file that cannot be read as a key-binding document is rejected: the store reports no overrides, refuses every save, and leaves the file as
/// the user wrote it, so a hand edit survives until the user fixes or removes it.
/// </remarks>
internal sealed class JsonKeyBindingOverrideStore : IKeyBindingOverrideStore
{
	private static readonly JsonSerializerOptions s_writeOptions = new() { WriteIndented = true };

	private readonly string _path;

	/// <param name="path">The local path of the overrides file. A missing file means no overrides.</param>
	internal JsonKeyBindingOverrideStore(string path)
	{
		_path = path;
	}

	/// <summary>Why the file was rejected, or <see langword="null"/> while the store uses it.</summary>
	internal string? RejectionReason { get; private set; }

	/// <summary>Rejects the file after the key-binding service refused its overrides, so the file stays as it is.</summary>
	/// <param name="reason">Why the service refused the overrides.</param>
	internal void Reject(string reason) => RejectionReason = reason;

	public KeyBindingOverrides Load()
	{
		if (RejectionReason is not null || !File.Exists(_path))
			return new KeyBindingOverrides();

		try
		{
			if (JsonSerializer.Deserialize<KeyBindingOverrides>(File.ReadAllText(_path)) is { } overrides)
				return overrides;

			RejectionReason = "The file does not hold a key-binding document.";
		}
		catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
		{
			RejectionReason = exception.Message;
		}

		return new KeyBindingOverrides();
	}

	public bool Save(KeyBindingOverrides snapshot)
	{
		if (RejectionReason is not null)
			return false;

		try
		{
			File.WriteAllText(_path, JsonSerializer.Serialize(snapshot, s_writeOptions));
			return true;
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			return false;
		}
	}
}
