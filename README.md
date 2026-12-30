# LegionGames Installers

Public installer bootstrappers for LegionGames clients. They install the
latest signed Moonlight and NetBird releases from `pkgs.legiongames.ru`.

## Layout

- `windows/LegionGamesSetup/` — C# WinForms bootstrapper source
  (`LegionGames-Setup.exe`). Builds with .NET Framework 4.8 `csc.exe` on the
  Jenkins `windows-msys2` agent (VM400) via `windows/build.ps1`.
- `linux/legiongames-setup.sh` — CLI installer for Linux x86_64 and arm64.
- `Jenkinsfile` — builds both installers and publishes them to
  `/pkgs/installer/{latest,stg/latest}` through the Jenkins controller.

## Security

- No private keys, tokens, passwords, or signing secrets are stored in this
  repository.
- Installers fetch manifests and artifacts over HTTPS from pkgs.legiongames.ru.
- Moonlight manifest signatures are verified with the public production update
  key; artifact SHA-256 and size are verified before installation.
- NetBird artifact SHA-256/size are verified against its manifest.

## Windows flow

Welcome (`Install` / `Exit`) → download/verify/install progress → finished
(`Launch` / `Exit`). NetBird is installed first, then Moonlight, both headlessly.

## Linux flow

CLI script: detects distro/arch, verifies manifests, installs prerequisites
(runtime, keyring, AppImage support), installs NetBird with sudo, installs
Moonlight AppImage per-user, adds `.desktop` and `legiongames://` handler,
exits without launching.
