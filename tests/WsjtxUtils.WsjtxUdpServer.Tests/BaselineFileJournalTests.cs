using System;
using System.IO;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace WsjtxUtils.WsjtxUdpServer.Tests
{
    [TestClass]
    public sealed class BaselineFileJournalTests
    {
        [TestMethod]
        public async Task BatchedAppend_TransientFailure_RetriesWithoutDuplicatingRecords()
        {
            var path = GetTemporaryJournalPath();
            var attempts = 0;
            try
            {
                using (var journal = new BaselineFileJournal(path, 4, beforeFlush: () =>
                       {
                           if (++attempts == 2)
                               throw new IOException("Injected failure after appending records.");
                       }))
                {
                    journal.Append(0);
                    var sink = new BaselineBatchSink(capacity: 4, batchSize: 4, flushWindow: TimeSpan.FromSeconds(1),
                        simulatedWriteMilliseconds: 0, recordCompletion: (_, _) => { }, append: journal.Append);
                    for (var sequence = 1; sequence <= 4; sequence++)
                        await sink.EnqueueAsync(sequence);
                    await sink.CompleteAsync();

                    Assert.AreEqual(2, journal.FlushCount);
                    Assert.AreEqual(1, journal.RetryCount);
                    Assert.AreEqual(3, attempts);
                }

                CollectionAssert.AreEqual(new[] { 0, 1, 2, 3, 4 }, BaselineFileJournal.ReadRecords(path));
            }
            finally
            {
                File.Delete(path);
            }
        }

        [TestMethod]
        public void Append_PersistentFailure_PreservesPreviouslyFlushedRecords()
        {
            var path = GetTemporaryJournalPath();
            var attempts = 0;
            try
            {
                using (var journal = new BaselineFileJournal(path, 1, beforeFlush: () =>
                       {
                           if (++attempts > 1)
                               throw new IOException("Injected persistent flush failure.");
                       }))
                {
                    journal.Append(0);
                    Assert.ThrowsExactly<IOException>(() => journal.Append(1));
                    Assert.AreEqual(1, journal.FlushCount);
                    Assert.AreEqual(1, journal.RetryCount);
                    Assert.AreEqual(3, attempts);
                }

                CollectionAssert.AreEqual(new[] { 0 }, BaselineFileJournal.ReadRecords(path));
            }
            finally
            {
                File.Delete(path);
            }
        }

        private static string GetTemporaryJournalPath() =>
            Path.Combine(Path.GetTempPath(), $"wsjtx-journal-test-{Guid.NewGuid():N}.bin");
    }
}
