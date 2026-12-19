"""Read the temporary probe through the existing SDB TCP transport."""
import argparse
import json
import time
from datetime import datetime
from pathlib import Path
import sys

try:
    from sdb import Sdb
except ImportError:
    sys.path.insert(0, str(Path(__file__).resolve().parents[2] / "cli/src/aerotizen"))
    from sdb import Sdb

PORT = 47791
REQUEST = b"GET /states HTTP/1.1\r\nHost: localhost\r\nConnection: close\r\n\r\n"


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("tv")
    parser.add_argument("--seconds", type=int, default=45, choices=range(5, 91), metavar="5-90")
    args = parser.parse_args()
    deadline = time.monotonic() + args.seconds
    with Sdb(args.tv, timeout=5) as session:
        while time.monotonic() < deadline:
            reply = session.tcp_request(PORT, REQUEST, timeout=5, max_output=65536)
            header, sep, body = reply.partition(b"\r\n\r\n")
            if not sep or not header.startswith(b"HTTP/1.1 200 "):
                raise SystemExit("Probe unavailable: no HTTP 200 response. Check that the signed service is running.")
            data = json.loads(body)
            print(json.dumps({"local_time": datetime.now().astimezone().isoformat(), "probe": data}), flush=True)
            time.sleep(1)


if __name__ == "__main__":
    main()
