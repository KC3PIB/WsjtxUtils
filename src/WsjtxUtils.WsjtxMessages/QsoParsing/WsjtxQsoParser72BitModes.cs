using System;
using WsjtxUtils.WsjtxMessages.Messages;
using static WsjtxUtils.WsjtxMessages.QsoParsing.QsoTokenPatterns;

namespace WsjtxUtils.WsjtxMessages.QsoParsing
{
    /// <summary>
    /// Extracts exchanges from the decoded text sent by JT4, JT9, and JT65.
    /// </summary>
    internal static class WsjtxQsoParser72BitModes
    {
        internal static WsjtxQso Parse(Decode decode)
        {
            var text = GetExchangeText(decode.Message.AsSpan(), decode.Mode, out var usedPriori,
                out var lowConfidence);
            var result = new WsjtxQso(decode)
            {
                UsedPriori = usedPriori,
                LowConfidence = decode.LowConfidence || lowConfidence
            };

            var remaining = text;
            var first = ReadToken(ref remaining);
            var second = ReadToken(ref remaining);
            var third = ReadToken(ref remaining);
            var fourth = ReadToken(ref remaining);

            if (!remaining.IsEmpty)
            {
                result.Report = text.ToString();
                return result;
            }

            if (second.IsEmpty && first is "RO" or "RRR" or "73")
            {
                TryApplyExchange(first, result);
            }
            else if (first is "CQ" or "QRZ" or "DE")
            {
                var hasModifier = first is "CQ" && IsCqModifier(second);
                var callsign = hasModifier ? third : second;
                var exchange = hasModifier ? fourth : third;

                if ((hasModifier || fourth.IsEmpty) && IsCallsign(callsign) && TryApplyExchange(exchange, result))
                {
                    result.DECallsign = callsign.ToString();
                    if (hasModifier)
                        result.CallingModifier = second.ToString();
                    if (first is "CQ" or "QRZ")
                        result.QsoState = WsjtxQsoState.CallingCq;
                }
            }
            else if ((fourth.IsEmpty || (fourth is "OOO" && IsGrid(third))) &&
                     IsCallsign(first) && IsCallsign(second) &&
                     TryApplyExchange(fourth.IsEmpty ? third : fourth, result))
            {
                // EME exchanges can append OOO after a grid locator.
                if (!fourth.IsEmpty)
                    result.GridSquare = third.ToString();

                result.DXCallsign = first.ToString();
                result.DECallsign = second.ToString();
            }

            if (result.QsoState == WsjtxQsoState.Unknown)
                result.Report = text.ToString();

            return result;
        }

        private static ReadOnlySpan<char> GetExchangeText(ReadOnlySpan<char> text, string modeMarker,
            out bool usedPriori, out bool lowConfidence)
        {
            // WSJT-X appends JT4/JT65 decoder flags after a 22-column message and a space.
            const int messageWidth = 22;
            usedPriori = false;
            lowConfidence = false;
            if (modeMarker != "@" && text.Length > messageWidth && text[messageWidth] == ' ')
            {
                var flags = text.Slice(messageWidth + 1).Trim();
                if (IsDecoderFlags(flags))
                {
                    usedPriori = flags[0] == 'a';
                    text = text.Slice(0, messageWidth);
                    lowConfidence = text[messageWidth - 1] == '?';
                    if (lowConfidence)
                        text = text.Slice(0, messageWidth - 1);
                }
            }

            return text.Trim();
        }

        private static bool IsDecoderFlags(ReadOnlySpan<char> flags)
        {
            if (flags.Length is < 1 or > 3 || flags[0] is not ('f' or 'd' or 'a'))
                return false;

            foreach (var flag in flags.Slice(1))
            {
                if (!IsDigit(flag) && flag is not ('*' or ' '))
                    return false;
            }

            return true;
        }

        private static ReadOnlySpan<char> ReadToken(ref ReadOnlySpan<char> remaining)
        {
            var length = remaining.IndexOf(' ');
            if (length < 0)
                length = remaining.Length;

            var token = remaining.Slice(0, length);
            remaining = remaining.Slice(length).TrimStart();
            return token;
        }

        private static bool TryApplyExchange(ReadOnlySpan<char> exchange, WsjtxQso result)
        {
            if (exchange.IsEmpty)
            {
                result.QsoState = WsjtxQsoState.CallingStation;
                return true;
            }

            // The 72-bit packer encodes RR73 as a locator.
            if (IsGrid(exchange))
            {
                result.GridSquare = exchange.ToString();
                result.QsoState = WsjtxQsoState.CallingStation;
                return true;
            }

            switch (exchange)
            {
                case "OOO":
                    result.QsoState = WsjtxQsoState.Report;
                    break;
                case "RO":
                    result.QsoState = WsjtxQsoState.RogerReport;
                    break;
                case "RRR":
                    result.QsoState = WsjtxQsoState.Rogers;
                    break;
                case "73":
                    result.QsoState = WsjtxQsoState.Signoff;
                    break;
                default:
                    if (!IsSignalReport(exchange))
                        return false;

                    result.QsoState = exchange[0] == 'R' ? WsjtxQsoState.RogerReport : WsjtxQsoState.Report;
                    break;
            }

            result.Report = exchange.ToString();
            return true;
        }

        private static bool IsSignalReport(ReadOnlySpan<char> text)
        {
            if (text[0] == 'R')
                text = text.Slice(1);

            var negative = !text.IsEmpty && text[0] == '-';
            if (!text.IsEmpty && text[0] is '-' or '+')
                text = text.Slice(1);

            if (text.Length is < 1 or > 2 || !IsDigit(text[0]))
                return false;

            var value = text[0] - '0';
            if (text.Length == 2)
            {
                if (!IsDigit(text[1]))
                    return false;

                value = value * 10 + text[1] - '0';
            }

            // The shared 72-bit packer accepts extended reports from -50 through +49.
            return value <= (negative ? 50 : 49);
        }

        private static bool IsCallsign(ReadOnlySpan<char> text)
        {
            if (text.IsEmpty || IsGrid(text))
                return false;

            if (IsMatch(CallsignRegex, text))
                return true;

            // Type 2 compound calls can carry a four-character prefix.
            var slash = text.IndexOf('/');
            if (slash is < 1 or > 4)
                return false;

            var baseCall = text.Slice(slash + 1);
            if (baseCall.IndexOf('/') >= 0 || IsGrid(baseCall) || !IsMatch(CallsignRegex, baseCall))
                return false;

            foreach (var character in text.Slice(0, slash))
            {
                if (!IsDigit(character) && character is not (>= 'A' and <= 'Z'))
                    return false;
            }

            return true;
        }

        private static bool IsGrid(ReadOnlySpan<char> text) =>
            text.Length == 4 && text[0] is >= 'A' and <= 'R' && text[1] is >= 'A' and <= 'R' &&
            IsDigit(text[2]) && IsDigit(text[3]);

        private static bool IsCqModifier(ReadOnlySpan<char> text) =>
            (text.Length == 2 && text[0] is >= 'A' and <= 'Z' && text[1] is >= 'A' and <= 'Z') ||
            (text.Length == 3 && IsDigit(text[0]) && IsDigit(text[1]) && IsDigit(text[2]));

        private static bool IsDigit(char character) => character is >= '0' and <= '9';
    }
}
