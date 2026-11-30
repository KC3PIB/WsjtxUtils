# UDP receive baseline

The harness exercises the socket receive and handler dispatch pipeline on IPv4 loopback. Each sender uses a separate UDP socket and client ID. Each valid datagram carries a unique sequence number in the `Decode.Time` field so the test can reconcile sends with handler invocations. The historical baseline used the default datagram size, system socket buffer, and immediate dispatch. The current harness uses bounded dispatch and the server’s current defaults when run without overrides.

## Run locally

Run the acceptance workloads locally on .NET 11 with the default server options.

```sh
WSJTX_RUN_UDP_BASELINE=1 dotnet test tests/WsjtxUtils.WsjtxUdpServer.Tests \
  -c Release -f net11.0 --filter TestCategory=UdpAcceptance --logger 'console;verbosity=detailed'
```

For PowerShell on Windows, use the following commands. Replace `-f net11.0` with `-f net48` to measure the .NET Framework path.

```powershell
$env:WSJTX_RUN_UDP_BASELINE = '1'
dotnet test tests/WsjtxUtils.WsjtxUdpServer.Tests -c Release -f net11.0 --filter TestCategory=UdpAcceptance --logger 'console;verbosity=detailed'
Remove-Item Env:WSJTX_RUN_UDP_BASELINE
```

Both acceptance workloads send 2,048 packets across four clients and require zero missing packets when run without receive option overrides. Use `--filter TestCategory=UdpBaseline` to add the exploratory workloads, which report loss for comparison. The diagnostics test runs with the regular unit suite.

Each burst runs three trials by default. Set `WSJTX_UDP_TRIALS` to change the count. Paced senders send eight packets at a time and pause for 20 ms. The slow async handler delays for 10 ms. The blocking handler sleeps for 1 ms before that delay. If packets go missing, the harness stops waiting after 750 ms without further completions.

## Interpret the counters

- `sent` counts datagrams accepted by the sending socket. `received` counts successful receives observed by the server before shutdown.
- `rejected` counts received datagrams dropped during receive processing, including empty, oversized, and malformed packets. `unsupported` counts unknown IDs, server-to-client commands received on the listener, and decoded messages without a handler.
- `receiveErrors` counts other errors from the receive operation.
- `oversizedErrors` counts socket `MessageSize` errors. `oversizedDatagrams` counts receives that exceed the configured datagram limit. The extra byte in the receive buffer lets the server reject oversized datagrams on systems that silently truncate them.
- `dispatched`, `unique`, and `completed` reconcile successful handler calls with the sequence numbers. `missing` is the difference between sent packets and unique dispatches.
- `peakActive` is the largest number of concurrent handler invocations.
- For ordered dispatch, `queued` counts successful admissions, `peakQueued` is the maximum observed queue depth, and `saturations` counts waits for space. `dispatchFailures` counts handlers that fail or cancel, whether during invocation or after returning a task. Active handlers and the single producer waiting to enqueue may hold messages outside the queue capacity.
- Latency percentiles are calculated for received messages. Send-to-dispatch includes time waiting in the socket buffer. Handler time includes the synchronous prefix and any asynchronous delay.

## Results with the default configuration

The standard constructor requests a 1 MiB socket receive buffer, queues up to 2,048 messages, and starts four dispatch workers. One .NET 11 trial per workload on each platform used the standard constructor with no overrides. The effective socket buffers were 1,048,576 bytes on macOS and 2,097,152 bytes in Linux Docker.

| Four-client workload | Sent | Missing on macOS | Missing in Linux Docker |
| --- | ---: | ---: | ---: |
| Async handler burst | 2,048 | 0 | 0 |
| Blocking handler burst | 2,048 | 0 | 0 |
| Blocking handler overload | 4,096 | 0 | 83 |
| Blocking handler overload | 8,192 | 1,169 | 3,890 |

The 2,048-packet runs stayed within four active handlers, with send-to-dispatch p95 between 5.58 and 6.58 seconds. Both overload sizes filled the application queue. Linux counted 3,973 receive-buffer drops, matching its missing sequences. The fixture models loopback traffic and deliberately slow handlers. These burst measurements cover macOS and Linux Docker.

## Historical baseline results

Measured on ARM64 macOS 27.2.1 with .NET 6 and .NET 11, and on the same host in Linux ARM64 Docker with .NET 11. The server reported socket receive buffers of 786,896 bytes on macOS and 212,992 bytes in Docker. The values reflect each OS’s accounting. Each range below covers three trials per runtime, combined for the two macOS runtimes.

| Workload | Datagrams sent per trial | Missing on macOS | Missing in Linux Docker |
| --- | ---: | ---: | ---: |
| Single client, immediate handler | 64 | 0 | 0 |
| Four clients, immediate handler | 256 | 0 | 0–19 |
| Four clients, paced, async handler | 512 | 0 | 0 |
| Four clients, burst, async handler | 2,048 | 0 | 1,029–1,670 |
| Four clients, burst, blocking handler | 128 | 0 | 0 |
| Four clients, burst, blocking handler | 256 | 0 | 19 |
| Four clients, burst, blocking handler | 2,048 | 0 | 1,811 |
| Four clients, burst, blocking handler | 4,096 | 0 | 3,859 |
| Four clients, burst, blocking handler | 8,192 | 4,070–4,075 | 7,955 |

Every datagram reported as received in the valid burst trials was dispatched and completed, with no parser rejections. Linux’s `Udp:RcvbufErrors` increased by 44,955, exactly the number of missing sequence numbers across the Linux trials. At 2,048 packets, the macOS async case reached 1,827 active handlers. The macOS blocking case lost zero packets at that size, with send-to-dispatch p95 between 2.44 and 2.45 seconds. Paced traffic kept peak active handlers at 32 on both systems.

These results bound the observed loss threshold for the tested workload. The Linux blocking case was loss-free at 128 and lost packets at 256. The macOS blocking case was loss-free at 4,096 and lost packets at 8,192. This baseline covers macOS and Linux Docker.

## Prototype comparison

Use `WSJTX_UDP_RECEIVE_BUFFER_BYTES`, `WSJTX_UDP_DISPATCH_CAPACITY`, and `WSJTX_UDP_DISPATCH_WORKERS` to override the current defaults. One worker preserves global order. Set `WSJTX_UDP_TRIALS` to override the default of three trials. The table records earlier prototypes and uses the two 2,048-packet workloads for comparison.

| Configuration | Trial count per handler profile | Missing, async | Missing, blocking | Peak active, async | Dispatch p95, async | Dispatch p95, blocking |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Linux Docker, defaults | 3 | 1,029–1,670 | 1,811 | 1,019 | 0.94–5.54 ms | 290–295 ms |
| Linux Docker, 1 MiB requested buffer | 3 | 0 | 0 | 1,127 | 19–22 ms | 2.47–2.51 s |
| Linux Docker, larger buffer and ordered queue | 2 | 0 | 0 | 1 | 23.56–23.66 s | 25.66–26.10 s |
| macOS, default buffer and ordered queue | 1 | 0 | 0 | 1 | 22.24 s | 25.22 s |
| Linux Docker, larger buffer and four workers | 3 | 0 | 0 | 4 | 5.31–5.44 s | 5.95–6.09 s |
| macOS, default buffer and four workers | 3 | 0 | 0 | 4 | 5.21–5.22 s | 5.78–5.80 s |

Linux reported 2,097,152 bytes effective for the 1 MiB request. The socket-buffer-only run still lost packets under the larger overload workloads. The ordered runs held at most 2,047 queued messages in the sampled results. The Linux kernel reported zero UDP receive-buffer drops across the ordered runs. Default-case latencies include only delivered packets and should be read alongside the loss counts.

One consumer provides a global receive-order reference. Its measured dispatch latency is too high for this burst profile when handlers take 10 ms each.

Four workers delivered all 24,576 datagrams across the 12 local trials. Peak queue depth was 2,044 against the shared capacity of 2,048. The Linux kernel again reported zero UDP receive-buffer drops. Per-client order limits each client to one active handler. A single client that sends faster than its handler can process will build a backlog even when workers are free for other clients. These results use four evenly loaded clients and .NET 11.

## Downstream batching experiment

Run the opt-in experiment with a 2,048-message server queue and four workers on .NET 11. The balanced load sends 512 datagrams from each of four clients. The skewed load sends 1,536 from one client and 172, 170, and 170 from the other three. Each run compares an inline 10 ms delay for every message with one bounded writer per client that simulates 10 ms per flush. Each writer can queue 256 items and flushes up to 32 at once, with a 5 ms collection window for partial batches.

```sh
WSJTX_RUN_UDP_BATCHING=1 WSJTX_UDP_TRIALS=2 dotnet test tests/WsjtxUtils.WsjtxUdpServer.Tests \
  -c Release -f net11.0 --filter TestCategory=UdpBatching --logger 'console;verbosity=detailed'
```

Set `WSJTX_UDP_RECEIVE_BUFFER_BYTES=0` to reproduce the earlier macOS runs with the system socket buffer. The 1 MiB request used on Linux is now the default. The harness measures send-to-receive, receive-to-queue, queue-to-dispatch, and send-to-flush latency separately. A flush is simulated completion using a fixed delay. These values measure the potential benefit of amortizing a fixed cost and do not measure durable database or disk writes.

| Workload | Inline dispatch p95 | Batched dispatch p95 | Inline completion p95 | Batched completion p95 |
| --- | ---: | ---: | ---: | ---: |
| Balanced | 5.57–5.78 s | 65–74 ms | 5.58–5.79 s | 164–171 ms |
| Skewed | 16.36–17.64 s | 373–393 ms | 16.37–17.65 s | 469–488 ms |

Ranges combine two trials per configuration on macOS and two in Linux ARM64 Docker. All 32,768 datagrams were received, dispatched, and flushed across the 16 trials. Linux reported zero receive-buffer drops. Batched trials performed 64–66 simulated writes per 2,048 messages, compared with 2,048 inline writes, and the server queue peaked at 1,247 messages. The quieter senders in the skewed batched runs had a 67–73 ms completion p95. No run saturated the shared server queue, so the skewed result applies within this backlog envelope. Use the file-backed experiment below to compare explicit filesystem flushes.

### File-backed experiment

Use the same burst, worker count, queue capacity, and batch settings with `WSJTX_UDP_BATCH_SINK=file`. Each client gets its own temporary file. The inline path appends one four-byte sequence record and calls `FileStream.Flush(true)` per message. The batched path appends and flushes once per batch. Completion is timed after that call returns. The harness closes and reopens each file to verify the complete sequence in order.

```sh
WSJTX_RUN_UDP_BATCHING=1 WSJTX_UDP_BATCH_SINK=file dotnet test tests/WsjtxUtils.WsjtxUdpServer.Tests \
  -c Release -f net11.0 --filter TestCategory=UdpBatching --logger 'console;verbosity=detailed'
```

The test journal saves the file offset before appending. On an I/O error it truncates back to that offset and flushes the rollback before retrying once. An exhausted retry or an unsuccessful rollback surfaces an error. Regression tests inject failures after the write and before the flush to verify an attempted append can be replayed without duplicating records and that persistent failure preserves earlier records. The experiment measures the host filesystem and the .NET flush call. Full QSO payloads, database commits, and crash recovery require separate tests.

| Platform and workload | Inline dispatch p95 | Batched dispatch p95 | Inline flush p95 | Batched flush p95 |
| --- | ---: | ---: | ---: | ---: |
| macOS, balanced | 5.82–5.92 s | 72–76 ms | 5.83–5.92 s | 185–191 ms |
| macOS, skewed | 7.18–10.52 s | 190–195 ms | 7.18–10.52 s | 227–231 ms |
| Linux Docker, balanced | 237–411 ms | 14–16 ms | 237–411 ms | 18–21 ms |
| Linux Docker, skewed | 427–668 ms | 11–12 ms | 428–668 ms | 13–15 ms |

Three trials per configuration delivered and verified all 49,152 records across both platforms. Each inline trial used 2,048 successful flushes and each batched trial used 64–66. The benchmark runs reported zero retries, and Linux reported zero UDP receive-buffer drops. Linux wrote to Docker’s writable overlay filesystem. Absolute timings should be compared within each platform.
