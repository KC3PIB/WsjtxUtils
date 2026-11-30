using NmeaParser;
using System.Net;
using System.Text;
using WsjtxUtils.WsjtxMessages.Messages;

namespace WsjtxUtils.WsjtxUdpServer.Example.UpdateGridFromGPS
{
    /// <summary>
    /// Uses GPS to update the grid square to all connected WSJT-X clients.
    /// </summary>
    public class AutoGridFromGPS : WsjtxUdpServerBaseAsyncMessageHandler
    {
        /// <summary>
        /// Start of the uppercase alphabet in ASCII
        /// </summary>
        private const int UppercaseAlphaCharCodeStart = 65;

        /// <summary>
        /// Start of the lowercase alphabet in ASCII
        /// </summary>
        private const int LowercaseAlphaCharCodeStart = 97;

        /// <summary>
        /// NMEA GPS device
        /// </summary>
        private readonly NmeaDevice _gps;

        private readonly IPAddress _address;
        private readonly int _port;
        private string? _currentGridsquare;

        /// <summary>
        /// Constructor for WSJT-X AutoGrid update from GPS server
        /// </summary>
        /// <param name="gps">The NMEA device that provides position updates.</param>
        /// <param name="address">The local address or multicast group on which to receive client messages.</param>
        /// <param name="port">The UDP port on which the server listens.</param>
        public AutoGridFromGPS(NmeaDevice gps, IPAddress address, int port = 2237)
        {
            _gps = gps;
            _address = address;
            _port = port;
        }

        /// <summary>
        /// Starts GPS input and the UDP listener, then sends grid updates until cancellation.
        /// </summary>
        /// <param name="cancellationTokenSource">The source used to stop the location update loop.</param>
        /// <returns>A task that represents the update loop and resource cleanup.</returns>
        public async Task RunAsync(CancellationTokenSource cancellationTokenSource)
        {
            using var server = new WsjtxUdpServer(this, _address, _port);
            var cancellationToken = cancellationTokenSource.Token;
            string? lastGridsquare = null;
            Volatile.Write(ref _currentGridsquare, null);
            _gps.MessageReceived += OnNmeaMessageReceived;
            ClientConnectedCallback = client =>
                SendLocationIfRequiredAsync(server, client, Volatile.Read(ref _currentGridsquare), cancellationToken);
            try
            {
                Console.WriteLine("Opening GPS device and starting WSJT-X server");
                await _gps.OpenAsync();
                try
                {
                    server.Start();
                    while (!cancellationToken.IsCancellationRequested)
                    {
                        var gridsquare = Volatile.Read(ref _currentGridsquare);
                        if (gridsquare != lastGridsquare)
                        {
                            Console.WriteLine($"Updating location from {lastGridsquare} to {gridsquare}");
                            lastGridsquare = gridsquare;
                            foreach (var client in ConnectedClients.Values)
                                await SendLocationIfRequiredAsync(server, client, gridsquare, cancellationToken);
                        }

                        await Task.Delay(1000, cancellationToken);
                    }
                }
                finally
                {
                    Console.WriteLine("Stopping WSJT-X server and closing GPS device");
                    try
                    {
                        await server.StopAsync();
                    }
                    finally
                    {
                        await _gps.CloseAsync();
                    }
                }
            }
            finally
            {
                ClientConnectedCallback = null;
                _gps.MessageReceived -= OnNmeaMessageReceived;
            }
        }

        private static async Task SendLocationIfRequiredAsync(WsjtxUdpServer server, WsjtxConnectedClient client,
            string? gridsquare, CancellationToken cancellationToken)
        {
            if (gridsquare is null || client.Status?.DEGrid == gridsquare)
                return;

            Console.WriteLine($"Sending location packet to {client.ClientId} {client.Endpoint} with grid {gridsquare}");
            await server.SendMessageToAsync(client.Endpoint, new Location(client.ClientId, gridsquare), cancellationToken);
        }

        /// <summary>
        /// Processes NMEA messages received from the GPS.
        /// </summary>
        /// <param name="sender">The event source, when provided.</param>
        /// <param name="e">The received NMEA message and its event data.</param>
        private void OnNmeaMessageReceived(object? sender, NmeaMessageReceivedEventArgs e)
        {
            if (e.Message is NmeaParser.Messages.Gll gll && gll.DataActive)
                Volatile.Write(ref _currentGridsquare, LatitudeLongitudeToMaidenheadLocator(gll.Latitude, gll.Longitude));
        }

        /// <summary>
        /// Converts coordinates to a six-character Maidenhead locator.
        /// </summary>
        /// <param name="latitude">The latitude in decimal degrees.</param>
        /// <param name="longitude">The longitude in decimal degrees.</param>
        /// <returns>The six-character Maidenhead locator.</returns>
        private static string LatitudeLongitudeToMaidenheadLocator(double latitude, double longitude)
        {
            var gridLatitude = latitude + 90;
            var gridLongitude = longitude + 180;
            var stringBuilder = new StringBuilder();

            stringBuilder.Append(Convert.ToChar(UppercaseAlphaCharCodeStart + (int)Math.Floor(gridLongitude / 20)));
            stringBuilder.Append(Convert.ToChar(UppercaseAlphaCharCodeStart + (int)Math.Floor(gridLatitude / 10)));

            gridLongitude %= 20;
            gridLatitude %= 10;

            stringBuilder.Append((int)Math.Floor(gridLongitude / 2));
            stringBuilder.Append((int)Math.Floor(gridLatitude / 1));

            gridLongitude %= 2;
            gridLatitude %= 1;

            stringBuilder.Append(Convert.ToChar(LowercaseAlphaCharCodeStart + (int)Math.Floor(gridLongitude * 12)));
            stringBuilder.Append(Convert.ToChar(LowercaseAlphaCharCodeStart + (int)Math.Floor(gridLatitude * 24)));

            return stringBuilder.ToString();
        }
    }
}
