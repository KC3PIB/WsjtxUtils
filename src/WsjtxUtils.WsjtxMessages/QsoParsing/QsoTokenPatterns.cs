using System;
using System.Text.RegularExpressions;

namespace WsjtxUtils.WsjtxMessages.QsoParsing
{
    /// <summary>
    /// Regular expressions for tokens in decoded QSO messages.
    /// </summary>
    internal static class QsoTokenPatterns
    {
        /// <summary>
        /// Regular expression to match ARRL sections
        /// </summary>
        internal static readonly Regex ArrlSectionRegex = new Regex(@"^(A[BKLRZ]|BC|C[OT]|D[EX]|EB|E[MNPW][AY]|GA|GTA|I[ADLN]|K[SY]|LA[X]?|M[ABDEINOST][CR]?|N[C-FHL-NTV][IJLYX]?|O[HKNR][ENSG]?|PAC|P[ER]|QC|RI|S[CDFJKNTV][GJLVX]?|TN|UT|V[AIT]|W[CIMNPTVWY][AFYX]?)$", RegexOptions.Compiled);

        /// <summary>
        /// Regular expression to match field day exchange
        /// </summary>
        internal static readonly Regex FieldDayExchangeRegex = new Regex(@"^([\d]+[A-F])$", RegexOptions.Compiled);

        /// <summary>
        /// Regular expression to match signal reports
        /// </summary>
        internal static readonly Regex ReceptionReportRegex = new Regex(@"^([R]?[+-]+[\d]+|0)$", RegexOptions.Compiled);

        /// <summary>
        /// Regular expression to match 4 or 6 character grid squares
        /// </summary>
        internal static readonly Regex GridSquareLocatorRegex = new Regex(@"^([A-R]{2}[\d]{2}([A-Z]{2})?)$", RegexOptions.Compiled);

        /// <summary>
        /// Regular expression to match Canadian provinces
        /// </summary>
        internal static readonly Regex CanadianProvincesRegex = new Regex(@"^(?:AB|BC|MB|N[BLTSU]|ON|PE|QC|SK|YT)$", RegexOptions.Compiled);

        /// <summary>
        /// Regular expression to match US states
        /// </summary>
        internal static readonly Regex USStatesRegex = new Regex(@"^(?:A[KLRZ]|C[AOT]|D[CE]|FL|GA|HI|I[ADLN]|K[SY]|LA|M[ADEINOST]|N[CDEHJMVY]|O[HKR]|PA|RI|S[CD]|T[NX]|UT|V[AT]|W[AIVY])$", RegexOptions.Compiled);

        /// <summary>
        /// Regular expression to match and validate callsigns
        /// </summary>
        internal static readonly Regex CallsignRegex = new Regex(
            // portable prefix
            @"^(?<portableprefix>(?:(?:[A-PR-Z](?:(?:[A-Z](?:\d[A-Z]?)?)|(?:\d[\dA-Z]?))?)|(?:[2-9][A-Z]{1,2}\d?))\/)?" +
            // prefix
            @"(?<callprefix>(?:(?:[A-PR-Z][A-Z]?)|(?:[2-9][A-Z]{1,2}))\d)" +
            // suffix
            @"(?<callsuffix>\d{0,3}[A-Z]{0,8})" +
            // modifier
            @"(?<modifier>\/[\dA-Z]{1,4})?$",
            RegexOptions.Compiled);

        /// <summary>
        /// Regular expression to match the use of priori
        /// </summary>
        internal static readonly Regex PrioriRegex = new Regex(@"^(a[1-7])$", RegexOptions.Compiled);

        // Span-based regex matching avoids allocating a string on newer targets.
        internal static bool IsMatch(Regex regex, ReadOnlySpan<char> text)
        {
#if NET7_0_OR_GREATER
            return regex.IsMatch(text);
#else
            return regex.IsMatch(text.ToString());
#endif
        }
    }
}
