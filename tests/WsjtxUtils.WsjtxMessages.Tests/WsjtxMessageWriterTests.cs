using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Diagnostics.CodeAnalysis;

namespace WsjtxUtils.WsjtxMessages.Tests
{
    [TestClass]
    [ExcludeFromCodeCoverage]
    public class WsjtxMessageWriterTests
    {
        [TestMethod()]
        public void WsjtxMessageWriter_ThrowsException_WhenSourceBytesTooSmall()
        {
            var buffer = new Memory<byte>(new byte[4]);
            Assert.ThrowsExactly<ArgumentException>(() => new WsjtxMessageWriter(buffer));
        }
    }
}
