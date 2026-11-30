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

        /// <summary>
        /// WSJT-X UDP server
        /// </summary>
        private readonly WsjtxUdpServer _server;

        /// <summary>
        /// The currently reported gridsquare
        /// </summary>
        private string? _currentGridsquare;

        /// <summary>
        /// The last reported gridsquare
        /// </summary>
        private string? _lastGridsquare;

        /// <summary>
        /// Constructor for WSJT-X AutoGrid update from GPS server
        /// </summary>
        /// <param name="gps">The NMEA device that provides position updates.</param>
        /// <param name="address">The local address or multicast group on which to receive client messages.</param>
        /// <param name="port">The UDP port on which the server listens.</param>
        public AutoGridFromGPS(NmeaDevice gps, IPAddress address, int port = 2237)
        {
            _gps = gps;
            _server = new WsjtxUdpServer(this, address, port);
            _gps.MessageReceived += OnNmeaMessageReceived;
            ClientConnectedCallback = (client) => CheckStateAndSendLocationIfRequiredAsync(client);
        }

        /// <summary>
        /// Starts GPS input and the UDP listener, then sends grid updates until cancellation.
        /// </summary>
        /// <param name="cancellationTokenSource">The source used to stop the location update loop.</param>
        /// <returns>A task that represents the update loop and resource cleanup.</returns>
        public async Task RunAsync(CancellationTokenSource cancellationTokenSource)
        {
            Console.WriteLine("Opening GPS device and starting WSJT-X server");
            await _gps.OpenAsync();
            _server.Start();

            try
            {
                while (!cancellationTokenSource.IsCancellationRequested)
                {
                    // Send updates only after the GPS moves into a different grid.
                    if (_currentGridsquare != _lastGridsquare)
                    {
                        Console.WriteLine($"Updating location from {_lastGridsquare} to {_currentGridsquare}");
                        _lastGridsquare = _currentGridsquare;
                        foreach (var client in ConnectedClients.Values)
                            await CheckStateAndSendLocationIfRequiredAsync(client, cancellationTokenSource.Token);
                    }
                    await Task.Delay(1000, cancellationTokenSource.Token);
                }
            }
            finally
            {
                Console.WriteLine("Stopping WSJT-X server and closing GPS device");
                try
                {
                    await _server.StopAsync();
                }
                finally
                {
                    await _gps.CloseAsync();
                }
            }
        }

        /// <summary>
        /// Check the state of a client and send a location message if needed
        /// </summary>
        /// <param name="client">The connected client whose reported grid is checked.</param>
        /// <param name="cancellationToken">The token passed to the server send API.</param>
        /// <returns>A task that completes after the send or when no update is needed.</returns>
        private async Task CheckStateAndSendLocationIfRequiredAsync(WsjtxConnectedClient client, CancellationToken cancellationToken = default)
        {
            if (_currentGridsquare != null && (client.Status == null || client.Status.DEGrid != _currentGridsquare))
            {
                Console.WriteLine($"Sending location packet to {client.ClientId} {client.Endpoint} with grid {_currentGridsquare}");
                await _server.SendMessageToAsync(client.Endpoint, new Location(client.ClientId, _currentGridsquare), cancellationToken);
            }
        }

        /// <summary>
        /// Processes NMEA messages received from the GPS.
        /// </summary>
        /// <param name="sender">The event source, when provided.</param>
        /// <param name="e">The received NMEA message and its event data.</param>
        private void OnNmeaMessageReceived(object? sender, NmeaMessageReceivedEventArgs e)
        {
            if (e.Message is NmeaParser.Messages.Gll gll && gll.DataActive)
                _currentGridsquare = LatitudeLongitudeToMaidenheadLocator(gll.Latitude, gll.Longitude);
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
