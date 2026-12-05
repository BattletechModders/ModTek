# Project guidance

Helpful shortcuts:
- Development setup and conventions: [Development Guide](doc/DEVELOPMENT_GUIDE.md).
- Contribution requirements, including AI code acceptance: [Contributing](doc/CONTRIBUTE.md).
- Startup, assembly loading, and injectors: [Preloader and Injectors](doc/PRELOADER.md).
- Mod formats and other documentation: [README](README.md#topics).

## AI attribution

- Clear AI attribution is required:
  - AI generated code must be attributed as a comment on top using format:
    ```csharp
    // Assisted-by: <agent/service/model identifier(s)>
    ```
    The identifier is best as detailed as possible, to help understand the (non-)intelligence level of the code.
    Just writing AI or even using a custom id is still acceptable, e.g. BTUCU-AI.
    Examples:
    - File-level, if everything was generated (not just moved or renamed):
      ```csharp
      // Assisted-by: DeepSeek v4.1 Flash 1017
      using System;
      ```
    - Method-level, if that single method is within a non-AI file:
      ```csharp
      // Assisted-by: AI
      void Example() { }
      ```
    - Code snipped, if that code snipped is within a non-AI method:
      ```csharp
      // Assisted-by: GPT-6
      DoSomething();
      ```
  - Trivial changes are not to be attributed explicitly but can be contained within an attributed unit:
    e.g. renames of variables, moving of code, copy of (plumbing) code, rename of copied code.
  - Git commits can, but are not required to have AI attribution.
