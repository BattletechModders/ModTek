# Technical Debt

- The shared Mono.Cecil version is pinned independently of HarmonyX's dependency graph.
  Derive it from that graph if possible, but keep the pin if removing it complicates
  the code or configuration. Avoid adding MonoMod runtime dependencies to injectors.
