#!/usr/bin/env bash
# LegionGames Linux installer: Moonlight + NetBird (CLI, headless install).
set -euo pipefail

PKGS_BASE="${LG_PKGS_BASE:-https://pkgs.legiongames.ru}"
MOONLIGHT_MANIFEST="${PKGS_BASE}/moonlight/latest/manifest.json"
NETBIRD_MANIFEST="${PKGS_BASE}/netbird/latest/manifest.json"

log() { printf '[legiongames-setup] %s\n' "$*"; }
die() { printf '[legiongames-setup] ERROR: %s\n' "$*" >&2; exit 1; }

if [ "$(id -u)" -ne 0 ]; then
    command -v sudo >/dev/null 2>&1 || die "sudo is required to install NetBird"
    log "Requesting sudo privileges for package installation..."
    sudo -v || die "sudo authentication failed"
fi

TMP="$(mktemp -d "${TMPDIR:-/tmp}/legiongames-setup.XXXXXX")"
chmod 700 "$TMP"
cleanup() { rm -rf "$TMP"; }
trap cleanup EXIT

OS_ID=""; OS_LIKE=""
if [ -r /etc/os-release ]; then
    # shellcheck disable=SC1091
    . /etc/os-release
    OS_ID="${ID:-}"; OS_LIKE="${ID_LIKE:-}"
fi
PM=""
for candidate in apt-get dnf pacman zypper; do
    if command -v "$candidate" >/dev/null 2>&1; then PM="$candidate"; break; fi
done
SUDO=""
if [ "$(id -u)" -ne 0 ]; then SUDO="sudo"; fi

pkg_refresh() {
    case "$PM" in
        apt-get) $SUDO env DEBIAN_FRONTEND=noninteractive apt-get update -y >/dev/null ;;
        dnf) $SUDO dnf makecache -y >/dev/null 2>&1 || true ;;
        pacman) $SUDO pacman -Sy --noconfirm >/dev/null 2>&1 || true ;;
        zypper) $SUDO zypper --non-interactive refresh >/dev/null 2>&1 || true ;;
    esac
}

pkg_install_one() {
    local pkg="$1"
    case "$PM" in
        apt-get) $SUDO env DEBIAN_FRONTEND=noninteractive apt-get install -y --no-install-recommends "$pkg" >/dev/null ;;
        dnf) $SUDO dnf install -y "$pkg" >/dev/null ;;
        pacman) $SUDO pacman -S --noconfirm --needed "$pkg" >/dev/null ;;
        zypper) $SUDO zypper --non-interactive install -y "$pkg" >/dev/null ;;
        *) return 1 ;;
    esac
}

ensure_pkg() {
    local pkg="$1"
    [ -n "$PM" ] || return 1
    pkg_install_one "$pkg" || true
}

# Base tools required to fetch and verify manifests.
pkg_refresh
for cmd in curl openssl python3 sha256sum; do
    if ! command -v "$cmd" >/dev/null 2>&1; then
        case "$cmd" in
            curl) ensure_pkg curl ;;
            openssl) ensure_pkg openssl ;;
            python3) ensure_pkg python3 ;;
            sha256sum) ensure_pkg coreutils ;;
        esac
    fi
done
for cmd in curl openssl python3 sha256sum; do
    command -v "$cmd" >/dev/null 2>&1 || die "required tool '$cmd' is unavailable"
done

# Install runtime helpers for Moonlight AppImage + secret service.
if [ "$PM" = "apt-get" ]; then
    for p in ca-certificates libsecret-1-0 gnome-keyring libfuse2 libnss3 \
        libgl1 libegl1 libxkbcommon-x11-0 libxcb-cursor0 libxcb-xinerama0; do
        ensure_pkg "$p"
    done
elif [ "$PM" = "dnf" ]; then
    for p in ca-certificates libsecret gnome-keyring fuse-libs \
        mesa-libGL mesa-libEGL libxkbcommon-x11 xcb-util-cursor libxcb; do
        ensure_pkg "$p"
    done
elif [ "$PM" = "pacman" ]; then
    for p in ca-certificates libsecret gnome-keyring fuse2 \
        mesa libxkbcommon-x11 xcb-util-cursor libxcb; do
        ensure_pkg "$p"
    done
fi

cat > "$TMP/moonlight-ed.pem" <<'MOONLIGHT_ED_PEM'
-----BEGIN PUBLIC KEY-----
MCowBQYDK2VwAyEAzr2KN1nCBLzaiTscSyI7jcl4wz9NLBqF1On9u1IQKX0=
-----END PUBLIC KEY-----
MOONLIGHT_ED_PEM
cat > "$TMP/moonlight-rsa.pem" <<'MOONLIGHT_RSA_PEM'
-----BEGIN PUBLIC KEY-----
MIICIjANBgkqhkiG9w0BAQEFAAOCAg8AMIICCgKCAgEAvl6gBS9N9QV2Ub0rZorl
vZcNeO7HC6zU39kOCsJ2q+0PfPeCP1/hGIofOJUjwqs8wifJa3UPLhclk83SLIX+
AI5Oq7su7fUpY87iePZ/U7T131Nc4PDESy2YQeVLmHZ9Qdx5xj3sYPcud5aSq6fC
9G7sB9Wt42IQNcNAWMHgCVxfxH/FUtGyKP9E8vqAdnSYYQG/bzN56CTN4/5wp3PN
fptoBA+PRRISvJTurim/Sisc6+aeBR8DXgUFPAKasL8n5ICJDnrL25MHyS4oGZ08
po15vBsuJLPevVtbZE2NuSvgDfAlUrbKx2j9NuP0AJNNqPNIsN+OpcXdCv9mvaZR
UaBu5ol2vqXWR5huEIyLL36jphQLuBYoGPCvIk1YOGvXHD4hk8fwvyt4AtXTc/X2
FGHfa5Z6LueUrd9FSfQK5mNjtdQDByB/qhwB0U8zmPBf+Mws16K7J143gCOHbg5I
8gORv8i18nKMgZ9NoGh8jbM34oz2lNIAVANsC4h7iXjtuicjK4Y/M23LZFOGZxxu
9DTmOr1sE44DPoUP/mUYv3UCkvaZ0KLPNRSAXImfCnMDM+jFHbOxLMKWjRq4tlji
YcyQS/3+XlpsrQ4Nxcwt87qX5Nr/o/CKr4e4UX2m7iC7Vbp/JOhxFe5jBti/+lXe
mZXDGWnQNH85X4ioLWlIfCsCAwEAAQ==
-----END PUBLIC KEY-----
MOONLIGHT_RSA_PEM

log "Downloading manifests..."
curl -fsSL --retry 3 --connect-timeout 15 "$MOONLIGHT_MANIFEST" -o "$TMP/moonlight-manifest.json" || die "cannot download Moonlight manifest"
curl -fsSL --retry 3 --connect-timeout 15 "$NETBIRD_MANIFEST" -o "$TMP/netbird-manifest.json" || die "cannot download NetBird manifest"

log "Verifying Moonlight manifest signature..."
python3 - "$TMP/moonlight-manifest.json" "$TMP/moonlight-ed.pem" "$TMP/moonlight-rsa.pem" "$TMP" <<'PYVERIFY'
import base64, json, subprocess, sys
from pathlib import Path
manifest_path, ed_path, rsa_path, tmp = sys.argv[1:5]
manifest = json.loads(Path(manifest_path).read_text(encoding="utf-8"))
if manifest.get("schema") != 2 or manifest.get("channel") != "stable":
    raise SystemExit("unexpected Moonlight manifest schema/channel")
signatures = manifest.get("signatures") or []
by_alg = {s.get("alg"): s for s in signatures if isinstance(s, dict)}
def decode(s):
    s = s.replace("-", "+").replace("_", "/")
    s += "=" * ((4 - len(s) % 4) % 4)
    return base64.b64decode(s)
unsigned = {k: v for k, v in manifest.items() if k != "signatures"}
msg = json.dumps(unsigned, sort_keys=True, separators=(",", ":"), ensure_ascii=False).encode("utf-8")
msg_path = Path(tmp) / "manifest-canonical.json"
msg_path.write_bytes(msg)
for alg, key_file, mode in (("ed25519", ed_path, "ed"), ("rsa-pss-sha256", rsa_path, "rsa")):
    sig = by_alg.get(alg)
    if not sig or not sig.get("signature"):
        raise SystemExit("missing signature: " + alg)
    sig_path = Path(tmp) / (alg + ".sig")
    sig_path.write_bytes(decode(sig["signature"]))
    if mode == "ed":
        cmd = ["openssl", "pkeyutl", "-verify", "-pubin", "-inkey", key_file,
               "-rawin", "-in", str(msg_path), "-sigfile", str(sig_path)]
    else:
        cmd = ["openssl", "dgst", "-sha256", "-verify", key_file, "-signature", str(sig_path),
               "-sigopt", "rsa_padding_mode:pss", "-sigopt", "rsa_pss_saltlen:digest", str(msg_path)]
    res = subprocess.run(cmd, capture_output=True, text=True)
    if res.returncode != 0:
        raise SystemExit("signature verification failed for " + alg + ": " + (res.stderr or res.stdout).strip())
print("Moonlight manifest signatures OK")
PYVERIFY

ARCH="$(uname -m)"
case "$ARCH" in
    x86_64|amd64) ARCH_NB="amd64"; ML_KEY="linux" ;;
    aarch64|arm64) ARCH_NB="arm64"; ML_KEY="linux_arm64" ;;
    *) die "unsupported architecture: $ARCH" ;;
esac
case "$PM" in
    apt-get) NB_KEY="linux_${ARCH_NB}_deb"; NB_EXT="deb" ;;
    dnf) NB_KEY="linux_${ARCH_NB}_rpm"; NB_EXT="rpm" ;;
    *) NB_KEY="linux_${ARCH_NB}_bin"; NB_EXT="bin" ;;
esac

python3 - "$TMP/moonlight-manifest.json" "$TMP/netbird-manifest.json" "$TMP/selection.env" "$ML_KEY" "$NB_KEY" <<'PYSELECT'
import json, sys
from pathlib import Path
ml_path, nb_path, out_path, ml_key, nb_key = sys.argv[1:6]
ml = json.loads(Path(ml_path).read_text(encoding="utf-8"))
nb = json.loads(Path(nb_path).read_text(encoding="utf-8"))
def pick(m, key, label):
    a = (m.get("assets") or {}).get(key)
    if not isinstance(a, dict) or not a.get("url") or not a.get("sha256"):
        raise SystemExit("missing asset %s in %s manifest" % (key, label))
    return a
ml_a = pick(ml, ml_key, "Moonlight")
nb_a = pick(nb, nb_key, "NetBird")
lines = [
    "MOONLIGHT_VERSION=%r" % str(ml.get("version", "")),
    "MOONLIGHT_URL=%r" % str(ml_a["url"]),
    "MOONLIGHT_SHA=%r" % str(ml_a["sha256"]).lower(),
    "MOONLIGHT_SIZE=%r" % str(ml_a.get("size", "")),
    "NETBIRD_VERSION=%r" % str(nb.get("version", "")),
    "NETBIRD_URL=%r" % str(nb_a["url"]),
    "NETBIRD_SHA=%r" % str(nb_a["sha256"]).lower(),
    "NETBIRD_SIZE=%r" % str(nb_a.get("size", "")),
]
Path(out_path).write_text("\n".join(lines) + "\n", encoding="utf-8")
PYSELECT
# shellcheck disable=SC1090
. "$TMP/selection.env"
[ -n "$MOONLIGHT_URL" ] && [ -n "$NETBIRD_URL" ] || die "manifest selection failed"

download_verify() {
    local url="$1" sha="$2" size="$3" out="$4" label="$5"
    log "Downloading $label..."
    curl -fsSL --retry 3 --connect-timeout 20 "$url" -o "$out" || die "download failed: $url"
    local actual
    actual="$(sha256sum "$out" | awk '{print $1}')"
    [ "$actual" = "$sha" ] || die "$label SHA-256 mismatch"
    if [ -n "$size" ]; then
        local got
        got="$(stat -c %s "$out")"
        [ "$got" = "$size" ] || die "$label size mismatch ($got != $size)"
    fi
}
download_verify "$NETBIRD_URL" "$NETBIRD_SHA" "$NETBIRD_SIZE" "$TMP/netbird.$NB_EXT" "NetBird $NETBIRD_VERSION"
download_verify "$MOONLIGHT_URL" "$MOONLIGHT_SHA" "$MOONLIGHT_SIZE" "$TMP/Moonlight.AppImage" "Moonlight $MOONLIGHT_VERSION"

log "Installing NetBird $NETBIRD_VERSION..."
if [ "$NB_KEY" = "linux_${ARCH_NB}_deb" ]; then
    $SUDO env DEBIAN_FRONTEND=noninteractive apt-get install -y "$TMP/netbird.deb" >/dev/null
elif [ "$NB_KEY" = "linux_${ARCH_NB}_rpm" ]; then
    $SUDO dnf install -y "$TMP/netbird.rpm" >/dev/null
else
    $SUDO install -m 0755 "$TMP/netbird.bin" /usr/bin/netbird
    if [ ! -f /etc/systemd/system/netbird.service ]; then
        $SUDO tee /etc/systemd/system/netbird.service >/dev/null <<'UNIT'
[Unit]
Description=NetBird mesh network client
After=network.target syslog.target

[Service]
ExecStart=/usr/bin/netbird "service" "run" --log-level info --daemon-addr unix:///var/run/netbird.sock --log-file /var/log/netbird/client.log
Restart=always
RestartSec=10

[Install]
WantedBy=multi-user.target
UNIT
        $SUDO systemctl daemon-reload
    fi
fi
$SUDO systemctl enable --now netbird >/dev/null 2>&1 || true
netbird version | head -2 || true
systemctl is-active netbird >/dev/null 2>&1 || die "NetBird service is not active"

# Best-effort startup of the desktop secret service (needed by Moonlight vault).
if ! busctl --user list 2>/dev/null | grep -q 'org.freedesktop.secrets'; then
    if command -v gnome-keyring-daemon >/dev/null 2>&1; then
        eval "$(gnome-keyring-daemon --start --components=secrets 2>/dev/null || true)" || true
    fi
fi
if command -v busctl >/dev/null 2>&1 && busctl --user list 2>/dev/null | grep -q 'org.freedesktop.secrets'; then
    log "Secret Service is available"
else
    log "WARNING: Secret Service (org.freedesktop.secrets) is not available in this session; Moonlight may ask for keyring on first launch."
fi

TARGET_USER="${SUDO_USER:-${USER:-$(id -un)}}"
TARGET_HOME="$(getent passwd "$TARGET_USER" 2>/dev/null | cut -d: -f6 || true)"
[ -n "$TARGET_HOME" ] || TARGET_HOME="$HOME"
APP_DIR="$TARGET_HOME/.local/bin"
DESKTOP_DIR="$TARGET_HOME/.local/share/applications"
$SUDO install -d -m 755 -o "$TARGET_USER" -g "$(id -gn "$TARGET_USER")" "$APP_DIR" "$DESKTOP_DIR"
$SUDO install -m 755 -o "$TARGET_USER" -g "$(id -gn "$TARGET_USER")" "$TMP/Moonlight.AppImage" "$APP_DIR/Moonlight.AppImage"
cat > "$TMP/moonlight.desktop" <<DESKTOP
[Desktop Entry]
Type=Application
Name=Moonlight
Comment=LegionGames Moonlight
Exec="$APP_DIR/Moonlight.AppImage" %U
Icon=applications-games
Terminal=false
Categories=Game;
MimeType=x-scheme-handler/legiongames;
DESKTOP
$SUDO install -m 644 -o "$TARGET_USER" -g "$(id -gn "$TARGET_USER")" "$TMP/moonlight.desktop" "$DESKTOP_DIR/legiongames-moonlight.desktop"
if command -v update-desktop-database >/dev/null 2>&1; then
    update-desktop-database "$DESKTOP_DIR" >/dev/null 2>&1 || true
fi
if command -v xdg-mime >/dev/null 2>&1; then
    if [ "$TARGET_USER" = "root" ] || [ "$(id -u)" -ne 0 ]; then
        HOME="$TARGET_HOME" xdg-mime default legiongames-moonlight.desktop x-scheme-handler/legiongames >/dev/null 2>&1 || true
    elif command -v sudo >/dev/null 2>&1; then
        sudo -u "$TARGET_USER" env HOME="$TARGET_HOME" xdg-mime default legiongames-moonlight.desktop x-scheme-handler/legiongames >/dev/null 2>&1 || true
    elif command -v runuser >/dev/null 2>&1; then
        runuser -u "$TARGET_USER" -- env HOME="$TARGET_HOME" xdg-mime default legiongames-moonlight.desktop x-scheme-handler/legiongames >/dev/null 2>&1 || true
    fi
fi

log "Готово."
log "Moonlight ${MOONLIGHT_VERSION}: $APP_DIR/Moonlight.AppImage"
log "NetBird ${NETBIRD_VERSION}: $(netbird version 2>/dev/null | head -1 || true)"
