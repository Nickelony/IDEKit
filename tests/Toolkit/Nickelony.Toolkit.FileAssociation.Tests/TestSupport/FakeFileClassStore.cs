namespace Nickelony.Toolkit.FileAssociation.Tests;

/// <summary>A registry held in memory, with the merged read view and the user-only writes of the real one.</summary>
internal sealed class FakeFileClassStore : IFileClassStore
{
	private readonly Dictionary<string, Dictionary<string, string>> _keys = new(StringComparer.OrdinalIgnoreCase);
	private readonly Dictionary<string, string> _choices = new(StringComparer.OrdinalIgnoreCase);

	/// <summary>How many times the shell was told about a change.</summary>
	internal int NotifyCount { get; private set; }

	/// <summary>When set, every write throws this exception.</summary>
	internal Exception? WriteFailure { get; set; }

	/// <summary>When set, every read throws this exception.</summary>
	internal Exception? ReadFailure { get; set; }

	internal int KeyCount => _keys.Count;

	public string? GetValue(string path, string name)
	{
		if (ReadFailure is { } failure)
			throw failure;

		return _keys.TryGetValue(path, out Dictionary<string, string>? values) && values.TryGetValue(name, out string? value) ? value : null;
	}

	public void SetValue(string path, string name, string value)
	{
		if (WriteFailure is { } failure)
			throw failure;

		if (!_keys.TryGetValue(path, out Dictionary<string, string>? values))
			_keys[path] = values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

		values[name] = value;
	}

	public bool DeleteValue(string path, string name)
	{
		if (!_keys.TryGetValue(path, out Dictionary<string, string>? values) || !values.Remove(name))
			return false;

		bool hasSubKey = _keys.Keys.Any(key => key.StartsWith(path + "\\", StringComparison.OrdinalIgnoreCase));

		if (values.Count == 0 && !hasSubKey)
			_ = _keys.Remove(path);

		return true;
	}

	public bool DeleteTree(string path)
	{
		string[] doomed =
		[
			.. _keys.Keys.Where(key =>
				key.Equals(path, StringComparison.OrdinalIgnoreCase) || key.StartsWith(path + "\\", StringComparison.OrdinalIgnoreCase)
			),
		];

		foreach (string key in doomed)
			_ = _keys.Remove(key);

		return doomed.Length > 0;
	}

	public string? GetUserChoice(string extension)
	{
		if (ReadFailure is { } failure)
			throw failure;

		return _choices.GetValueOrDefault(extension);
	}

	public bool DeleteUserChoice(string extension) => _choices.Remove(extension);

	public void NotifyAssociationChanged() => NotifyCount++;

	/// <summary>Sets the choice that the shell stored for an extension.</summary>
	internal void ChooseProgram(string extension, string identifier) => _choices[extension] = identifier;
}
