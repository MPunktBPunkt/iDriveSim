# Environment Inventory — iDriveSim

**Date / time:** 2026-11-18T14:30:15+01:00 (inventory start) · updated during Phase 0  
**Inventory scope:** non-destructive read-only probes + user-local .NET SDK install  
**Secrets:** none stored in this file (tokens, passwords, private keys, full BDADDRs omitted/redacted)

---

## Host / container / VM identity

| Field | Value |
|-------|-------|
| Hostname | `DebianCursor` / `DebianCursor.Lenovo` |
| Virt type | **LXC** (`systemd-detect-virt` → `lxc`) |
| Disk hint | `/dev/mapper/pve-vm--100--disk--0` → Proxmox **CT 100** (inferred) |
| User | `martin` (uid 1000); groups: disk, dialout, sudo, users |
| sudo | Available but **password required** (non-interactive root installs blocked) |
| CPU | AMD Ryzen 3 PRO 3200GE · 4 vCPU visible |
| RAM | 4.0 GiB · ~2.5 GiB available |
| Root FS | 32 GiB · ~68% used · ~9.7 GiB free |
| IP (LAN) | `192.168.178.187/24` on `eth0` |
| Working directory | `/home/martin/projects/idrivesim` |

---

## Debian / kernel

| Field | Value |
|-------|-------|
| OS | Debian GNU/Linux **13 (trixie)** · 13.6 |
| Kernel | `7.0.14-14-pve` (Proxmox kernel) · x86_64 |
| Arch / RID | `linux-x64` |

---

## .NET

| Field | Value |
|-------|-------|
| Pre-inventory | **not installed** system-wide |
| Installed for MVP | User-local **.NET SDK 8.0.428** at `~/.dotnet` (official `dotnet-install.sh`) |
| Runtimes | `Microsoft.NETCore.App 8.0.34`, `Microsoft.AspNetCore.App 8.0.34` |
| PATH | Added to `~/.bashrc` (`DOTNET_ROOT`, `PATH`) |
| Debian apt `dotnet*` | Not present in default apt indexes at inventory time |

---

## Proxmox

| Field | Value |
|-------|-------|
| Local PVE CLI (`pveversion`, `pct`, `qm`, `pvesh`) | **Not available** inside this LXC |
| `/etc/pve` | Not mounted |
| HTTPS `:8006` probes (gateway / common LAN IPs) | **Not reachable** from this container (connect fail) |
| Cluster / node names | **UNKNOWN** from this environment (no API/SSH inventory without further access) |
| Inferred | This container is CT **100** on a Proxmox host named/associated with `Lenovo` |
| Existing guest resources | **Not enumerated** — no non-destructive PVE API/SSH path confirmed |
| Inventory decision | **Do not create/modify Proxmox VMs/CTs/bridges/storage** until host access is available. Prefer this Debian LXC for MVP software. |

---

## Local repositories (under `/home/martin/projects/`)

| Directory | Role for iDriveSim |
|-----------|-------------------|
| `bt-analyzer` | Bluetooth/HCI/BCL measurement & lab dummy HU (sibling) |
| `hu-probe` | HU USB/MSC + Connected-App probing (sibling) |
| `technology-audit` | Evidence KB / claims taxonomy (sibling) |
| `idrivesim` | **This project** (new; empty at inventory start) |
| Also present | `pidrive`, `usb-analyzer`, `esphub`, `rfmonitor`, `proxmox-rescue`, … (out of MVP scope unless cited) |

GitHub account used: `MPunktBPunkt` (`gh` authenticated; scopes include `repo`, `workflow`).

---

## Tooling checklist

| Tool | Status |
|------|--------|
| git | 2.47.3 · OK |
| gh | 2.46.0 · authenticated |
| dotnet | 8.0.428 · user-local OK |
| docker / podman | **Not installed** |
| systemd | Present (`systemctl`); container init |
| bluetoothctl / btmgmt / btmon | **Not installed** |
| sdptool / rfcomm CLI | **Not installed** |
| tcpdump | **Not installed** |
| jq | OK |
| yq | **Not found** |
| python3 | 3.13.5 · OK |
| node | v24.20.0 · OK |
| curl | OK |

---

## Bluetooth / BlueZ

| Observation | Detail |
|-------------|--------|
| USB BT adapter | `8087:0025` Intel Wireless-AC **9260** Bluetooth (Bus 002) |
| HCI sysfs | `hci0` → USB path `…/usb2/2-3/2-3.4/…` |
| Virtual HCI | `hci1`, `hci2` present (vhci) |
| Kernel modules | `bluetooth`, `btusb`, `rfcomm`, `hci_vhci`, Intel stack loaded |
| BlueZ userspace | **Not installed** (`bluetooth.service` missing; no `bluetoothctl`) |
| `/dev/hci*` | Not exposed as char devices in this namespace |
| Python `AF_BLUETOOTH` / `BTPROTO_RFCOMM` | Constants available in Python |
| CAP_NET_RAW / ping | Restricted (`ping: Operation not permitted`) |
| Host adapter usage | Intel 9260 appears **host-passthrough into this LXC**; ownership shared with lab processes |
| Lab activity | Existing Python monitors/lab controllers already bound to ports (e.g. 8080/8081/9100/9123/9750/9751) |
| RFCOMM readiness | Kernel RFCOMM present; **userspace BlueZ + D-Bus SDP stack missing** until packages installed with root |

### Recommended MVP target environment

1. **Primary (now):** this Debian LXC for Core, BCL, In-Memory/Replay, WebUI, unit/integration tests, docs, CI.  
2. **BlueZ hardware path:** install `bluez` / `libbluetooth-dev` **in an isolated way** when sudo is available; prefer a **dedicated USB BT dongle** exclusive to iDriveSim rather than the shared Intel 9260.  
3. **Dedicated VM:** only if LXC capabilities/D-Bus/HCI access prove insufficient — **do not create** until Proxmox API/SSH inventory exists.

---

## Network / firewall observations

| Item | Note |
|------|------|
| Default route | via `192.168.178.1` |
| Listening services (sample) | SSH `:22`; lab Python/HU ports `8080/8081/8088/9100/9123/9750/9751`; adb `127.0.0.1:5037` |
| Firewall tools | `iptables`/`nft` not usable/visible as unprivileged inventory |
| iDriveSim ports | Choose **non-conflicting** HTTP (recommend `5099` or `8787`) — avoid 8080/8081/8088 |

---

## Risks and constraints

1. **No Proxmox control plane** from this shell → cannot safely allocate new VM/CT IDs.  
2. **No passwordless sudo** → cannot install BlueZ packages or bind privileged BT resources without operator.  
3. **Shared HCI0** — using host Intel adapter risks interfering with existing bt-analyzer / phone lab sessions.  
4. **Disk ~9.7 GiB free** — keep artifacts lean; avoid large unredacted capture imports.  
5. **Privacy** — sibling repos contain field dumps; import only **sanitized** fixtures.  
6. **License** — `hu-probe` has no LICENSE file (UNKNOWN); do not blindly copy code.

---

## Phase 0 conclusion

| Capability | Ready for MVP? |
|------------|----------------|
| GitHub private repo create/push | **Yes** |
| .NET 8 build/test | **Yes** (user-local) |
| In-Memory / Replay / WebUI | **Yes** on this LXC |
| BlueZ RFCOMM/SDP live | **Partial** — kernel/HCI visible; BlueZ userspace missing; shared adapter risk |
| New Proxmox VM | **Blocked** pending host inventory |

**Decision:** Develop and run the software MVP here; document BlueZ/Proxmox follow-ups; do not mutate existing Proxmox resources.


---

## Operator updates (2026-11-18 evening)

- **No new Proxmox VM** was created (host API unavailable). Work continues on existing LXC `DebianCursor`.
- **IPv4:** `192.168.178.187/24`
- **Planned iDriveSim HTTP port:** `38304` (UI deferred pending HU photos)
- USB BT adapter + UART devices remain visible; BlueZ userspace still not installed.


### BlueZ follow-up (sudo session)

- Installed in LXC: `bluez`, `bluez-tools`, `libbluetooth-dev` (userspace only).
- Local `bluetooth.service` **masked** — mgmt interface unavailable in unprivileged LXC (`EAFNOSUPPORT`).
- Working path: SSH bridge to Proxmox `192.168.178.108`, service `idrivesim-rfcomm-bridge` on adapter `C8:C9:A3:CB:37:96` ch 6 → TCP `127.0.0.1:38306`.
