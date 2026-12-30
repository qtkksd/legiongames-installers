pipeline {
  agent none
  options { timestamps(); disableConcurrentBuilds() }
  parameters {
    choice(name: 'CHANNEL', choices: ['prod', 'stg'],
           description: 'Destination installer channel under /pkgs/installer')
    string(name: 'VERSION', defaultValue: '1.0.0',
           description: 'Installer version label (semver)')
    booleanParam(name: 'DRY_RUN', defaultValue: false,
                 description: 'Build and validate only; do not publish to /pkgs/installer')
  }
  environment {
    INSTALLER_ROOT = '/pkgs/installer'
  }
  stages {
    stage('Validate Linux installer') {
      agent { label 'controller' }
      steps {
        checkout scm
        sh '''#!/bin/bash
set -euo pipefail
bash -n linux/legiongames-setup.sh
chmod 755 linux/legiongames-setup.sh
echo "Linux installer syntax OK"
'''
        archiveArtifacts artifacts: 'linux/legiongames-setup.sh', fingerprint: true
        stash name: 'linux-installer', includes: 'linux/legiongames-setup.sh'
      }
    }

    stage('Build Windows installer') {
      agent { label 'windows-msys2' }
      steps {
        checkout scm
        bat 'powershell -NoProfile -ExecutionPolicy Bypass -File windows\\build.ps1'
        archiveArtifacts artifacts: 'artifacts/windows/LegionGames-Setup.exe', fingerprint: true
        stash name: 'windows-installer', includes: 'artifacts/windows/LegionGames-Setup.exe'
      }
    }

    stage('Publish installer') {
      agent { label 'controller' }
      steps {
        checkout scm
        unstash 'linux-installer'
        unstash 'windows-installer'
        sh '''#!/bin/bash
set -euo pipefail
if [ "${CHANNEL}" = "prod" ]; then
  CHANNEL_ROOT="${INSTALLER_ROOT}"
else
  CHANNEL_ROOT="${INSTALLER_ROOT}/stg"
fi
WORK=$(mktemp -d "${WORKSPACE}/.installer-stage.XXXXXX")
cleanup() { rm -rf "$WORK"; }
trap cleanup EXIT
STAGE=$(mktemp -d "${CHANNEL_ROOT}/.tmp-v${VERSION}-b${BUILD_NUMBER}.XXXXXX" 2>/dev/null || true)
if [ -z "$STAGE" ]; then
  mkdir -p "$CHANNEL_ROOT"
  STAGE=$(mktemp -d "${CHANNEL_ROOT}/.tmp-v${VERSION}-b${BUILD_NUMBER}.XXXXXX")
fi
mkdir -p "$STAGE/windows" "$STAGE/linux"
cp artifacts/windows/LegionGames-Setup.exe "$STAGE/windows/LegionGames-Setup.exe"
cp linux/legiongames-setup.sh "$STAGE/linux/legiongames-setup.sh"
chmod 755 "$STAGE/windows/LegionGames-Setup.exe" "$STAGE/linux/legiongames-setup.sh"
WIN_SHA=$(sha256sum "$STAGE/windows/LegionGames-Setup.exe" | awk '{print $1}')
LIN_SHA=$(sha256sum "$STAGE/linux/legiongames-setup.sh" | awk '{print $1}')
WIN_SIZE=$(stat -c %s "$STAGE/windows/LegionGames-Setup.exe")
LIN_SIZE=$(stat -c %s "$STAGE/linux/legiongames-setup.sh")
python3 - "$STAGE/manifest.json" "$VERSION" "$BUILD_NUMBER" "$WIN_SHA" "$WIN_SIZE" "$LIN_SHA" "$LIN_SIZE" <<'PY'
import json, sys, time
path, version, build, win_sha, win_size, lin_sha, lin_size = sys.argv[1:8]
manifest = {
    "schema": 1,
    "version": version,
    "build": int(build),
    "released_at": time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime()),
    "urls": {
        "windows": "https://pkgs.legiongames.ru/installer/latest/windows/LegionGames-Setup.exe",
        "linux": "https://pkgs.legiongames.ru/installer/latest/linux/legiongames-setup.sh",
    },
    "assets": {
        "windows": {"url": "https://pkgs.legiongames.ru/installer/latest/windows/LegionGames-Setup.exe", "sha256": win_sha, "size": int(win_size)},
        "linux": {"url": "https://pkgs.legiongames.ru/installer/latest/linux/legiongames-setup.sh", "sha256": lin_sha, "size": int(lin_size)},
    },
}
open(path, "w", encoding="utf-8").write(json.dumps(manifest, indent=2) + "\\n")
PY
printf '%s\\n' "${VERSION}" > "$STAGE/version"
chmod -R a+rX "$STAGE"
if [ "${DRY_RUN:-false}" = "true" ]; then
  echo "DRY_RUN=true: staged installer at $STAGE (not moved)"
  rm -rf "$STAGE"
  exit 0
fi
DEST="${CHANNEL_ROOT}/v${VERSION}-b${BUILD_NUMBER}"
if [ -e "$DEST" ]; then
  echo "ERROR: destination already exists: $DEST" >&2
  rm -rf "$STAGE"
  exit 1
fi
mv -T "$STAGE" "$DEST"
ln -sfn "v${VERSION}-b${BUILD_NUMBER}" "${CHANNEL_ROOT}/.latest.tmp.$$"
mv -Tf "${CHANNEL_ROOT}/.latest.tmp.$$" "${CHANNEL_ROOT}/latest"
if [ "$CHANNEL" = "prod" ]; then CHANNEL_SUFFIX=""; else CHANNEL_SUFFIX="/stg"; fi
echo "Published installers:"
echo "Windows: https://pkgs.legiongames.ru/installer${CHANNEL_SUFFIX}/latest/windows/LegionGames-Setup.exe"
echo "Linux:   https://pkgs.legiongames.ru/installer${CHANNEL_SUFFIX}/latest/linux/legiongames-setup.sh"
'''
      }
    }
  }
}
