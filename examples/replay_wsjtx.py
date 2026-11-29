"""Replay three WSJT-X test datagrams over IPv4 loopback."""

import argparse
import socket


# The heartbeat, status, and FT8 decode fixtures from WsjtxUdpServerTests.
DATAGRAMS = (
    ("Heartbeat", bytes.fromhex(
        "ad bc cb da 00 00 00 02 00 00 00 00 00 00 00 06 57 53 4a 54 2d 58 00 "
        "00 00 03 00 00 00 05 32 2e 34 2e 30 00 00 00 06 63 31 39 64 36 32 "
    )),
    ("Status", bytes.fromhex(
        "ad bc cb da 00 00 00 02 00 00 00 01 00 00 00 06 57 53 4a 54 2d 58 00 "
        "00 00 00 00 d6 c0 90 00 00 00 03 46 54 38 00 00 00 06 45 41 34 45 4a "
        "50 00 00 00 02 2d 35 00 00 00 03 46 54 38 00 00 01 00 00 02 e1 00 00 "
        "02 e1 00 00 00 06 4b 43 33 50 49 42 00 00 00 06 45 4e 39 30 58 4a 00 "
        "00 00 04 49 4e 38 30 00 ff ff ff ff 00 00 ff ff ff ff ff ff ff ff 00 "
        "00 00 07 44 65 66 61 75 6c 74 00 00 00 25 45 41 34 45 4a 50 20 4b 43 "
        "33 50 49 42 20 2d 30 35 20 20 20 20 20 20 20 20 20 20 20 20 20 20 20 "
        "20 20 20 20 20 "
    )),
    ("Decode", bytes.fromhex(
        "ad bc cb da 00 00 00 02 00 00 00 02 00 00 00 06 57 53 4a 54 2d 58 01 "
        "04 f6 4b 50 ff ff ff fe 3f c9 99 99 a0 00 00 00 00 00 05 db 00 00 00 "
        "01 7e 00 00 00 0f 57 33 55 53 20 45 41 39 41 43 52 20 2d 31 35 00 00 "
    )),
)


def send_datagrams(client, port):
    for _, packet in DATAGRAMS:
        client.sendto(packet, ("127.0.0.1", port))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--port", type=int, default=2237)
    args = parser.parse_args()
    if not 1 <= args.port <= 65535:
        parser.error("--port must be between 1 and 65535")

    with socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as client:
        send_datagrams(client, args.port)
    print(f"Sent Heartbeat, Status, and Decode to 127.0.0.1:{args.port}.")


if __name__ == "__main__":
    main()
