using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Diagnostics.CodeAnalysis;
using WsjtxUtils.WsjtxMessages.Messages;
using WsjtxUtils.WsjtxMessages.QsoParsing;

namespace WsjtxUtils.WsjtxMessages.Tests.QsoParsing
{
    [TestClass]
    [ExcludeFromCodeCoverage]
    public class WsjtxQsoParserTests
    {
        // Synthetic schema 3 datagrams use mode markers from the upstream decoder.
        [TestMethod]
        [DataRow("`", "FST4", "CQ K1ABC FN42", "K1ABC", "", "FN42", "", "", WsjtxQsoState.CallingCq)]
        [DataRow("+", "FT4", "K1ABC W9XYZ -08", "W9XYZ", "K1ABC", "", "-08", "", WsjtxQsoState.Report)]
        [DataRow("~", "FT8", "K1ABC W9XYZ RR73", "W9XYZ", "K1ABC", "", "RR73", "", WsjtxQsoState.Rogers)]
        [DataRow("&", "MSK144", "K1ABC W9XYZ R-08", "W9XYZ", "K1ABC", "", "R-08", "", WsjtxQsoState.RogerReport)]
        [DataRow(":", "Q65", "K1ABC W9XYZ 73", "W9XYZ", "K1ABC", "", "73", "", WsjtxQsoState.Signoff)]
        [DataRow("@", "JT9", "K1ABC W9XYZ RR73", "W9XYZ", "K1ABC", "RR73", "", "", WsjtxQsoState.CallingStation)]
        [DataRow("@", "JT9", "CQ DX WB9XYZ EN34", "WB9XYZ", "", "EN34", "", "DX", WsjtxQsoState.CallingCq)]
        [DataRow("#", "JT65", "KA1ABC WB9XYZ R-19", "WB9XYZ", "KA1ABC", "", "R-19", "", WsjtxQsoState.RogerReport)]
        [DataRow("#*", "JT65", "KA1ABC WB9XYZ EN34", "WB9XYZ", "KA1ABC", "EN34", "", "", WsjtxQsoState.CallingStation)]
        [DataRow("##", "JT65", "KA1ABC WB9XYZ EN34 OOO", "WB9XYZ", "KA1ABC", "EN34", "OOO", "", WsjtxQsoState.Report)]
        [DataRow("$*", "JT4", "KA1ABC WB9XYZ EN34", "WB9XYZ", "KA1ABC", "EN34", "", "", WsjtxQsoState.CallingStation)]
        [DataRow("$#", "JT4", "KA1ABC WB9XYZ OOO", "WB9XYZ", "KA1ABC", "", "OOO", "", WsjtxQsoState.Report)]
        public void ParseDecode_SupportedModeDatagram_PreservesWireFieldsAndParsesExchange(string marker, string mode,
            string message, string transmitting, string addressed, string grid, string report, string modifier,
            WsjtxQsoState state)
        {
            var payload = new byte[128];
            var writer = new WsjtxMessageWriter(payload);
            writer.WriteUInt32(WsjtxConstants.MagicNumber);
            writer.WriteUInt32((uint)SchemaVersion.Version3);
            writer.WriteUInt32((uint)MessageType.Decode);
            writer.WriteString("WSJT-X");
            writer.WriteBool(true);
            writer.WriteUInt32(12000);
            writer.WriteInt32(-19);
            writer.WriteDouble(0.25);
            writer.WriteUInt32(1500);
            writer.WriteString(marker);
            writer.WriteString(message);
            writer.WriteBool(false);
            writer.WriteBool(true);

            var decode = (Decode)payload.AsMemory(0, writer.Position).DeserializeWsjtxMessage();
            Assert.AreEqual(marker, decode.Mode);
            Assert.AreEqual(mode, decode.DecodeModeNotationsToString());
            Assert.AreEqual(message, decode.Message);
            Assert.IsFalse(decode.LowConfidence);
            Assert.IsTrue(decode.OffAir);

            var qso = WsjtxQsoParser.ParseDecode(decode);
            Assert.AreSame(decode, qso.Source);
            Assert.AreEqual(marker, qso.Mode);
            Assert.IsFalse(qso.LowConfidence);
            Assert.AreEqual(transmitting, qso.DECallsign);
            Assert.AreEqual(addressed, qso.DXCallsign);
            Assert.AreEqual(grid, qso.GridSquare);
            Assert.AreEqual(report, qso.Report);
            Assert.AreEqual(state, qso.QsoState);
            Assert.AreEqual(modifier, qso.CallingModifier);
        }

        [TestMethod]
        [DataRow("`")]
        [DataRow("+")]
        [DataRow("~")]
        [DataRow("&")]
        [DataRow(":")]
        public void ParseDecode_CqIn77BitMode_ExtractsCallsignAndGrid(string marker)
        {
            var decode = new Decode
            {
                Id = "WSJT-X",
                Mode = marker,
                Message = "CQ K1ABC FN42"
            };

            var qso = WsjtxQsoParser.ParseDecode(decode);

            Assert.IsTrue(qso.IsCallingCQ);
            Assert.AreEqual(WsjtxQsoState.CallingCq, qso.QsoState);
            Assert.AreEqual("K1ABC", qso.DECallsign);
            Assert.AreEqual("FN42", qso.GridSquare);
        }

        [TestMethod()]
        public void WsjtxQsoParser_ThrowsNotImplementedException_WithUnknownMode()
        {
            var decode = new Decode()
            {
                Id = "WSJT-X",
                Mode = " ",
                Message = "CQ K1ABC FN42",
            };

            Assert.ThrowsExactly<NotImplementedException>(() => WsjtxQsoParser.ParseDecode(decode));
        }
    }
}
