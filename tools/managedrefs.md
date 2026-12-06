# Private managed reference packages

CI pins `battletech-retail-managedrefs`, `battletech-ucu6-managedrefs`, and
`battletech-ucu7-managedrefs` at `1.0.0`. These packages contain compile inputs,
not runtime dependencies. Retail and Unity 6 use `ref/net472`; Unity 7 uses
`ref/net10.0`. Each package records the SHA-256 of every input assembly in
`ManagedFiles.sha256.tsv`. The initial versions were made from the retail,
UCU Unity 6, and UCU Unity 7 installations respectively on 2026-12-06.

To create a new version, run `python tools/managedrefs.py PROFILE MANAGED_DIR
VERSION OUTPUT.nupkg`, where PROFILE is `retail`, `ucu6`, or `ucu7`. Publish
the resulting package to the organization's private GitHub NuGet feed using
an authorized package token. Do not commit packages or tokens. Link the package
to the private BTUCU-Internal repository, grant the ModTek repository Actions
read access, and pin the chosen version in `mod-builder.yml`.

The solution's game-facing assembly targets net472: CI builds retail and UCU
variants against their corresponding references. It restores the Unity 7
references but does not compile that assembly against net10.0. Compilation
does not establish that either output works in a player.
