# Developing ModTek

ModTek itself is based on the best practices found in the [Development Guide](doc/DEVELOPMENT_GUIDE.md).

The ModTekPreloader is a special piece of software, as its build downloads and integrates UnityDoorstop into the release build.
It also cannot use any functionality found in BattleTech itself, as it bootstraps the game before it is loaded.

Just use standard GitHub practices in creating a fork and creating a pull request to get your additions into ModTek.

## Code contributions

These guidelines apply to all contributions.
Code includes configuration, e.g. csproj files.

- Keep code concise, clean and understandable.
  Add short and to-the-point comments where code can't be made self-explanatory,
  mostly if the action and the reason diverge (e.g. having a hack or a workaround).
  Prefer code that has proper naming and requires no comments.
- Some questions and reviews can only be answered by the maintainers of ModTek, not third-party
  contributors. Feel free to open PRs or issues, depending on whether you already have code to ask questions about.
- If you are not the sole author of code, you are required to give attribution.
  - You can only contribute LGPL compatible code:
    if you are the author it is no problem, but e.g. third-party GPL code is forbidden.
