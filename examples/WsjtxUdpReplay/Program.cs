using System.Net;
using System.Net.Sockets;

const string Usage = "Usage: WsjtxUdpReplay [--port <1-65535>]";

if (args is ["--help"] or ["-h"])
{
    Console.WriteLine(Usage);
    return 0;
}

int port = 2237;
if (args.Length != 0 &&
    (args is not ["--port", var portText] || !int.TryParse(portText, out port) || port is < 1 or > 65535))
{
    Console.Error.WriteLine(Usage);
    return 2;
}

// The heartbeat, status, and FT8 decode fixtures come from WsjtxUdpServerTests.
byte[] heartbeat = Convert.FromHexString(
    "ADBCCBDA00000002000000000000000657534A542D580000000300000005322E342E3000000006633139643632");
byte[] status = Convert.FromHexString(
    "ADBCCBDA00000002000000010000000657534A542D580000000000D6C0900000000346543800000006454134454A5000" +
    "0000022D3500000003465438000001000002E1000002E1000000064B433350494200000006454E3930584A0000000449" +
    "4E383000FFFFFFFF0000FFFFFFFFFFFFFFFF0000000744656661756C7400000025454134454A50204B4333504942202D" +
    "30352020202020202020202020202020202020202020");
byte[] decode = Convert.FromHexString(
    "ADBCCBDA00000002000000020000000657534A542D580104F64B50FFFFFFFE3FC99999A0000000000005DB000000017E" +
    "0000000F5733555320454139414352202D31350000");

var destination = new IPEndPoint(IPAddress.Loopback, port);
using var client = new UdpClient(AddressFamily.InterNetwork);
await client.SendAsync(heartbeat.AsMemory(), destination);
await client.SendAsync(status.AsMemory(), destination);
await client.SendAsync(decode.AsMemory(), destination);

Console.WriteLine($"Sent Heartbeat, Status, and Decode to {destination}.");
return 0;
