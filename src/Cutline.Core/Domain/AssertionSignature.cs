using System.Text.RegularExpressions;

namespace Cutline.Core.Domain;

/// <summary>
/// The part of a failure message that identifies the failure and does not vary between copies of the same tree.
/// The rules are those of ADR-0001.
/// </summary>
/// <param name="Assertion">Name of the assertion; <see cref="SupportedAssertion"/> is the only one recognized.</param>
/// <param name="Expected">Expected value as the test framework prints it.</param>
/// <param name="Actual">Actual value as the test framework prints it.</param>
public sealed partial record AssertionSignature(string Assertion, string Expected, string Actual)
{
    public const string SupportedAssertion = "Assert.Equal";

    // Two different long values can look the same once they are shortened.
    private const string ShorteningMark = "\u00b7\u00b7\u00b7";

    /// <summary>Returns null for every message the rules do not cover, so that it is never taken for a match.</summary>
    public static AssertionSignature? Parse(string? message)
    {
        if (message is null)
        {
            return null;
        }

        string normalized = string.Join('\n', message.ReplaceLineEndings("\n").TrimEnd().Split('\n').Select(line => line.TrimEnd()));
        Match match = EqualFailure().Match(normalized);
        return match.Success && !normalized.Contains(ShorteningMark, StringComparison.Ordinal)
            ? new AssertionSignature(SupportedAssertion, match.Groups["expected"].Value, match.Groups["actual"].Value)
            : null;
    }

    public override string ToString() => $"{Assertion}, expected {Expected}, actual {Actual}";

    [GeneratedRegex(@"\AAssert\.Equal\(\) Failure: Values differ\nExpected: (?<expected>[^\n]+)\nActual:   (?<actual>[^\n]+)\z")]
    private static partial Regex EqualFailure();
}
