# Security policy

## Supported versions

Only the newest release of the Aion DPS client is supported with security fixes. The program updates itself, so please update to the latest version
before reporting. The website and the server (aiondps.com) always run the current state of this repository.

## Reporting a vulnerability

Please do **not** open a public issue for a security problem. Report it privately in one of these ways:

1. **GitHub Security Advisory:** on the repository page choose *Security* > *Report a vulnerability*
   (https://github.com/SkeeveAN/Aion-DPS-Meter/security/advisories/new).
2. **E-mail:** security@aiondps.com

Please include what you found, how to reproduce it (version, steps, a sample request if it concerns the server) and what you think the impact is.
Do not include other people's personal data; a description is enough.

You get an answer within a few days. The project is run by one person in spare time, so a fix can take longer; you will be told where it stands.
When the fix is released, the report is published as an advisory and, if you wish, you are named as the finder.

## What is in scope

- the Windows client (`Client/`), its updater and its upload code,
- the server and the website at aiondps.com (`Backend/`, `Web-Frontend/`),
- the build and release workflow (`.github/`).

Not in scope: the game itself and NCSOFT's services (report those to NCSOFT), the Npcap driver (report to its authors), and findings that need
an already compromised computer or administrator rights on the player's own machine.

## What the program does and does not do

The client reads the game's network traffic passively through the Npcap driver. It does not touch the game process, send input to the game or
change game files. Uploads to aiondps.com are opt-in and off by default. Releases carry a SHA-256 list (`SHA256SUMS.txt`), a build provenance
attestation (`gh attestation verify <file> --repo SkeeveAN/Aion-DPS-Meter`) and a CycloneDX bill of materials, because the installer is not code-signed.
