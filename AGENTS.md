# ModTek Agent Guidance

If `AGENTS.local.md` exists beside this file, follow it for local checkout rules; never commit `*.local.md`.

## AI rules

- Commits containing AI-assisted changes must include a GitHub co-author trailer in the commit message:
  ```text
  Co-authored-by: <name> <email>
  ```
  Use the AI service's co-author identity and an email associated with its GitHub account when available.
- See [Contributing](doc/CONTRIBUTE.md) for human review, LGPL, and verification expectations.

## Project knowledge (`gbrain` fallback)

- **If `gbrain` MCP tools are exposed and accessible:** query before non-trivial work for prior findings or pitfalls; verify any cited file or symbol against the current working tree before acting.
- **If `gbrain` is absent or inaccessible (standard contributor setup):** do not error, stall, or ask to configure it. Use the repository docs below, `.agents/skills/`, `CHANGES.md`, and `git log`.

## Documentation shortcuts

- Build, contributions, and verification: [Contributing](doc/CONTRIBUTE.md), [Development Guide](doc/DEVELOPMENT_GUIDE.md)
- Preloader, Doorstop, and injectors: [Preloader](doc/PRELOADER.md), [Platform File Trees](doc/PLATFORM_FILE_TREES.md)
- HarmonyX and legacy Harmony shims: [Harmony12X](doc/HARMONY12X.md), [HarmonyXInterop](HarmonyXInterop/README.md)
- Logs and mod/JSON formats: [Logging](doc/LOGGING.md), [README](README.md#topics)

## Skills — load before acting

| Situation | Load FIRST |
|---|---|
| Building ModTek, checking a PR, or claiming done/passing | `.agents/skills/modtek-build-and-verify/SKILL.md` |
| Investigating any build error, injector failure, crash, or mod load bug | `.agents/skills/systematic-debugging/SKILL.md` |
