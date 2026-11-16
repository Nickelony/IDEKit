# Nickelony.CodeKit.Editor.Wpf.Tests

The test suite for `Nickelony.CodeKit.Editor.Wpf`. It covers only the binding behavior of the package, not the
neutral `Nickelony.CodeKit.Editor` behavior. It runs its UI tests on an STA thread: each UI test class carries
`[STATestClass]`, and the classes that render or show real content also carry
`[TestCategory(TestCategories.InteractiveWindow)]`.

See `docs/EditorBindingGuide.md` section 4 for the intentional per-binding pieces, and
`docs/EditorSharingPerBindingGuide.md` section 4 for the files that stay forked.

A `Repository` guard test checks that the suite includes the shared `tests/CodeKit/Shared/Editor.Tests` tree
with one wildcard, so a dropped include fails the guard instead of silently removing coverage.

## Inconclusive coverage

On a headless session, the tests that show WPF content in a window report inconclusive instead of failing;
the policy is in the
[test-support README](https://github.com/Nickelony/Toolkit/blob/main/tests/TestSupport/README.md).
