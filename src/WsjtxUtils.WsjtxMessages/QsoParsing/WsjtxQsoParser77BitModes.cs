using System;
using System.Text.RegularExpressions;
using WsjtxUtils.WsjtxMessages.Messages;
using static WsjtxUtils.WsjtxMessages.QsoParsing.QsoTokenPatterns;

namespace WsjtxUtils.WsjtxMessages.QsoParsing
{
    /// <summary>
    /// Parses decoded transmissions from modes with 77-bit payloads.
    /// </summary>
    internal ref struct WsjtxQsoParser77BitModes
    {
        private readonly ReadOnlySpan<char> _text;
        private readonly ReadOnlySpan<(int Start, int Length)> _parts;
        private int _deCallSignIndex;
        private int _dxCallSignIndex;

        private WsjtxQsoParser77BitModes(ReadOnlySpan<char> text, ReadOnlySpan<(int Start, int Length)> parts)
        {
            _text = text;
            _parts = parts;
            _deCallSignIndex = 1;
            _dxCallSignIndex = 0;
        }

        public static WsjtxQso Parse(Decode decode)
        {
            var message = decode.Message;
            scoped ReadOnlySpan<char> text = message.AsSpan(message.IndexOf(';') + 1);
            Span<char> normalized = stackalloc char[128];
            if (text.IndexOfAny('<', '>') >= 0)
            {
                if (text.Length > normalized.Length)
                    normalized = new char[text.Length];

                var length = 0;
                foreach (var character in text)
                {
                    if (character != '<' && character != '>')
                        normalized[length++] = character;
                }

                text = normalized.Slice(0, length);
            }

            // A retained token needs one character, and consecutive tokens need a separating space.
            var capacity = (text.Length / 2) + 1;
            Span<(int Start, int Length)> parts = capacity <= 64
                ? stackalloc (int Start, int Length)[capacity]
                : new (int Start, int Length)[capacity];
            var remaining = text;
            var count = 0;
            while (!remaining.IsEmpty)
            {
                var separator = remaining.IndexOf(' ');
                var length = separator < 0 ? remaining.Length : separator;
                if (length > 0 && (length != 1 || remaining[0] != '?'))
                    parts[count++] = (text.Length - remaining.Length, length);

                remaining = separator < 0 ? default : remaining.Slice(separator + 1);
            }

            return new WsjtxQsoParser77BitModes(text, parts.Slice(0, count)).ParseExchange(decode);
        }

        private WsjtxQso ParseExchange(Decode decode)
        {
            var result = new WsjtxQso(decode);
            if (_parts.Length < 2)
            {
                result.Report = JoinParts(0);
                return result;
            }

            result.UsedPriori = IsMatch(PrioriRegex, PartAt(_parts.Length - 1));
            var lastIndex = _parts.Length - (result.UsedPriori ? 2 : 1);
            var firstPart = PartAt(0);
            if (firstPart.SequenceEqual("CQ".AsSpan()) || firstPart.SequenceEqual("QRZ".AsSpan()))
                ParseCq(result, lastIndex);
            else if (lastIndex == 1)
                ParseTwoParts(result);
            else if (lastIndex == 2)
                ParseThreeParts(result);
            else if (lastIndex > 2)
                ParseLongExchange(result, lastIndex);

            if (_deCallSignIndex >= 0 && TryMatch(CallsignRegex, PartAt(_deCallSignIndex), out var deCallsign))
                result.DECallsign = deCallsign;
            if (_dxCallSignIndex >= 0 && TryMatch(CallsignRegex, PartAt(_dxCallSignIndex), out var dxCallsign))
                result.DXCallsign = dxCallsign;

            return result;
        }

        private void ParseCq(WsjtxQso result, int lastIndex)
        {
            _dxCallSignIndex = -1;
            result.QsoState = WsjtxQsoState.CallingCq;
            if (lastIndex == 3)
            {
                result.CallingModifier = PartAt(1).ToString();
                _deCallSignIndex++;
            }

            if (_deCallSignIndex < lastIndex &&
                TryMatch(GridSquareLocatorRegex, PartAt(_deCallSignIndex + 1), out var grid))
            {
                result.GridSquare = grid;
            }
        }

        private void ParseTwoParts(WsjtxQso result)
        {
            var addressed = PartAt(_dxCallSignIndex);
            var transmitting = PartAt(_deCallSignIndex);
            if ((IsMatch(CallsignRegex, addressed) || addressed.SequenceEqual("...".AsSpan())) &&
                (IsMatch(CallsignRegex, transmitting) || transmitting.SequenceEqual("...".AsSpan())))
            {
                result.QsoState = WsjtxQsoState.CallingStation;
            }
            else
            {
                _deCallSignIndex = _dxCallSignIndex = -1;
                result.Report = JoinParts(0);
            }
        }

        private void ParseThreeParts(WsjtxQso result)
        {
            var part = PartAt(2);
            if (part.SequenceEqual("RRR".AsSpan()) || part.SequenceEqual("RR73".AsSpan()))
            {
                result.QsoState = WsjtxQsoState.Rogers;
            }
            else if (part.SequenceEqual("73".AsSpan()))
            {
                result.QsoState = WsjtxQsoState.Signoff;
            }
            else if (IsMatch(ReceptionReportRegex, part))
            {
                result.QsoState = part[0] == 'R' ? WsjtxQsoState.RogerReport : WsjtxQsoState.Report;
            }
            else if (TryMatch(GridSquareLocatorRegex, part, out var grid))
            {
                result.GridSquare = grid;
                result.QsoState = WsjtxQsoState.CallingStation;
                return;
            }
            else
            {
                _deCallSignIndex = _dxCallSignIndex = -1;
                result.Report = JoinParts(0);
                return;
            }

            result.Report = JoinParts(2);
        }

        private void ParseLongExchange(WsjtxQso result, int lastIndex)
        {
            var last = PartAt(lastIndex);
            var prefix = PartAt(lastIndex - 1);
            if (TryMatch(GridSquareLocatorRegex, last, out var grid) ||
                (IsMatch(ArrlSectionRegex, last) && IsMatch(FieldDayExchangeRegex, prefix)) ||
                ((IsMatch(USStatesRegex, last) || IsMatch(CanadianProvincesRegex, last)) && IsNumeric(prefix)) ||
                (IsNumeric(last) && IsNumeric(prefix)))
            {
                result.GridSquare = grid;
                result.Report = JoinParts(2);
                result.QsoState = prefix.SequenceEqual("R".AsSpan()) || lastIndex == 4
                    ? WsjtxQsoState.RogerReport
                    : WsjtxQsoState.Report;
            }
            else
            {
                result.Report = JoinParts(0);
            }
        }

        private ReadOnlySpan<char> PartAt(int index)
        {
            var part = _parts[index];
            return _text.Slice(part.Start, part.Length);
        }

        private string JoinParts(int start)
        {
            var parts = _parts.Slice(start);
            if (parts.IsEmpty)
                return string.Empty;

            var length = parts.Length - 1;
            foreach (var part in parts)
                length += part.Length;

            var first = parts[0];
            var last = parts[parts.Length - 1];
            if (last.Start + last.Length - first.Start == length)
                return _text.Slice(first.Start, length).ToString();

            Span<char> joined = length <= 128 ? stackalloc char[length] : new char[length];
            var position = 0;
            foreach (var part in parts)
            {
                if (position > 0)
                    joined[position++] = ' ';

                _text.Slice(part.Start, part.Length).CopyTo(joined.Slice(position));
                position += part.Length;
            }

            return joined.ToString();
        }

        private static bool IsNumeric(ReadOnlySpan<char> text)
        {
            foreach (var character in text)
            {
                if (!char.IsNumber(character))
                    return false;
            }

            return true;
        }

        private static bool IsMatch(Regex regex, ReadOnlySpan<char> text)
        {
#if NET7_0_OR_GREATER
            return regex.IsMatch(text);
#else
            return regex.IsMatch(text.ToString());
#endif
        }

        private static bool TryMatch(Regex regex, ReadOnlySpan<char> text, out string value)
        {
#if NET7_0_OR_GREATER
            var matches = regex.EnumerateMatches(text);
            if (matches.MoveNext())
            {
                var match = matches.Current;
                value = text.Slice(match.Index, match.Length).ToString();
                return true;
            }
#else
            var legacyMatch = regex.Match(text.ToString());
            if (legacyMatch.Success)
            {
                value = legacyMatch.Value;
                return true;
            }
#endif

            value = string.Empty;
            return false;
        }
    }
}
