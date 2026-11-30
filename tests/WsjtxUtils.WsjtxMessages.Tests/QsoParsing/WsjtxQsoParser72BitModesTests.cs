using System.Diagnostics.CodeAnalysis;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using WsjtxUtils.WsjtxMessages.Messages;
using WsjtxUtils.WsjtxMessages.QsoParsing;

namespace WsjtxUtils.WsjtxMessages.Tests.QsoParsing
{
    [TestClass]
    [ExcludeFromCodeCoverage]
    public class WsjtxQsoParser72BitModesTests
    {
        [TestMethod]
        [DataRow("CQ 010 WB9XYZ EN34", "WB9XYZ", "", "EN34", "", "010", WsjtxQsoState.CallingCq)]
        [DataRow("CQ A000/KA1ABC FM07", "A000/KA1ABC", "", "FM07", "", "", WsjtxQsoState.CallingCq)]
        [DataRow("QRZ WB9XYZ EN34", "WB9XYZ", "", "EN34", "", "", WsjtxQsoState.CallingCq)]
        [DataRow("DE W4/KA1ABC R-22", "W4/KA1ABC", "", "", "R-22", "", WsjtxQsoState.RogerReport)]
        [DataRow("KA1ABC ZL/WB9XYZ", "ZL/WB9XYZ", "KA1ABC", "", "", "", WsjtxQsoState.CallingStation)]
        [DataRow("KA1ABC WB9XYZ RR73", "WB9XYZ", "KA1ABC", "RR73", "", "", WsjtxQsoState.CallingStation)]
        [DataRow("KA1ABC WB9XYZ RO", "WB9XYZ", "KA1ABC", "", "RO", "", WsjtxQsoState.RogerReport)]
        [DataRow("KA1ABC WB9XYZ RRR", "WB9XYZ", "KA1ABC", "", "RRR", "", WsjtxQsoState.Rogers)]
        [DataRow("KA1ABC WB9XYZ 73", "WB9XYZ", "KA1ABC", "", "73", "", WsjtxQsoState.Signoff)]
        [DataRow("KA1ABC WB9XYZ -50", "WB9XYZ", "KA1ABC", "", "-50", "", WsjtxQsoState.Report)]
        [DataRow("KA1ABC WB9XYZ R+49", "WB9XYZ", "KA1ABC", "", "R+49", "", WsjtxQsoState.RogerReport)]
        [DataRow("KA1ABC WB9XYZ +50", "", "", "", "KA1ABC WB9XYZ +50", "", WsjtxQsoState.Unknown)]
        [DataRow("RO", "", "", "", "RO", "", WsjtxQsoState.RogerReport)]
        [DataRow("RRR", "", "", "", "RRR", "", WsjtxQsoState.Rogers)]
        [DataRow("73", "", "", "", "73", "", WsjtxQsoState.Signoff)]
        [DataRow("HELLO WORLD", "", "", "", "HELLO WORLD", "", WsjtxQsoState.Unknown)]
        [DataRow("CQ", "", "", "", "CQ", "", WsjtxQsoState.Unknown)]
        [DataRow("", "", "", "", "", "", WsjtxQsoState.Unknown)]
        public void ParseDecode_DocumentedAndBoundaryText_ExtractsOnlyStructuredFields(string message,
            string transmitting, string addressed, string grid, string report, string modifier, WsjtxQsoState state)
        {
            var qso = WsjtxQsoParser.ParseDecode(new Decode { Mode = "@", Message = message });

            Assert.AreEqual(transmitting, qso.DECallsign);
            Assert.AreEqual(addressed, qso.DXCallsign);
            Assert.AreEqual(grid, qso.GridSquare);
            Assert.AreEqual(report, qso.Report);
            Assert.AreEqual(modifier, qso.CallingModifier);
            Assert.AreEqual(state, qso.QsoState);
        }

        [TestMethod]
        [DataRow("$*", "d2", true, false)]
        [DataRow("#*", "a3", false, true)]
        [DataRow("#", "f2", false, false)]
        public void ParseDecode_FixedWidthDecoderFlags_PreservesExchangeAndFlags(string mode, string flags,
            bool lowConfidence, bool usedPriori)
        {
            var text = "KA1ABC WB9XYZ EN34".PadRight(lowConfidence ? 21 : 22);
            if (lowConfidence)
                text += "?";

            var qso = WsjtxQsoParser.ParseDecode(new Decode { Mode = mode, Message = text + " " + flags });

            Assert.AreEqual("EN34", qso.GridSquare);
            Assert.AreEqual("WB9XYZ", qso.DECallsign);
            Assert.AreEqual(lowConfidence, qso.LowConfidence);
            Assert.AreEqual(usedPriori, qso.UsedPriori);
        }
    }
}
