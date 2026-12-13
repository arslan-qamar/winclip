using System.Text.RegularExpressions;

namespace WinClip.Core;

public enum SensitiveKind
{
    PrivateKey,
    AwsAccessKey,
    CreditCardNumber,
    UsSocialSecurityNumber,
}

/// <summary>Result of <see cref="SensitiveDataFilter.Evaluate"/>.</summary>
public sealed record SensitivityResult(bool IsSensitive, IReadOnlyList<SensitiveKind> Kinds)
{
    public static readonly SensitivityResult Clean = new(false, []);
}

/// <summary>
/// Best-effort detection of common secret shapes in copied text.
///
/// This is a safety net, not a security guarantee: it cannot recognise
/// arbitrary passwords, tokens, or obfuscated secrets, and it can produce
/// false positives (e.g. a test card number). Detected content is simply not
/// added to history; the clipboard itself is never modified.
/// </summary>
public static partial class SensitiveDataFilter
{
    public static SensitivityResult Evaluate(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return SensitivityResult.Clean;
        }

        List<SensitiveKind>? kinds = null;

        if (text.Contains("-----BEGIN", StringComparison.Ordinal)
            && text.Contains("PRIVATE KEY-----", StringComparison.Ordinal))
        {
            (kinds ??= []).Add(SensitiveKind.PrivateKey);
        }

        if (AwsAccessKeyRegex().IsMatch(text))
        {
            (kinds ??= []).Add(SensitiveKind.AwsAccessKey);
        }

        if (HasPlausibleCreditCardNumber(text))
        {
            (kinds ??= []).Add(SensitiveKind.CreditCardNumber);
        }

        if (UsSocialSecurityNumberRegex().IsMatch(text))
        {
            (kinds ??= []).Add(SensitiveKind.UsSocialSecurityNumber);
        }

        return kinds is null
            ? SensitivityResult.Clean
            : new SensitivityResult(true, kinds);
    }

    private static bool HasPlausibleCreditCardNumber(string text)
    {
        foreach (Match match in CreditCardCandidateRegex().Matches(text))
        {
            var digits = match.Value.Where(char.IsDigit).ToArray();
            if (digits.Length is >= 13 and <= 19 && PassesLuhnCheck(digits))
            {
                return true;
            }
        }

        return false;
    }

    private static bool PassesLuhnCheck(char[] digits)
    {
        var sum = 0;
        var doubleDigit = false;
        for (var i = digits.Length - 1; i >= 0; i--)
        {
            var digit = digits[i] - '0';
            if (doubleDigit)
            {
                digit *= 2;
                if (digit > 9)
                {
                    digit -= 9;
                }
            }

            sum += digit;
            doubleDigit = !doubleDigit;
        }

        return sum % 10 == 0;
    }

    [GeneratedRegex(@"\bAKIA[0-9A-Z]{16}\b", RegexOptions.Compiled)]
    private static partial Regex AwsAccessKeyRegex();

    [GeneratedRegex(@"\b\d{3}-\d{2}-\d{4}\b", RegexOptions.Compiled)]
    private static partial Regex UsSocialSecurityNumberRegex();

    [GeneratedRegex(@"\b\d(?:[ -]?\d){12,18}\b", RegexOptions.Compiled)]
    private static partial Regex CreditCardCandidateRegex();
}
