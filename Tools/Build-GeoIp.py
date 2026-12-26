"""Convert the pinned DB-IP Country and ASN Lite CSVs to Mihomo's GeoIPList format.

All input addresses come from the attributed DB-IP snapshots, except PRIVATE,
which is an explicit local-use list. The output order and protobuf fields are
fixed so CI can verify a single SHA-256 across Python versions and platforms.
"""

import argparse
import csv
from collections import defaultdict
import gzip
from ipaddress import ip_address, ip_network, summarize_address_range
from pathlib import Path


# Local, shared, loopback, link-local, documentation, benchmark and multicast
# blocks used by GEOIP,PRIVATE. Do not rely on version-dependent is_private.
PRIVATE = (
    "0.0.0.0/8", "10.0.0.0/8", "100.64.0.0/10", "127.0.0.0/8",
    "169.254.0.0/16", "172.16.0.0/12", "192.0.0.0/24", "192.0.2.0/24",
    "192.168.0.0/16", "198.18.0.0/15", "198.51.100.0/24", "203.0.113.0/24",
    "224.0.0.0/4", "240.0.0.0/4", "::/128", "::1/128", "2001:db8::/32",
    "fc00::/7", "fe80::/10", "ff00::/8",
)


# Reviewed network operators in the same month's DB-IP ASN Lite snapshot.
# Deliberately exclude subscriber ISPs and generic hosting networks whose
# customers cannot be identified by ASN (for example, all of AWS for a CDN).
OPERATOR_ASNS = {
    b"CLOUDFLARE": {13335, 14789, 209242, 395747, 132892, 202623, 203898, 402542, 400095, 22061, 139242, 394536},
    b"FACEBOOK": {63293, 32934, 54115},
    b"FASTLY": {54113, 394192},
    b"GOOGLE": {396982, 15169, 43515, 394089, 36384, 36040, 36492, 395973, 36411,
                41264, 45566, 19527, 16550, 36383, 139070, 139190, 396178, 214611, 214609, 33715, 36385, 22577},
    b"NETFLIX": {2906, 40027, 55095},
    b"TELEGRAM": {62041, 62014, 211157, 59930, 44907},
    b"TWITTER": {13414, 35995, 63179},
}


def varint(number):
    result = bytearray()
    while number >= 128:
        result.append(0x80 | (number & 0x7f))
        number >>= 7
    result.append(number)
    return bytes(result)


def field(number, value):
    return bytes([(number << 3) | 2]) + varint(len(value)) + value


def encode_network(network):
    # GeoIP.cidr -> CIDR.ip (bytes), CIDR.prefix (uint32).
    return field(2, field(1, network.network_address.packed) + b"\x10" + varint(network.prefixlen))


def convert(source, asn_source, output):
    groups = defaultdict(bytearray)
    previous = {4: -1, 6: -1}
    with gzip.open(source, "rb") as data:
        for row in range(1, 2_000_002):
            line = data.readline(256)
            if not line:
                break
            if row > 2_000_000 or len(line) == 256:
                raise ValueError("DB-IP input exceeds its row or line limit")
            start, end, code = line.rstrip(b"\r\n").split(b",")
            first, last = ip_address(start.decode("ascii")), ip_address(end.decode("ascii"))
            if first.version != last.version or int(first) <= previous[first.version] or first > last:
                raise ValueError(f"Unordered DB-IP range at line {row}")
            if len(code) != 2 or not code.isalpha() or not code.isupper():
                raise ValueError(f"Invalid DB-IP country at line {row}")
            previous[first.version] = int(last)
            if code == b"ZZ":
                continue
            for network in summarize_address_range(first, last):
                groups[code].extend(encode_network(network))
    if len(groups) < 200 or min(previous.values()) < 0:
        raise ValueError("Incomplete DB-IP country list")
    by_asn = {str(asn): code for code, numbers in OPERATOR_ASNS.items() for asn in numbers}
    observed = set()
    with gzip.open(asn_source, "rt", encoding="utf-8", newline="") as data:
        for row, (start, end, asn, organization) in enumerate(csv.reader(data, strict=True), 1):
            if row > 2_000_000:
                raise ValueError("DB-IP ASN input exceeds the row limit")
            if asn not in by_asn:
                continue
            code = by_asn[asn]
            if not organization.upper().startswith(code.decode("ascii") + " ") and not organization.upper().startswith(code.decode("ascii") + ","):
                raise ValueError(f"Review operator change for AS{asn}")
            observed.add(asn)
            for network in summarize_address_range(ip_address(start), ip_address(end)):
                groups[code].extend(encode_network(network))
    if observed != by_asn.keys():
        raise ValueError("Review missing network operators in this ASN snapshot")
    for prefix in PRIVATE:
        groups[b"PRIVATE"].extend(encode_network(ip_network(prefix)))
    with output.open("xb") as target:
        for code in sorted(groups):
            target.write(field(1, field(1, code) + groups[code]))
    print(f"Built {len(groups)} GeoIP lists from DB-IP Country and ASN Lite and the local-use ranges.")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("source", type=Path)
    parser.add_argument("asn_source", type=Path)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    convert(args.source, args.asn_source, args.output)
