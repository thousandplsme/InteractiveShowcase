"""Keep one synthetic UDP sender alive across the Editor's Play sessions."""

from pathlib import Path
import sys
import time


def main(port, run_flag):
    sys.path.insert(0, str(Path(__file__).resolve().parents[2] / "vision"))
    from udp_sender import UdpSender

    packet = {"faceDetected": True, "x": 0.137, "y": 0.823, "size": 0.314}
    sender = UdpSender(port)
    try:
        # Bound the helper's lifetime even if the Editor is closed during the test.
        end = time.monotonic() + 180
        while time.monotonic() < end and run_flag.is_file():
            sender.send(packet)
            time.sleep(0.04)
    finally:
        sender.close()


if __name__ == "__main__":
    main(int(sys.argv[1]), Path(sys.argv[2]))
