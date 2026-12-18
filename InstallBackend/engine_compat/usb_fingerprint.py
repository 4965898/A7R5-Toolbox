"""USB interface fingerprint check with USB 2.0 / USB 3.0 packet-size tolerance.

The stock A7R5 MSC interface and the post-authentication Senser interface keep
the same interface numbers, classes, endpoint addresses and endpoint order on
both link speeds.  USB 3.0 changes only the bulk endpoint ``wMaxPacketSize``
from 512 to 1024.  The static profile records 512, so the original exact JSON
comparison rejects a perfectly valid USB 3 connection with
``ValueError('接口指纹不符，不换端点')``.

Only that one field may differ.  Everything else, including PID, bus/ports,
interface number/alternate/class/subclass/protocol, endpoint addresses/
attributes/order/interval and the endpoint count, remains an exact match.
"""
import json

ALLOWED_MAX_PACKET = frozenset({512, 1024})


def _endpoint_matches(observed, expected):
    if not isinstance(observed, dict) or not isinstance(expected, dict):
        return False
    if set(observed) != set(expected):
        return False
    for key in expected:
        if key == "max_packet":
            continue
        if observed[key] != expected[key]:
            return False
    return (observed.get("max_packet") in ALLOWED_MAX_PACKET
            and expected.get("max_packet") in ALLOWED_MAX_PACKET)


def fingerprints_match(observed, expected):
    """True for an exact match, or a match differing only in max_packet 512/1024."""
    if observed == expected:
        return True
    if not isinstance(observed, dict) or not isinstance(expected, dict):
        return False
    if set(observed) != set(expected):
        return False
    for key in expected:
        if key == "endpoints":
            continue
        if observed[key] != expected[key]:
            return False
    left, right = observed.get("endpoints"), expected.get("endpoints")
    if not isinstance(left, list) or not isinstance(right, list) or len(left) != len(right):
        return False
    return all(_endpoint_matches(a, b) for a, b in zip(left, right))


def interface_checked(self, device, interface):
    raw = dict(pid=int(device.idProduct), bus=device.bus, ports=list(device.port_numbers or ()),
               number=int(interface.bInterfaceNumber), alternate=int(interface.bAlternateSetting),
               interface_class=int(interface.bInterfaceClass), subclass=int(interface.bInterfaceSubClass),
               protocol=int(interface.bInterfaceProtocol),
               endpoints=[dict(address=int(e.bEndpointAddress), attributes=int(e.bmAttributes),
                               max_packet=int(e.wMaxPacketSize), interval=int(e.bInterval))
                          for e in interface])
    self.interfaces_seen += 1
    if self.output is None:
        raise ValueError('缺少输出目录')
    (self.output / f'interface-{self.interfaces_seen}.json').write_text(json.dumps(raw, indent=2))
    expected = self.config['interfaces'].get(f'interface-{self.interfaces_seen}.json')
    if not fingerprints_match(raw, expected):
        raise ValueError('接口指纹不符，不换端点；observed=' + json.dumps(raw, sort_keys=True)
                         + '；expected=' + json.dumps(expected, sort_keys=True))
    (self.output / f'endpoints-{self.interfaces_seen}.json').write_text(
        json.dumps(dict(incoming=129, outgoing=2, rule='fixed_first_bulk_no_fallback')))
