# NuGetStrongName — Agent Instructions

Project conventions for coding agents and contributors. They add to, and do not repeat, your global instructions. `README.md` covers what the tool does and how to build, test, pack and release it.

## C# code

- Naming is enforced at build time: `.editorconfig` defines the rules, `EnforceCodeStyleInBuild` reports them as IDE1006, and `TreatWarningsAsErrors` makes a violation fail the build. Private and protected fields, instance and static, are `m_camelCase`; constants are PascalCase; public and internal fields are PascalCase; local constants are camelCase.
- Root namespaces start with `JIT.`, for example `JIT.NuGetStrongName` and `JIT.NuGetStrongName.Tool.Tests`.
- Build strings with `$""` interpolation, not `+` concatenation. Arithmetic `+` is unaffected.
- Write the type once and use target-typed `new`: `List<string> names = new();`, not `var names = new List<string>();` or `List<string> names = new List<string>();`. Locals use an explicit type rather than `var`. `.editorconfig` reports this as IDE0090 and IDE0008 at suggestion level, because existing code still uses `var x = new T()`; new code follows the rule now, and the existing code will be updated separately, after which both become warnings.
- Keep every line, including `///` comments and string literals, at 120 characters or fewer. `.editorconfig` sets `max_line_length = 120` for the IDE only, so no build check catches it.
- Before reporting a change done, reread each added line for length and each new identifier against the naming rules. This matters most when code comes from a prototype or a throwaway script.
- Do not name other projects that use this tool or that its conventions came from, in code, docs, plans or commit messages. Describe the convention itself.

## Plans and docs

- Feature work follows a plan in `Docs/<Name>-Plan.md` with a Simplified Chinese translation `Docs/<Name>-Plan.zh-CN.md`. The English plan is authoritative; update the translation in the same change. Use the continue-plan skill to resume one slice at a time.
- Behavior changes are test-first: the new test must fail before the change, and the plan records that.
- A slice is `done` only after Windows and Linux acceptance, both tool target frameworks (`net10.0`, `net11.0`), and a recorded diff review.
