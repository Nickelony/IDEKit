namespace Nickelony.Testing;

/// <summary>
/// Regular-expression searches over text with LF and CRLF line breaks, each with the text that wrapping every match in brackets leaves. The find bar
/// of an editor and the search of a folder build their regular expressions apart, and both pass this table, so one query cannot find different text
/// in the two.
/// </summary>
internal static class TestLineAnchors
{
	/// <summary>Each case is a text, a regular expression and the text with every match wrapped in <c>[</c> and <c>]</c>.</summary>
	internal static IReadOnlyList<(string Text, string Pattern, string Bracketed)> All { get; } =
	[
		("foo\nfoo\nfoo\n", "^foo", "[foo]\n[foo]\n[foo]\n"),
		("foo\r\nfoo\r\nfoo\r\n", "^foo", "[foo]\r\n[foo]\r\n[foo]\r\n"),
		("foo\nfoo\nfoo\n", "foo$", "[foo]\n[foo]\n[foo]\n"),
		("foo\r\nfoo\r\nfoo\r\n", "foo$", "[foo]\r\n[foo]\r\n[foo]\r\n"),
		("foo\r\nfoo", "foo$", "[foo]\r\n[foo]"),
		("foo\r\nfoo bar\r\n", "foo$", "[foo]\r\nfoo bar\r\n"),
		("a;\r\nb;\r\nc\r\n", @"\w+;$", "[a;]\r\n[b;]\r\nc\r\n"),
		("a  \r\nb\t\r\nc\r\n", @"[ \t]+$", "a[  ]\r\nb[\t]\r\nc\r\n"),
		("a  \nb\t\nc\n", @"[ \t]+$", "a[  ]\nb[\t]\nc\n"),
		// \s matches a line break, so a run of white space ends at the last line break of the text, and never inside a CRLF.
		("a  \r\nb\r\n", @"\s+$", "a[  ]\r\nb[\r\n]"),
		("a  \nb\n", @"\s+$", "a[  ]\nb[\n]"),
		// The line break itself is not a match of .*, and a $ that is escaped, in a class or in a comment stays a plain character.
		("foo bar\r\nfoo\r\n", "foo.*$", "[foo bar]\r\n[foo]\r\n"),
		("cost $5\r\n", @"\$5", "cost [$5]\r\n"),
		("cost $5\r\n", "[$]5", "cost [$5]\r\n"),
		("cost $5\r\n", "5$", "cost $[5]\r\n"),
		("cost $5\r\n", "(?#$)5$", "cost $[5]\r\n"),
		("a$b\r\n", @"[^$\s]$", "a$[b]\r\n"),
	];
}
