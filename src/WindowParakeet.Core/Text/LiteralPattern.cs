using System.Text.RegularExpressions;

namespace WindowParakeet.Core.Text;

/// <summary>
/// Matches a literal only when no word character touches it, so C++ and .NET work but C++17 does not.
/// The class is spelled out because .NET's \w leaves out joiners that the Mac app treats as part of a word.
/// </summary>
internal static class LiteralPattern
{
    private const string WordChar = @"[\p{L}\p{M}\p{Nd}\p{Pc}‌‍]";
    public const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    public static Regex WholeToken(string literal) =>
        new($"(?<!{WordChar}){Regex.Escape(literal)}(?!{WordChar})", Options);

    /// <summary>Escapes a phrase while letting any run of whitespace stand for a space.</summary>
    public static string Phrase(string phrase) =>
        string.Join(@"\s+", phrase.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(Regex.Escape));
}
