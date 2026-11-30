using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;

namespace WsjtxUtils.WsjtxUdpServer.Tests
{
    /// <summary>
    /// Collects bounded batches for a simulated or file-backed writer in the local UDP experiments.
    /// </summary>
    internal sealed class BaselineBatchSink
    {
        private readonly Channel<int> _messages;
        private readonly Task _writer;

        internal BaselineBatchSink(int capacity, int batchSize, TimeSpan flushWindow,
            int simulatedWriteMilliseconds, Action<int, long> recordCompletion, Action<int[], int>? append = null)
        {
            _messages = Channel.CreateBounded<int>(new BoundedChannelOptions(capacity)
            {
                SingleReader = true,
                SingleWriter = true,
                AllowSynchronousContinuations = false
            });
            _writer = RunWriterAsync(batchSize, flushWindow, simulatedWriteMilliseconds, recordCompletion, append);
        }

        internal int BatchCount { get; private set; }

        internal ValueTask EnqueueAsync(int sequence) => _messages.Writer.WriteAsync(sequence);

        internal Task CompleteAsync()
        {
            _messages.Writer.TryComplete();
            return _writer;
        }

        private async Task RunWriterAsync(int batchSize, TimeSpan flushWindow, int simulatedWriteMilliseconds,
            Action<int, long> recordCompletion, Action<int[], int>? append)
        {
            try
            {
                await RunAsync(batchSize, flushWindow, simulatedWriteMilliseconds, recordCompletion, append)
                    .ConfigureAwait(false);
            }
            catch (Exception exception)
            {
                // Release producers waiting for space if the writer fails.
                _messages.Writer.TryComplete(exception);
                throw;
            }
        }

        private async Task RunAsync(int batchSize, TimeSpan flushWindow, int simulatedWriteMilliseconds,
            Action<int, long> recordCompletion, Action<int[], int>? append)
        {
            var batch = new int[batchSize];
            var reader = _messages.Reader;
            while (await reader.WaitToReadAsync().ConfigureAwait(false))
            {
                if (!reader.TryRead(out batch[0]))
                    continue;

                using var deadline = new CancellationTokenSource(flushWindow);
                var count = 1;
                try
                {
                    while (count < batch.Length)
                    {
                        if (reader.TryRead(out batch[count]))
                        {
                            count++;
                        }
                        else if (!await reader.WaitToReadAsync(deadline.Token).ConfigureAwait(false))
                        {
                            break;
                        }
                    }
                }
                catch (OperationCanceledException) when (deadline.IsCancellationRequested)
                {
                    // Flush partially filled batches when the window expires.
                }

                if (append is null)
                    await Task.Delay(simulatedWriteMilliseconds).ConfigureAwait(false);
                else
                    append(batch, count);
                var completedAt = Stopwatch.GetTimestamp();
                for (var index = 0; index < count; index++)
                    recordCompletion(batch[index], completedAt);
                BatchCount++;
            }
        }
    }
}
