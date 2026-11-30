using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Buffers.Binary;
using WsjtxUtils.WsjtxMessages.Messages;

namespace WsjtxUtils.WsjtxMessages.Tests.Messages
{
    [TestClass]
    public class ProtocolCompatibilityTests
    {
        [TestMethod]
        [DataRow(false, 125, 250)]
        [DataRow(true, 125, 250)]
        [DataRow(false, -125, -250)]
        [DataRow(true, -125, -250)]
        public void Status_WithJtdxProfile_ReadsOffsetsAsUnsignedAndPreservesTransmitFirst(
            bool txFirst, int rxOffset, int txOffset)
        {
            var datagram = StatusTests.StatusMessageNotTxing.Slice(0, 106).ToArray();
            BinaryPrimitives.WriteInt32BigEndian(datagram.AsSpan(63), rxOffset);
            BinaryPrimitives.WriteInt32BigEndian(datagram.AsSpan(67), txOffset);
            datagram[105] = txFirst ? (byte)1 : (byte)0;

            var status = (Status)((Memory<byte>)datagram).DeserializeWsjtxMessage(isJtdx: true)!;

            Assert.AreEqual(unchecked((uint)rxOffset), status.RXOffsetFrequencyHz);
            Assert.AreEqual(unchecked((uint)txOffset), status.TXOffsetFrequencyHz);
            Assert.AreEqual((bool?)txFirst, status.JtdxTxFirst);
            Assert.AreEqual(SpecialOperationMode.NONE, status.SpecialOperationMode);
            Assert.IsFalse(status.HasSpecialOperationMode);
        }

        [TestMethod]
        [DataRow(0, SpecialOperationMode.NONE)]
        [DataRow(1, SpecialOperationMode.NAVHF)]
        public void Status_WithAmbiguousSuffix_DecodesSharedFieldsWithoutAssumingPeer(
            int trailingByte, SpecialOperationMode expectedWsjtxMode)
        {
            var datagram = StatusTests.StatusMessageNotTxing.Slice(0, 106).ToArray().AsMemory();
            datagram.Span[105] = (byte)trailingByte;

            var automatic = (Status)datagram.DeserializeWsjtxMessage()!;
            var wsjtx = (Status)datagram.DeserializeWsjtxMessage(isJtdx: false)!;

            Assert.AreEqual(wsjtx.DialFrequencyInHz, automatic.DialFrequencyInHz);
            Assert.AreEqual(wsjtx.RXOffsetFrequencyHz, automatic.RXOffsetFrequencyHz);
            Assert.IsFalse(automatic.HasSpecialOperationMode);
            Assert.IsNull(automatic.JtdxTxFirst);
            Assert.AreEqual(wsjtx.TXOffsetFrequencyHz, automatic.TXOffsetFrequencyHz);
            Assert.IsTrue(wsjtx.HasSpecialOperationMode);
            Assert.AreEqual(expectedWsjtxMode, wsjtx.SpecialOperationMode);
        }

        [TestMethod]
        [DataRow(2, SpecialOperationMode.EUVHF)]
        [DataRow(3, SpecialOperationMode.FIELDDAY)]
        [DataRow(4, SpecialOperationMode.RTTYRU)]
        [DataRow(5, SpecialOperationMode.WWDIGI)]
        [DataRow(8, SpecialOperationMode.ARRLDIGI)]
        public void Status_WithShortWsjtxLayout_PreservesOperationMode(int wireValue, SpecialOperationMode mode)
        {
            var datagram = StatusTests.StatusMessageNotTxing.Slice(0, 106).ToArray();
            datagram[105] = (byte)wireValue;

            var status = (Status)((Memory<byte>)datagram).DeserializeWsjtxMessage()!;

            Assert.AreEqual(mode, status.SpecialOperationMode);
            Assert.IsTrue(status.HasSpecialOperationMode);
            Assert.IsNull(status.JtdxTxFirst);
        }

        [TestMethod]
        public void QsoLogged_WithModernAndLegacyPayloads_PreservesAvailableFields()
        {
            var suffix = new byte[]
            {
                0, 0, 0, 3, (byte)'S', (byte)'A', (byte)'T',
                0, 0, 0, 2, (byte)'F', (byte)'M',
                0, 0, 0, 3, (byte)'4', (byte)'3', (byte)'5'
            };
            var original = OsoLoggedTests.OsoLoggedMessage;
            var buffer = new byte[original.Length + suffix.Length];
            original.CopyTo(buffer);
            suffix.CopyTo(buffer, original.Length);

            var modern = (QsoLogged)((Memory<byte>)buffer).DeserializeWsjtxMessage()!;
            var legacy = (QsoLogged)original.DeserializeWsjtxMessage()!;
            var jtdx = (QsoLogged)original.Slice(0, original.Length - 12).DeserializeWsjtxMessage()!;

            Assert.AreEqual("SAT", modern.SatelliteName);
            Assert.AreEqual("FM", modern.SatelliteMode);
            Assert.AreEqual("435", modern.ReceiveFrequency);
            Assert.IsNull(legacy.SatelliteName);
            Assert.AreEqual("EN90", jtdx.MyGrid);
            Assert.IsNull(jtdx.ReceiveFrequency);

            // The receive buffer contains the full string, but the datagram slice does not.
            Assert.ThrowsExactly<InsufficientMemoryException>(() =>
                buffer.AsMemory(0, buffer.Length - 1).DeserializeWsjtxMessage());
        }

        [TestMethod]
        public void AnnotationInfo_WithSortOrder_WritesWsjtxDatagram()
        {
            var message = new AnnotationInfo("X", MessageType.AnnotationInfo)
            {
                DXCallsign = "K1ABC",
                SortOrderProvided = true,
                SortOrder = 0x01020304
            };
            var buffer = new byte[64];
            var expected = new byte[]
            {
                0xad, 0xbc, 0xcb, 0xda, 0, 0, 0, 2, 0, 0, 0, 16, 0, 0, 0, 1, (byte)'X',
                0, 0, 0, 5, (byte)'K', (byte)'1', (byte)'A', (byte)'B', (byte)'C', 1, 1, 2, 3, 4
            };

            CollectionAssert.AreEqual(expected, buffer.AsSpan(0, message.WriteMessageTo(buffer)).ToArray());
            Assert.IsInstanceOfType(WsjtxMessageExtensions.CreateDefaultMessage(MessageType.AnnotationInfo), typeof(AnnotationInfo));
        }

        [TestMethod]
        public void SetTxDeltaFreq_WithOffset_WritesJtdxDatagram()
        {
            var message = new SetTxDeltaFreq("J", 1500);
            var buffer = new byte[64];
            var expected = new byte[]
            {
                0xad, 0xbc, 0xcb, 0xda, 0, 0, 0, 2, 0, 0, 0, 50, 0, 0, 0, 1, (byte)'J', 0, 0, 5, 0xdc
            };

            CollectionAssert.AreEqual(expected, buffer.AsSpan(0, message.WriteMessageTo(buffer)).ToArray());
            Assert.IsInstanceOfType(WsjtxMessageExtensions.CreateDefaultMessage(MessageType.SetTxDeltaFreq), typeof(SetTxDeltaFreq));
        }
    }
}
