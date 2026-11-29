using System;
using WsjtxUtils.WsjtxMessages.Messages;

namespace WsjtxUtils.WsjtxMessages.QsoParsing
{
    /// <summary>
    /// WSJT-X decode message QSO parser
    /// </summary>
    public static class WsjtxQsoParser
    {
        /// <summary>
        /// Extracts contact information from a decode in a supported 77-bit mode.
        /// </summary>
        /// <param name="decode">The decoded transmission to parse.</param>
        /// <returns>The contact details that could be extracted from the decode.</returns>
        /// <exception cref="NotImplementedException">The decode mode has no parser.</exception>
        public static WsjtxQso ParseDecode(Decode decode)
        {
            var mode = decode.DecodeModeNotationsToString();
            switch (mode)
            {
                case "FST4":
                case "FT4":
                case "FT8":
                case "MSK144":
                case "Q65":
                    return WsjtxQsoParser77BitModes.Parse(decode);
                // JT4, JT9, and JT65 use 72-bit payloads and have no parser yet.
                case "JT4":
                case "JT9":
                case "JT65":
                default:
                    throw new NotImplementedException($"A QSO parser for {mode} is not implemented");
            }
        }
    }
}
