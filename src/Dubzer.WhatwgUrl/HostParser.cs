using System;
using System.Buffers;
using System.Text;
using Dubzer.WhatwgUrl.Uts46;

namespace Dubzer.WhatwgUrl;

internal static class HostParser
{
    internal readonly struct HostParseResult
    {
        private readonly string? _value;
        private readonly bool _isInputBacked;

        private HostParseResult(string? value, bool isInputBacked)
        {
            _value = value;
            _isInputBacked = isInputBacked;
        }

        internal static HostParseResult Input => new(null, true);

        internal static HostParseResult Materialized(string value) => new(value, false);

        internal UrlComponent ToComponent(int start, int length)
        {
            if (_isInputBacked)
                return new UrlComponent(start, length);

            return new UrlComponent(_value!);
        }

        internal UrlComponent ToComponent(string input)
        {
            if (_isInputBacked)
                return new UrlComponent(input);

            return new UrlComponent(_value!);
        }

        internal string ToString(string input)
        {
            if (_isInputBacked)
                return input;

            return _value!;
        }
    }

    // https://url.spec.whatwg.org/#forbidden-host-code-point
    private static readonly SearchValues<char> ForbiddenHostCodePoints = SearchValues.Create([
        '\u0000', '\u0009', '\u000A', '\u000D', '\u0020', '#', '/', ':', '<', '>', '?', '@', '[', '\\', ']', '^', '|'
    ]);

    // https://url.spec.whatwg.org/#forbidden-domain-code-point
    private static readonly SearchValues<char> ForbiddenDomainCodePoints = SearchValues.Create([
        '\x00', '\x01', '\x02', '\x03', '\x04', '\x05', '\x06', '\x07', '\x08', '\x09', '\x0A', '\x0B', '\x0C', '\x0D', '\x0E', '\x0F',
        '\x10', '\x11', '\x12', '\x13', '\x14', '\x15', '\x16', '\x17', '\x18', '\x19', '\x1A', '\x1B', '\x1C', '\x1D', '\x1E', '\x1F',
        '\x20', '#', '/', ':', '<', '>', '?', '@', '[', '\\', ']', '^', '|', '%', '\x7F'
    ]);

    // https://url.spec.whatwg.org/#ends-in-a-number-checker
    private static bool EndsInANumber(ReadOnlySpan<char> input)
    {
        if (input.Length == 0)
            return false;

        char lastChar;
        var end = input.Length;
        // 3. If the last item in parts is the empty string, then remove the last item from parts.
        if (input[^1] == '.')
        {
            // input is ".", so last is the empty string and neither step 5 nor 6 returns true
            if (input.Length <= 1)
                return false;

            lastChar = input[^2];
            end--;
        }
        else
        {
            lastChar = input[^1];
            end = input.Length;
        }

        if (!char.IsAsciiHexDigit(lastChar) && lastChar is not ('x' or 'X'))
            return false;

        // 2. Let parts be the result of strictly splitting input on U+002E (.).
        var lastPartOffset = input[..end].LastIndexOf('.');

        var lastPart = input[(lastPartOffset + 1)..end];

        if (!lastPart.ContainsAnyExceptInRange('0', '9'))
            return true;

        return Ipv4Parser.ParseNumber(lastPart) != -1;
    }

    // https://url.spec.whatwg.org/#concept-opaque-host-parser
    private static Result<string> ParseOpaqueHost(ReadOnlySpan<char> input)
    {
        if (input.ContainsAny(ForbiddenHostCodePoints))
            return Result<string>.Failure(UrlErrorCode.HostInvalidCodePoint);

        // TODO: If input contains a code point that is not a URL code point and not U+0025 (%), invalid-URL-unit validation error.

        var sb = new StringBuilder(input.Length);
        PercentEncoding.PercentEncode(input.ToString(), PercentEncoding.InC0ControlPercentEncodeSet, sb);

        return Result<string>.Success(sb.ToString());
    }

    // https://url.spec.whatwg.org/#host-parsing
    public static Result<HostParseResult> Parse(ReadOnlySpan<char> inputSpan, bool isOpaque)
    {
        // 1. If input starts with U+005B ([), then:
        if (inputSpan.Length > 0 && inputSpan[0] == '[')
        {
            if (inputSpan[^1] != ']')
                return Result<HostParseResult>.Failure(UrlErrorCode.Ipv6Unclosed);

            // Return IPv6 as a string here, unlike the spec,
            // which states to serialize a number to a string
            // only when serializing the host.
            return MaterializedHost(Ipv6Parser.Parse(inputSpan[1..^1].ToString()));
        }

        if (isOpaque)
            return MaterializedHost(ParseOpaqueHost(inputSpan));

        // An ASCII domain is only lowercased, regardless of the result of Unicode ToASCII,
        // so the fast path is valid as long as there's nothing to percent-decode.
        var asciiFastPath = Ascii.IsValid(inputSpan) && !inputSpan.Contains('%');

        string? asciiDomainString = null;
        scoped ReadOnlySpan<char> asciiDomainSpan;
        var noProcessing = asciiFastPath && !inputSpan.ContainsAnyInRange('A', 'Z');
        if (noProcessing)
        {
            asciiDomainSpan = inputSpan;
        }
        else if (asciiFastPath)
        {
            var input = inputSpan.ToString();
            asciiDomainString = string.Create(input.Length, input, static (dest, src) =>
            {
                // this is safe because we've already checked that the string is ASCII
                Ascii.ToLower(src.AsSpan(), dest, out _);
            });
            asciiDomainSpan = asciiDomainString.AsSpan();
        }
        else
        {
            // 5. Let domain be the result of running UTF-8 decode without BOM on the percent-decoding of input.
            var domain = PercentEncoding.PercentDecode(inputSpan.ToString());

            // 6. Let asciiDomain be the result of running domain parser with domain and false.
            // Domain parser step 5: if domain is an ASCII string, the result is domain lowercased,
            // even if Unicode ToASCII would fail (e.g. on an invalid Punycode label)
            var asciiDomain = Ascii.IsValid(domain)
                ? domain.ToLowerInvariant()
                : Idna.ToAscii(domain);
            if (string.IsNullOrEmpty(asciiDomain))
                return Result<HostParseResult>.Failure(UrlErrorCode.DomainToAscii);

            asciiDomainString = asciiDomain;
            asciiDomainSpan = asciiDomain.AsSpan();
        }

        // Domain parser step 8: if result contains a forbidden domain code point, then return failure.
        if (asciiDomainSpan.ContainsAny(ForbiddenDomainCodePoints))
            return Result<HostParseResult>.Failure(UrlErrorCode.DomainInvalidCodePoint);

        // 8. If asciiDomain ends in a number, return the result of IPv4 parsing asciiDomain.
        // Return IPv4 as a string here, unlike the spec,
        // which states to serialize a number to a string
        // only when serializing the host.
        if (EndsInANumber(asciiDomainSpan))
        {
            if (asciiDomainString == null)
                asciiDomainString = inputSpan.ToString();

            return MaterializedHost(Ipv4Parser.Parse(asciiDomainString));
        }

        if (noProcessing)
            return Result<HostParseResult>.Success(HostParseResult.Input);

        return Result<HostParseResult>.Success(HostParseResult.Materialized(asciiDomainString!));

        static Result<HostParseResult> MaterializedHost(Result<string> result)
        {
            if (!result)
                return Result<HostParseResult>.Failure(result.Error.GetValueOrDefault());

            return Result<HostParseResult>.Success(HostParseResult.Materialized(result.Value!));
        }
    }
}
