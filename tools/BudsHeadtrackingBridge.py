#!/usr/bin/env python3
"""MVP UDP bridge for BudsVR Simulator for Unity.

This first bridge implementation intentionally focuses on mock head-tracking
data. It emits the same JSON packet shape that the later Galaxy Buds Pro
Bluetooth reader will use, so the Unity runtime can be built and tested without
hardware.
"""

from __future__ import annotations

import argparse
import json
import logging
import math
import signal
import socket
import sys
import threading
import time
from dataclasses import asdict, dataclass
from typing import Optional, Tuple


LOGGER = logging.getLogger("buds_headtracking_bridge")


@dataclass(frozen=True)
class Quaternion:
    x: float
    y: float
    z: float
    w: float

    def normalized(self) -> "Quaternion":
        length = math.sqrt(self.x * self.x + self.y * self.y + self.z * self.z + self.w * self.w)
        if length <= 1e-8 or not math.isfinite(length):
            raise ValueError("Invalid quaternion length")
        return Quaternion(self.x / length, self.y / length, self.z / length, self.w / length)


@dataclass(frozen=True)
class TrackingSample:
    timestamp: float
    quaternion: Quaternion
    raw: Quaternion
    status: str = "tracking"


class UdpJsonTransport:
    """Non-blocking UDP sender for Unity localhost receiver."""

    def __init__(self, host: str, port: int, trace: bool = False) -> None:
        self._address: Tuple[str, int] = (host, port)
        self._trace = trace
        self._socket: Optional[socket.socket] = None

    def start(self) -> None:
        sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
        sock.setblocking(False)
        self._socket = sock
        LOGGER.info("UDP transport ready: %s:%s", self._address[0], self._address[1])

    def send_packet(self, packet: dict) -> None:
        if self._socket is None:
            raise RuntimeError("UDP transport is not started")

        payload = json.dumps(packet, separators=(",", ":")).encode("utf-8")
        if self._trace:
            LOGGER.debug("UDP payload: %s", payload.decode("utf-8"))

        try:
            self._socket.sendto(payload, self._address)
        except BlockingIOError:
            LOGGER.debug("UDP send would block; dropping packet")
        except OSError as exc:
            LOGGER.warning("UDP send failed: %s", exc)

    def close(self) -> None:
        if self._socket is not None:
            self._socket.close()
            self._socket = None


class MockHeadtrackingSource:
    """Generates plausible 3DoF head rotation for hardware-free testing."""

    def __init__(self) -> None:
        self._start_time = time.perf_counter()

    def read_sample(self) -> TrackingSample:
        t = time.perf_counter() - self._start_time
        yaw = math.sin(t) * 45.0
        pitch = math.sin(t * 0.5) * 15.0
        roll = math.sin(t * 0.25) * 10.0
        quaternion = euler_degrees_to_quaternion(pitch=pitch, yaw=yaw, roll=roll).normalized()
        return TrackingSample(
            timestamp=time.time(),
            quaternion=quaternion,
            raw=quaternion,
            status="tracking",
        )


class BudsBluetoothHeadtrackingSource:
    """Placeholder for the phase-2 Galaxy Buds Pro reader.

    The Bluetooth implementation will be added after the Unity transport and
    camera pipeline are validated with mock data.
    """

    def __init__(self, mac_address: str) -> None:
        self.mac_address = mac_address

    def read_sample(self) -> TrackingSample:
        raise NotImplementedError("Real Galaxy Buds Pro Bluetooth reading is planned for phase 2")


class BridgeRunner:
    def __init__(
        self,
        source: MockHeadtrackingSource,
        transport: UdpJsonTransport,
        rate_limit: float,
        device_name: str,
        mac_address: str,
    ) -> None:
        self._source = source
        self._transport = transport
        self._rate_limit = max(1.0, rate_limit)
        self._device_name = device_name
        self._mac_address = mac_address
        self._stop_event = threading.Event()
        self._sequence = 0

    def stop(self) -> None:
        self._stop_event.set()

    def run(self) -> None:
        self._transport.start()
        self._send_status("connected")

        frame_seconds = 1.0 / self._rate_limit
        next_send = time.perf_counter()

        try:
            while not self._stop_event.is_set():
                now = time.perf_counter()
                if now < next_send:
                    time.sleep(min(next_send - now, 0.005))
                    continue

                next_send = now + frame_seconds
                try:
                    sample = self._source.read_sample()
                    self._send_tracking_sample(sample)
                except ValueError as exc:
                    self._send_error("INVALID_QUATERNION", str(exc))
                except Exception as exc:  # noqa: BLE001 - bridge should report and keep running.
                    self._send_error("SOURCE_READ_FAILED", str(exc))
                    LOGGER.exception("Source read failed")
                    time.sleep(0.5)
        finally:
            self._send_status("disconnected")
            self._transport.close()

    def _send_tracking_sample(self, sample: TrackingSample) -> None:
        quaternion = sample.quaternion.normalized()
        raw = sample.raw.normalized()
        packet = {
            "type": "buds_headtracking",
            "timestamp": sample.timestamp,
            "sequence": self._sequence,
            "quaternion": asdict(quaternion),
            "raw": asdict(raw),
            "status": sample.status,
        }
        self._transport.send_packet(packet)
        self._sequence += 1

    def _send_status(self, status: str) -> None:
        self._transport.send_packet(
            {
                "type": "buds_status",
                "timestamp": time.time(),
                "status": status,
                "device": self._device_name,
                "mac": self._mac_address,
            }
        )
        LOGGER.info("Status: %s", status)

    def _send_error(self, code: str, message: str) -> None:
        self._transport.send_packet(
            {
                "type": "buds_error",
                "timestamp": time.time(),
                "code": code,
                "message": message,
            }
        )
        LOGGER.warning("%s: %s", code, message)


def axis_angle_quaternion(axis: Tuple[float, float, float], degrees: float) -> Quaternion:
    radians = math.radians(degrees)
    half = radians * 0.5
    sin_half = math.sin(half)
    return Quaternion(axis[0] * sin_half, axis[1] * sin_half, axis[2] * sin_half, math.cos(half))


def multiply_quaternion(a: Quaternion, b: Quaternion) -> Quaternion:
    return Quaternion(
        x=a.w * b.x + a.x * b.w + a.y * b.z - a.z * b.y,
        y=a.w * b.y - a.x * b.z + a.y * b.w + a.z * b.x,
        z=a.w * b.z + a.x * b.y - a.y * b.x + a.z * b.w,
        w=a.w * b.w - a.x * b.x - a.y * b.y - a.z * b.z,
    )


def euler_degrees_to_quaternion(pitch: float, yaw: float, roll: float) -> Quaternion:
    """Compose yaw(Y), pitch(X), roll(Z) into an x/y/z/w quaternion."""

    yaw_q = axis_angle_quaternion((0.0, 1.0, 0.0), yaw)
    pitch_q = axis_angle_quaternion((1.0, 0.0, 0.0), pitch)
    roll_q = axis_angle_quaternion((0.0, 0.0, 1.0), roll)
    return multiply_quaternion(multiply_quaternion(yaw_q, pitch_q), roll_q)


def parse_args(argv: list[str]) -> argparse.Namespace:
    parser = argparse.ArgumentParser(description="BudsVR Simulator UDP headtracking bridge")
    parser.add_argument("--mac", default="", help="Galaxy Buds Pro MAC address. Used by the phase-2 Bluetooth reader.")
    parser.add_argument("--host", default="127.0.0.1", help="Unity receiver host. Default: 127.0.0.1")
    parser.add_argument("--port", type=int, default=7777, help="Unity receiver UDP port. Default: 7777")
    parser.add_argument("--protocol", choices=("udp", "websocket", "tcp"), default="udp", help="Transport protocol.")
    parser.add_argument("--rate-limit", type=float, default=90.0, help="Maximum send rate in Hz. Default: 90")
    parser.add_argument("--verbose", action="store_true", help="Enable debug logs.")
    parser.add_argument("--trace", action="store_true", help="Log every outgoing JSON packet.")
    parser.add_argument("--json", dest="json_packets", action="store_true", default=True, help="Send JSON UDP packets.")
    parser.add_argument("--binary", action="store_true", help="Reserved for a future low-latency binary protocol.")
    parser.add_argument("--reconnect", action="store_true", help="Reserved for phase-2 Bluetooth reconnect handling.")
    parser.add_argument("--mock", action="store_true", help="Generate mock sinusoidal headtracking data.")
    return parser.parse_args(argv)


def configure_logging(verbose: bool) -> None:
    level = logging.DEBUG if verbose else logging.INFO
    logging.basicConfig(format="%(asctime)s %(levelname)s %(message)s", level=level)


def main(argv: list[str]) -> int:
    args = parse_args(argv)
    configure_logging(args.verbose)

    if args.protocol != "udp":
        LOGGER.error("MVP supports UDP only. Requested protocol: %s", args.protocol)
        return 2
    if args.binary:
        LOGGER.error("Binary packet mode is reserved for a later phase. Use JSON for MVP.")
        return 2
    if args.port <= 0 or args.port > 65535:
        LOGGER.error("Invalid UDP port: %s", args.port)
        return 2

    if not args.mock:
        LOGGER.warning("MVP build contains the mock source only. Falling back to --mock data.")

    source = MockHeadtrackingSource()
    transport = UdpJsonTransport(args.host, args.port, trace=args.trace)
    runner = BridgeRunner(
        source=source,
        transport=transport,
        rate_limit=args.rate_limit,
        device_name="Mock Galaxy Buds Pro",
        mac_address=args.mac or "MOCK",
    )

    def handle_signal(signum: int, _frame: object) -> None:
        LOGGER.info("Received signal %s, shutting down...", signum)
        runner.stop()

    signal.signal(signal.SIGINT, handle_signal)
    signal.signal(signal.SIGTERM, handle_signal)

    LOGGER.info("Starting mock bridge at %.1f Hz -> %s:%s", args.rate_limit, args.host, args.port)
    runner.run()
    return 0


if __name__ == "__main__":
    raise SystemExit(main(sys.argv[1:]))
