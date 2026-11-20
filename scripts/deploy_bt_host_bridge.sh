#!/usr/bin/env bash
# Deploy RFCOMM bridge to Proxmox BlueZ host and optionally start it.
set -euo pipefail
HOST="${BT_HOST_SSH:-root@192.168.178.108}"
REMOTE_DIR="${BT_HOST_DIR:-/opt/idrivesim}"
ADAPTER="${BT_ADAPTER:-C8:C9:A3:CB:37:96}"  # second BMW 38304 adapter by default
CHANNEL="${BT_CHANNEL:-6}"
TCP_PORT="${BT_TCP_PORT:-38306}"
PHONE_TCP_PORT="${BT_PHONE_TCP_PORT:-38307}"
ROOT="$(cd "$(dirname "$0")/.." && pwd)"

ssh -o BatchMode=yes -o ConnectTimeout=5 "$HOST" "mkdir -p '$REMOTE_DIR'"
scp -o BatchMode=yes "$ROOT/scripts/bt_host_rfcomm_bridge.py" "$HOST:$REMOTE_DIR/bt_host_rfcomm_bridge.py"
scp -o BatchMode=yes "$ROOT/scripts/bt_host_fake_phone.py" "$HOST:$REMOTE_DIR/bt_host_fake_phone.py"
ssh -o BatchMode=yes "$HOST" "chmod +x '$REMOTE_DIR/bt_host_rfcomm_bridge.py' '$REMOTE_DIR/bt_host_fake_phone.py'"

# systemd unit — phone-TCP (:38307) required for smoke_rfcomm_bcl.sh
ssh -o BatchMode=yes "$HOST" "cat > /etc/systemd/system/idrivesim-rfcomm-bridge.service" <<EOF
[Unit]
Description=iDriveSim RFCOMM TCP bridge
After=bluetooth.service
Wants=bluetooth.service

[Service]
Type=simple
ExecStart=/usr/bin/python3 $REMOTE_DIR/bt_host_rfcomm_bridge.py --adapter $ADAPTER --channel $CHANNEL --tcp-host 127.0.0.1 --tcp-port $TCP_PORT --phone-tcp-port $PHONE_TCP_PORT --sdp
Restart=on-failure
RestartSec=2

[Install]
WantedBy=multi-user.target
EOF

ssh -o BatchMode=yes "$HOST" "systemctl daemon-reload && systemctl enable --now idrivesim-rfcomm-bridge.service && systemctl --no-pager --full status idrivesim-rfcomm-bridge.service | head -30"
echo "Deployed. Local forward: ssh -N -L 127.0.0.1:${TCP_PORT}:127.0.0.1:${TCP_PORT} ${HOST}"
