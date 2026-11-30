using System;
using System.Buffers.Binary;
using System.IO;

namespace WsjtxUtils.WsjtxUdpServer.Tests
{
    /// <summary>
    /// Writes little-endian sequence records to a single-owner file for the local UDP experiment.
    /// </summary>
    internal sealed class BaselineFileJournal : IDisposable
    {
        private readonly FileStream _stream;
        private readonly byte[] _buffer;
        private readonly Action? _beforeFlush;

        internal BaselineFileJournal(string path, int batchSize, Action? beforeFlush = null)
        {
            _stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            _buffer = new byte[checked(batchSize * sizeof(int))];
            _beforeFlush = beforeFlush;
        }

        internal int FlushCount { get; private set; }
        internal int RetryCount { get; private set; }

        internal void Append(int sequence)
        {
            Span<int> record = stackalloc int[1];
            record[0] = sequence;
            Append(record);
        }

        internal void Append(int[] sequences, int count) => Append(sequences.AsSpan(0, count));

        private void Append(ReadOnlySpan<int> sequences)
        {
            var bytes = _buffer.AsSpan(0, sequences.Length * sizeof(int));
            for (var index = 0; index < sequences.Length; index++)
                BinaryPrimitives.WriteInt32LittleEndian(bytes.Slice(index * sizeof(int)), sequences[index]);

            var checkpoint = _stream.Position;
            for (var attempt = 0; ; attempt++)
            {
                try
                {
                    _stream.Write(_buffer, 0, bytes.Length);
                    _beforeFlush?.Invoke();
                    _stream.Flush(flushToDisk: true);
                    FlushCount++;
                    return;
                }
                catch (IOException)
                {
                    // Reclaim the failed append before retrying. A failed rollback must escape.
                    _stream.SetLength(checkpoint);
                    _stream.Position = checkpoint;
                    _stream.Flush(flushToDisk: true);
                    if (attempt != 0)
                        throw;

                    RetryCount++;
                }
            }
        }

        internal static int[] ReadRecords(string path)
        {
            var bytes = File.ReadAllBytes(path);
            if (bytes.Length % sizeof(int) != 0)
                throw new InvalidDataException("The journal ends with a partial sequence record.");

            var records = new int[bytes.Length / sizeof(int)];
            for (var index = 0; index < records.Length; index++)
                records[index] = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(index * sizeof(int)));

            return records;
        }

        public void Dispose() => _stream.Dispose();
    }
}
