"""Windows-only loopback check. Requires Python cryptography and .NET Framework 4.8.
Uses an ephemeral test certificate, isolated ports, no hardware or real credentials.
"""
from datetime import datetime, timedelta, timezone
from pathlib import Path
import hmac
import os
import socket
import ssl
import struct
import subprocess
import tempfile
import threading
import zlib

from cryptography import x509
from cryptography.hazmat.primitives import hashes, serialization
from cryptography.hazmat.primitives.asymmetric import ec
from cryptography.x509.oid import NameOID

HERE = Path(__file__).resolve().parent
BRIDGE = HERE.parent / "windows" / "bridge"
ID = bytes.fromhex("001122334455")
KEY = os.urandom(32)
A, B = "127.0.0.1", "127.0.0.2"
NORMAL = struct.pack("<BBHhh", 4, 0, 416, 0, 0)
PRISM = struct.pack("<BBHhh", 7, 1, 416, -30, 11)
PATTERN = bytes([15]) + PRISM[1:]


def tls_context(tmp):
    key = ec.generate_private_key(ec.SECP256R1())
    name = x509.Name([x509.NameAttribute(NameOID.COMMON_NAME, "cat-pet")])
    now = datetime.now(timezone.utc)
    cert = (x509.CertificateBuilder().subject_name(name).issuer_name(name)
            .public_key(key.public_key()).serial_number(x509.random_serial_number())
            .not_valid_before(now - timedelta(minutes=5)).not_valid_after(now + timedelta(hours=1))
            .sign(key, hashes.SHA256()))
    pem = tmp / "test.pem"
    pem.write_bytes(key.private_bytes(serialization.Encoding.PEM, serialization.PrivateFormat.PKCS8,
                                      serialization.NoEncryption()) + cert.public_bytes(serialization.Encoding.PEM))
    tls = ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER)
    tls.load_cert_chain(pem)
    (tmp / "pairing.txt").write_text(cert.fingerprint(hashes.SHA256()).hex() + "\n" + KEY.hex() + "\n")
    return tls


def compile_test(tmp, port, udp):
    # Substitute loopback endpoints in disposable copies. Never broadcast test packets.
    src = (BRIDGE / "Discovery.cs").read_text(encoding="utf-8")
    src = src.replace("Port = 37422", f"Port = {udp}").replace(
        "target in Broadcasts()", 'target in new[] { IPAddress.Parse("127.0.0.2") }')
    assert "target in Broadcasts()" not in src and "127.0.0.2" in src
    (tmp / "Discovery.cs").write_text(src, encoding="utf-8")
    src = (BRIDGE / "Transport.cs").read_text(encoding="utf-8")
    (tmp / "Transport.cs").write_text(src.replace("address, 37421,", f"address, {port},"), encoding="utf-8")
    csc = Path(os.environ["SystemRoot"]) / "Microsoft.NET/Framework64/v4.0.30319/csc.exe"
    subprocess.run([csc, "/nologo", "/langversion:5", "/codepage:65001", "/r:System.Drawing.dll",
                    "/out:check.exe", "Discovery.cs", "Transport.cs", BRIDGE / "DisplayMode.cs",
                    BRIDGE / "Protocol.cs", HERE / "PrismSmoke.cs"], cwd=tmp, check=True)


def packet(conn):
    def read(n):
        buf = b""
        while len(buf) < n:
            block = conn.recv(n - len(buf))
            if not block:
                raise EOFError
            buf += block
        return buf
    magic, version, kind, reserved, size, crc = struct.unpack("<4sBBHII", read(16))
    assert magic == b"KCAT" and version == 1 and reserved == 0 and size <= 131072
    data = read(size)
    assert zlib.crc32(data) == crc
    return kind, data


def hello(listener, version, tls):
    raw, _ = listener.accept()
    raw.settimeout(8)
    conn = tls.wrap_socket(raw, server_side=True)
    assert packet(conn) == (5, b"")
    assert packet(conn) == (4, b"")
    assert packet(conn) == (0, KEY)
    conn.sendall(b"KCAT/" if version is None else f"KCAT/{version}\n".encode())
    return conn


def status(conn, saved, identity=ID):
    data = b"KV3\0" + saved + socket.inet_aton(conn.getsockname()[0]) + identity + b"\1\0"
    conn.sendall(data[:11])
    conn.sendall(data[11:] + struct.pack("<I", zlib.crc32(data)))


def discovery(udp):
    q, addr = udp.recvfrom(1024)
    assert len(q) == 52 and q[:4] == b"KCQ3" and hmac.digest(KEY, q[:20], "sha256") == q[20:]
    # Reject stale nonces, wrong identities, forged addresses and invalid signatures.
    for nonce, identity, ip, key in [(bytes(16), ID, B, KEY), (q[4:20], bytes(6), B, KEY),
                                      (q[4:20], ID, A, KEY), (q[4:20], ID, B, bytes(32)),
                                      (q[4:20], ID, B, KEY)]:
        data = b"KCR3" + nonce + identity + socket.inet_aton(ip)
        udp.sendto(data + hmac.digest(key, data, "sha256"), addr)


def feed_pipe(p, commands):
    picture = 0
    for line in p.stdout:
        fields = line.split()
        commands.append(fields)
        epoch = int(fields[1])
        if fields[0] == b"IDLE":
            # Even a late frame tagged with the idle epoch must be discarded.
            if picture:
                p.stdin.write(struct.pack("<II", 5, epoch) + bytes([255, 216, 88, 255, 217]))
        else:
            picture += 1
            for generation, value in [(epoch - 1, 99), (epoch, picture)]:
                p.stdin.write(struct.pack("<II", 5, generation) + bytes([255, 216, value, 255, 217]))
        p.stdin.flush()


def exercise(first, second, udp, tls):
    with hello(first, 3, tls) as conn:
        saved = NORMAL
        requests = [b"\0", b"\1" + PATTERN, b"\1" + PATTERN, b"\1" + PRISM, b"\3", b"\2" + PRISM]
        for seq, request in enumerate(requests):
            kind, data = packet(conn)
            while kind == 2:
                kind, data = packet(conn)
            assert (kind, data) == (6, request), (seq, kind, data)
            if seq == 5:
                saved = PRISM
            status(conn, saved)
            if seq in (0, 3, 4, 5):
                kind, data = packet(conn)
                while kind == 2:
                    kind, data = packet(conn)
                assert kind == (7 if seq in (3, 5) else 1) and data[2] == max(1, seq - 1), (seq, kind, data)
        assert packet(conn) == (2, b"")
    print("PASS  V3 handshake, idle pattern with heartbeat, live preview, cancel, save and epoch filtering")
    discovery(udp)
    with hello(second, None, tls):
        pass  # Simulate another network interruption in the middle of HELLO.
    discovery(udp)
    with hello(second, 3, tls) as conn:
        assert packet(conn) == (6, b"\0")
        status(conn, PRISM)
        polls = 0
        while True:
            kind, data = packet(conn)
            if kind == 7:
                assert data[2] == 5 and polls > 0
                break
            if kind == 6:
                assert data == b"\0"
                status(conn, PRISM)
                polls += 1
            else:
                assert kind == 2
    print("PASS  authenticated discovery, IP change, truncated HELLO, paused reconnect and resume")
    discovery(udp)
    with hello(second, 3, tls) as conn:
        assert packet(conn) == (6, b"\0")
        status(conn, PRISM, bytes(6))
        try:
            assert not conn.recv(1), "image sent to different device"
        except ConnectionResetError:
            pass
    print("PASS  different board rejected before any image")
    for version in (1, 2):
        with hello(first, version, tls) as conn:
            kind, _ = packet(conn)
            if kind == 2:
                kind, _ = packet(conn)
            assert kind == 1
            assert packet(conn) == (2, b"")
    print("PASS  legacy KCAT/1 and KCAT/2")


def main(capture):
    with tempfile.TemporaryDirectory() as work, socket.socket() as first, socket.socket() as second, \
            socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as udp:
        tmp = Path(work)
        first.bind((A, 0))
        port = first.getsockname()[1]
        second.bind((B, port))
        udp.bind((B, 0))
        first.listen()
        second.listen()
        for sock in (first, second, udp):
            sock.settimeout(12)
        compile_test(tmp, port, udp.getsockname()[1])
        tls = tls_context(tmp)
        with subprocess.Popen([tmp / "check.exe"], cwd=tmp, stdin=subprocess.PIPE, stdout=subprocess.PIPE,
                              env=dict(os.environ, PETLINK_PIPE_V3="1", PETLINK_CAPTURE=str(int(capture)))) as p:
            commands = []
            sender = threading.Thread(target=feed_pipe, args=(p, commands), daemon=True)
            sender.start()
            try:
                exercise(first, second, udp, tls)
                assert p.wait(8) == 0
            finally:
                if p.poll() is None:
                    p.kill()
                sender.join(3)
            expected = [b"IDLE", b"VIEW", b"IDLE", b"VIEW", b"VIEW", b"VIEW", b"IDLE",
                        b"VIEW", b"IDLE", b"VIEW", b"IDLE", b"VIEW", b"IDLE",
                        b"VIEW", b"VIEW", b"IDLE"]
            if not capture:
                expected = [op for op in expected if op == b"VIEW"]
            assert [fields[0] for fields in commands] == expected, commands
            for epoch, fields in enumerate(commands, 1):
                assert int(fields[1]) == epoch and len(fields) == (2 if fields[0] == b"IDLE" else 9)
            print("PASS  capture control" if capture else "PASS  original VIEW-only parent")


if __name__ == "__main__":
    main(True)
    main(False)
