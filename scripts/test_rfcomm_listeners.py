import unittest
from unittest.mock import MagicMock, patch

import bt_host_rfcomm_bridge as bridge


class ListenerTests(unittest.TestCase):
    def listeners(self, primary, fallback, busy=False):
        sockets = [MagicMock(), MagicMock()]
        if busy:
            sockets[0].bind.side_effect = OSError("SPP owns primary")
        with patch.object(bridge, "log"), patch.multiple(
            bridge.socket, AF_BLUETOOTH=31, BTPROTO_RFCOMM=3, create=True
        ), patch.object(bridge.socket, "socket", side_effect=sockets):
            active = list(bridge.rfcomm_listeners("lab", primary, fallback))
        if busy:
            sockets[0].close.assert_called_once()
        return [(sock.bind.call_args.args[0][1], kind) for sock, kind in active]

    def test_default_and_explicit_primary(self):
        self.assertEqual([(6, "rfcomm")], self.listeners(6, False))
        self.assertEqual([(10, "rfcomm")], self.listeners(10, True))

    def test_optional_listener_is_independent_from_profile_manager(self):
        self.assertEqual([(6, "rfcomm"), (10, "rfcomm-10")], self.listeners(6, True))
        self.assertEqual([(10, "rfcomm-10")], self.listeners(6, True, busy=True))
