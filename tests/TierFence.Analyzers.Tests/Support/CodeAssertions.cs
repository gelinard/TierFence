namespace TierFence.Analyzers.Tests.Support;

internal static class CodeAssertions
{
    /// <summary>
    /// Compares code with \n line endings. A Windows checkout gives the expected code in the test
    /// file \r\n, and the code fix output is already normalized to \n.
    /// </summary>
    public static void ShouldBeCode(this string actual, string expected) =>
        actual.ShouldBe(expected.ReplaceLineEndings("\n"));
}
