# Project guidance

Helpful shortcuts:
- Development setup and conventions: [Development Guide](doc/DEVELOPMENT_GUIDE.md).
- Contribution requirements, including AI code acceptance: [Contributing](CONTRIBUTING.md).
- Startup, assembly loading, and injectors: [Preloader and Injectors](doc/PRELOADER.md).
- Guidelines managed by BattletechModders ModTek for the BTUCU fork are found at: [BTUCU Fork Guide](doc/BTUCU_FORK_GUIDE.md).
- Mod formats and other documentation: [README](README.md#topics).

## AI rules

- Stay concise and to the point.
- Format of AI written text in PRs, like comments and thread-replies:
  ```markdown
  <AI-generated comment or review text.>

  <sub>by 🤖 <AI service name></sub>
  ```
- Reply directly to applicable threads and questions,
  even if an independent summary comment is made.
- Commits containing AI-assisted changes must include a GitHub co-author trailer in the commit message:
  ```text
  Co-authored-by: <name> <email>
  ```
  Use the AI service's co-author identity and an email associated with its GitHub account when available.

## Project guardrails

- Document non-obvious behavior, intentional restrictions, and their reasons inline where they are implemented.
- Use Unity/Game supplied assemblies, if available. ( TODO fix: exception for CoreCLR assemblies, too many implicit references )
- Keep `ModTek.Common` and `ModTek.Preloader` minimal: never pull game/mod assemblies or heavy dependencies into them.
- Keep `.github/workflows/mod-builder.yml` backwards-compatible: downstream mods import it directly (preserve existing inputs, secrets, and defaults).
- Follow `.editorconfig` and `format.sh`.
- Keep docs scoped to their own component: link out to external tools instead of duplicating their docs.
- Write to `CHANGES.md` only for end-user and mod creator facing changes.
