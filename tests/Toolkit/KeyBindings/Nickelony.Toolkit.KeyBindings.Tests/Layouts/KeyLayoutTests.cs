using Nickelony.Toolkit.KeyBindings.Testing;

namespace Nickelony.Toolkit.KeyBindings.Tests;

/// <summary>
/// Covers the keyboard layout: an immutable map from each place to the key it holds and from each punctuation key
/// to the label of its cap.
/// </summary>
[TestClass]
public sealed class KeyLayoutTests
{
	[TestMethod]
	public void UsQwerty_GivesEveryPlaceItsOwnKeyAndHasNoLabels()
	{
		foreach (KeyCode place in Enum.GetValues<KeyCode>().Where(TestKeyLayouts.IsPlace))
		{
			Assert.AreEqual(place, KeyLayout.UsQwerty.GetKey(place), place.ToString());
			Assert.IsNull(KeyLayout.UsQwerty.GetLabel(place), place.ToString());
		}
	}

	[TestMethod]
	public void GetKey_APlaceTheLayoutDoesNotKnow_IsNull()
	{
		var layout = new KeyLayout(new Dictionary<KeyCode, KeyCode> { [KeyCode.Z] = KeyCode.W }, new Dictionary<KeyCode, string>());

		Assert.AreEqual(KeyCode.W, layout.GetKey(KeyCode.Z));
		Assert.IsNull(layout.GetKey(KeyCode.A));
		Assert.IsNull(layout.GetKey(KeyCode.F5));
	}

	[TestMethod]
	public void GetLabel_ReadsTheLabelOfTheCapOfAKey()
	{
		KeyLayout german = TestKeyLayouts.German;

		Assert.AreEqual("^", german.GetLabel(KeyCode.Backslash));
		Assert.AreEqual("#", german.GetLabel(KeyCode.Slash));
		Assert.IsNull(german.GetLabel(KeyCode.Comma));
	}

	/// <summary>
	/// The key and the label differ: on a German layout the key at the backslash place
	/// is the one the platform calls Slash, and its cap says #.
	/// </summary>
	[TestMethod]
	public void GetKey_AndGetLabel_TellTheKeyFromTheCapOfAPlace()
	{
		KeyLayout german = TestKeyLayouts.German;

		KeyCode? key = german.GetKey(KeyCode.Backslash);

		Assert.AreEqual(KeyCode.Slash, key);
		Assert.AreEqual("#", german.GetLabel(key!.Value));
	}

	[TestMethod]
	public void Constructor_CopiesBothTables()
	{
		var keys = new Dictionary<KeyCode, KeyCode> { [KeyCode.Z] = KeyCode.W };
		var labels = new Dictionary<KeyCode, string> { [KeyCode.Slash] = "#" };

		var layout = new KeyLayout(keys, labels);

		keys[KeyCode.Z] = KeyCode.Y;
		labels[KeyCode.Slash] = "?";

		Assert.AreEqual(KeyCode.W, layout.GetKey(KeyCode.Z));
		Assert.AreEqual("#", layout.GetLabel(KeyCode.Slash));
	}

	[TestMethod]
	public void Constructor_NullTables_Throw()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => new KeyLayout(null!, new Dictionary<KeyCode, string>()));
		Assert.ThrowsExactly<ArgumentNullException>(() => new KeyLayout(new Dictionary<KeyCode, KeyCode>(), null!));
	}

	[TestMethod]
	[DataRow(KeyCode.F5)]
	[DataRow(KeyCode.Enter)]
	[DataRow(KeyCode.Oem8)]
	[DataRow(KeyCode.MouseLeft)]
	public void Constructor_APlaceOutsideThePositionSet_Throws(KeyCode place)
	{
		Assert.ThrowsExactly<ArgumentException>(() =>
			new KeyLayout(new Dictionary<KeyCode, KeyCode> { [place] = KeyCode.A }, new Dictionary<KeyCode, string>())
		);
	}

	[TestMethod]
	public void Constructor_AKeyThatIsNoKey_Throws()
	{
		Assert.ThrowsExactly<ArgumentException>(() =>
			new KeyLayout(new Dictionary<KeyCode, KeyCode> { [KeyCode.A] = (KeyCode)9999 }, new Dictionary<KeyCode, string>())
		);

		Assert.ThrowsExactly<ArgumentException>(() =>
			new KeyLayout(new Dictionary<KeyCode, KeyCode> { [KeyCode.A] = KeyCode.MouseLeft }, new Dictionary<KeyCode, string>())
		);
	}

	/// <summary>
	/// The layout of a source may map a place to a key that is no place itself, as the key a UK layout gives the grave
	/// place does.
	/// </summary>
	[TestMethod]
	public void Constructor_AKeyThatHasNoPosition_IsAcceptedAsTheKeyOfAPlace()
	{
		var layout = new KeyLayout(new Dictionary<KeyCode, KeyCode> { [KeyCode.Grave] = KeyCode.Oem8 }, new Dictionary<KeyCode, string>());
		Assert.AreEqual(KeyCode.Oem8, layout.GetKey(KeyCode.Grave));
	}

	[TestMethod]
	public void Constructor_AnEmptyLabel_Throws()
	{
		Assert.ThrowsExactly<ArgumentException>(() =>
			new KeyLayout(new Dictionary<KeyCode, KeyCode>(), new Dictionary<KeyCode, string> { [KeyCode.Slash] = string.Empty })
		);

		Assert.ThrowsExactly<ArgumentException>(() =>
			new KeyLayout(new Dictionary<KeyCode, KeyCode>(), new Dictionary<KeyCode, string> { [KeyCode.Slash] = "  " })
		);
	}
}
