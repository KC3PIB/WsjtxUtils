using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Diagnostics.CodeAnalysis;
using WsjtxUtils.WsjtxMessages.Messages;
using WsjtxUtils.WsjtxMessages.Tests.Messages;

namespace WsjtxUtils.WsjtxMessages.Tests
{
    [TestClass]
    [ExcludeFromCodeCoverage]
    public class WsjtxMessageExtensionsTests
    {
        [TestMethod()]
        public void CreateDefaultMessage_ThrowsException_WhenInvalidMessageType()
        {
            Assert.ThrowsExactly<ArgumentException>(() => WsjtxMessageExtensions.CreateDefaultMessage((MessageType)248));
        }

        [TestMethod()]
        public void DeserializeWsjtxMessage_WithRawBytes_ProducesValidMessage()
        {
            var message = WsjtxMessageExtensions.DeserializeWsjtxMessage(StatusTests.StatusMessageNotTxing);
            Assert.IsInstanceOfType(message, typeof(Status));
            Assert.AreEqual(0xadbccbda, message.MagicNumber);
            Assert.AreEqual(SchemaVersion.Version2, message.SchemaVersion);
            Assert.AreEqual(MessageType.Status, message.MessageType);
            Assert.AreEqual("WSJT-X", message.Id);
        }
    }
}
