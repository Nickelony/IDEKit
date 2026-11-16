namespace Nickelony.Testing;

/// <summary>
/// Regular-expression searches over text with LF and CRLF line breaks, each with the text that wrapping
/// every match in brackets leaves. The pattern builder that the find bar of an editor and the search of a folder share,
/// and each of the two, pass this table, so one query cannot find different text in the two.
/// </summary>
internal static class TestLineAnchors
{
	/// <summary>
	/// Each case is a text, a regular expression and the text with every match wrapped in <c>[</c> and <c>]</c>.
	/// </summary>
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
		// A \n matches a whole CRLF as it matches a lone LF, so a replacement never leaves a lone CR or LF behind.
		("a\r\nb\r\n", @"\n", "a[\r\n]b[\r\n]"),
		("a\r\nb\n", @"\n", "a[\r\n]b[\n]"),
		("a\r\nb", @"a\n", "[a\r\n]b"),
		("a\r\nb", @"\nb", "a[\r\nb]"),
		("a\r\n\r\nb", @"\n\n", "a[\r\n\r\n]b"),
		("a\r\nb\r\n", @"\r\n", "a[\r\n]b[\r\n]"),
		("a\r\nb\r\n", @"\r?\n", "a[\r\n]b[\r\n]"),
		// . and a class can match the CR of a line break, but a match never ends between the CR and the LF, nor starts there.
		("ab\r\ncd\r\n", ".+", "[ab]\r\n[cd]\r\n"),
		("ab\r\ncd\r\n", @"\s+", "ab[\r\n]cd[\r\n]"),
		("ab\r\ncd\r\n", @"[^c]+", "[ab\r\n]c[d\r\n]"),
		("ab\r\ncd\r\n", "b.", "ab\r\ncd\r\n"),
		("a\r\nb\r\n", @"a\r", "a\r\nb\r\n"),
	];
}
