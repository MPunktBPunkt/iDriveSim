#!/usr/bin/env bash
# Shared helpers for lab host (.108) — avoid `pkill -f PATTERN` when PATTERN
# appears in the remote SSH command line (kills the session itself).
# shellcheck shell=bash

BT_HOST_SSH="${BT_HOST_SSH:-root@192.168.178.108}"
BT_ADAPTER="${BT_ADAPTER:-C8:C9:A3:CB:37:96}"
BT_PHONE_ADAPTER="${BT_PHONE_ADAPTER:-C0:B8:83:34:F4:62}"
BT_CHANNEL="${BT_CHANNEL:-6}"
HU_ALIAS="${HU_ALIAS:-BMW 38304}"
HU_COD="${HU_COD:-0x340408}"

lab_ssh() {
  ssh -o BatchMode=yes -o ConnectTimeout=10 "$BT_HOST_SSH" "$@"
}

# Kill matching PIDs on host without matching the SSH wrapper cmdline.
lab_host_kill_matching() {
  local pattern="$1"
  lab_ssh "pgrep -af $(printf %q "$pattern") 2>/dev/null | grep -v 'pgrep\|bash -c\|ssh ' || true" >/dev/null
  lab_ssh "pids=\$(pgrep -f $(printf %q "$pattern") 2>/dev/null || true); if [ -n \"\$pids\" ]; then kill \$pids 2>/dev/null || true; fi; true"
}

lab_local_cleanup_listen() {
  pkill -f 'idrivesim listen --transport bluez' 2>/dev/null || true
  pkill -f 'ssh.*38306:127.0.0.1:38306' 2>/dev/null || true
  fuser -k 38306/tcp 2>/dev/null || true
  sleep 0.2
}

lab_ensure_idrivesim_roles() {
  # One BMW on .87; phone aliases elsewhere; CSR off; CoD pin on HU.
  # Do NOT restore idrivesim-csr.conf (second BMW).
  lab_ssh 'set -e
    mkdir -p /etc/systemd/system/bt-pair-agent.service.d /etc/systemd/system/bt-pair-agent.service.d.off
    if [ -f /etc/systemd/system/bt-pair-agent.service.d.off/idrivesim-hu.conf ]; then
      mv /etc/systemd/system/bt-pair-agent.service.d.off/idrivesim-hu.conf \
         /etc/systemd/system/bt-pair-agent.service.d/
    fi
    # keep csr drop-in off
    if [ -f /etc/systemd/system/bt-pair-agent.service.d/idrivesim-csr.conf ]; then
      mv /etc/systemd/system/bt-pair-agent.service.d/idrivesim-csr.conf \
         /etc/systemd/system/bt-pair-agent.service.d.off/
    fi
    systemctl daemon-reload
    # kill orphan pin loops by log file (safe)
    fuser -k /tmp/bcl_dummy/alias_pin_persist.log \
             /tmp/bcl_dummy/cod_pin_home.log \
             /tmp/bcl_dummy/phone87_hold.log 2>/dev/null || true
    # stop Dummy HU by PID pattern carefully
    pids=$(pgrep -f "bcl_dummy_hu_agent.py" 2>/dev/null || true)
    [ -n "$pids" ] && kill $pids 2>/dev/null || true
    # pair agent: restart with iDriveSim roles (manual — systemd unit may fail on down CSR)
    pids=$(pgrep -f "/opt/bt-analyzer/bt_pair_agent.py" 2>/dev/null || true)
    [ -n "$pids" ] && kill $pids 2>/dev/null || true
    sleep 0.3
    # map: hci0 PhoneUSB, hci1 .131 phone, hci2 .87 HU, hci3 CSR off
    busctl set-property org.bluez /org/bluez/hci1 org.bluez.Adapter1 Alias s "BT-Analyzer-Phone" || true
    busctl set-property org.bluez /org/bluez/hci2 org.bluez.Adapter1 Alias s "BMW 38304"
    busctl set-property org.bluez /org/bluez/hci2 org.bluez.Adapter1 Discoverable b true
    busctl set-property org.bluez /org/bluez/hci2 org.bluez.Adapter1 Pairable b true
    busctl set-property org.bluez /org/bluez/hci2 org.bluez.Adapter1 Powered b true
    busctl set-property org.bluez /org/bluez/hci3 org.bluez.Adapter1 Powered b false || true
    busctl set-property org.bluez /org/bluez/hci3 org.bluez.Adapter1 Alias s "Lab-CSR8510" || true
    hciconfig hci2 name "BMW 38304" class 0x340408 piscan || true
    nohup python3 /opt/bt-analyzer/bt_pair_agent.py \
      --adapter="C8:C9:A3:CB:37:96=car_audio:BMW 38304" \
      --adapter="C8:C9:A3:CB:7B:0A=phone:BT-Analyzer-Phone" \
      --adapter="00:1A:7D:DA:71:02=phone:Lab-CSR8510" \
      --adapter="C0:B8:83:34:F4:62=phone:BT-Analyzer-PhoneUSB" \
      >/tmp/idrivesim-pair-agent.log 2>&1 &
    systemctl restart idrivesim-rfcomm-bridge.service
    sleep 1
    # BlueZ/pipewire can flip CoD — re-pin after bridge start
    hciconfig hci2 class 0x340408 || true
    systemctl is-active idrivesim-rfcomm-bridge.service
    bluetoothctl list
    hciconfig hci2 class
  '
}

lab_stage_btaz_phone() {
  local src="${BTAZ_TOOLS:-$HOME/projects/bt-analyzer/tools}"
  lab_ssh 'mkdir -p /tmp/btaz-phone /tmp/btaz-phone-run'
  scp -q -o BatchMode=yes \
    "$src"/bcl_*.py "$src"/etch_*.py "$src"/sas_*.py \
    "$BT_HOST_SSH:/tmp/btaz-phone/"
}
