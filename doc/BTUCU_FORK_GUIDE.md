# BTUCU ModTek fork collaboration guide

Permanent guide for maintainers and AI agents working with both repositories.
Repository names always mean the full GitHub repositories, not the copy of this file.

## Terms and goals

- [BattletechModders/ModTek][bt-modtek]
  - Synonyms: BattletechModders ModTek, BT ModTek, original ModTek, upstream
  - Goals:
      - Unity 2018 compiles and runs correctly.
      - Modding support and backwards compatible support.
- [BATTLETECH-Unofficial-Community-Update/ModTek][btucu-modtek]
  - Synonyms: BTUCU ModTek, BTUCU fork, downstream
  - Goals:
      - Unity 7 support and integration into BT UCU.
      - Patching Mods to run in Unity 7.

## Ownership and collaboration rules

Keep merge conflicts on shared code and configuration to a minimum, examples:
- Both repositories maintain the same build conventions (`ModTek.slnx`, props,
  build commands), including compiling net10.0 (U7) from BT ModTek
  to allow simple Unity 7 startup testing with a UCU 7 install; changes flow from
  BT ModTek into the BTUCU ModTek fork.
- Currently, each repository owns its own CI and workflow files: BT ModTek
  owns Unity 2018 archive CI; the BTUCU ModTek fork owns Unity 7 managed
  references, runtime fixes, tests, packaging, and CI. The BTUCU fork leaves
  BT ModTek workflows untouched, and BTUCU does not try to upstream BT ModTek.
- Unity 7 runtime fixes and tests are not required in BT ModTek
  because CI cannot test Unity 7. Untestable Unity 7 code is best kept in the
  BTUCU ModTek fork unless allowing it in BT ModTek reduces merge
  conflicts or enables manual testing.

Collaboration rules can change, e.g. BT ModTek can change to support BTUCU ModTek
build workflows in the future.

## Do not upstream

Keep BT ModTek focused on its original Unity 2018 goal; do not
upstream fork-specific setup.

Do not upstream and avoid merge conflicts:
- Fork-only build and CI setup.
  The managed-reference NuGet feed and Unity 7 workflows including the `tools/` ci-setup.
- Runtime fixes and testing that cannot be validated in BT ModTek and are not
  necessary for checking changes compatibilities.

## Fork-impacting changes (not in CHANGES.md)

Feature-based list, newest first; no commit/PR references.

- Shimmer plugins:
  - What: Assembly shimming is now a plugin pipeline with core shimmers in separate
    projects deployed to `Mods/ModTek/Shimmers/` and external flat `*Shimmer.dll` plugins.
  - Action: ship the Shimmers deployment and provide mod-specific fixes such as the
    AttackImprovementMod parameter rename as external shimmer mods; remove hardcoded
    ModBugFixes from the fork.
- CI ownership split:
  - What: fork-only managed-reference NuGet plumbing and `tools/` were removed
    from BT ModTek workflows/paths.
  - Action: fix - keep Unity 7 NuGet tooling and Unity 7 CI in fork-only files;
    leave BT ModTek workflows unmodified.
- Build/target reorg:
  - What: old `ModTekTarget`/per-target build layout was replaced by shared
    multi-target solution/props and flat `lib/` layout.
  - Action: fix - build `ModTek.slnx` with the shared game-dir/deploy props and
    adapt fork packaging/tests.

[bt-modtek]: https://github.com/BattletechModders/ModTek
[btucu-modtek]: https://github.com/BATTLETECH-Unofficial-Community-Update/ModTek
