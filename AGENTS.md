# NuGetStrongName — Agent Instructions

Project conventions for coding agents and contributors. They add to, and do not repeat, your global instructions. `README.md` covers what the tool does and how to build, test, pack and release it.

## C# code

- Naming is enforced at build time: `.editorconfig` defines the rules, `EnforceCodeStyleInBuild` reports them as IDE1006, and `TreatWarningsAsErrors` makes a violation fail the build. Private and protected fields, instance and static, are `m_camelCase`; constants are PascalCase; public and internal fields are PascalCase; local constants are camelCase.
- Root namespaces start with `JIT.`, for example `JIT.NuGetStrongName` and `JIT.NuGetStrongName.Tool.Tests`.
- Build strings with `$""` interpolation: a variable or expression goes in a hole, never next to `+`. When a string does not fit on one line, split it into string literals and interpolated strings joined by `+` at the end of each line; every operand of that `+` is a literal or an interpolated string. The operands line up in one column: continuation lines start under the first operand, and when that does not fit in 120 characters, break after `=` and start every operand on its own line four columns further in. This is what Rider produces with "Align multiline constructs → Binary expressions" on. Arithmetic `+` is unaffected.
- Write the type once and use target-typed `new`: `List<string> names = new();`, not `var names = new List<string>();` or `List<string> names = new List<string>();`. Locals use an explicit type rather than `var`, built-in types included. This is enforced at build time: `.editorconfig` sets IDE0090 and IDE0008 to warning, so with `EnforceCodeStyleInBuild` and `TreatWarningsAsErrors` a violation fails the build. The repository does not ship Rider settings: with Rider, set Code Style → C# → Syntax Style → "'var' usage in declarations" to "Use explicit type" so code cleanup does not produce `var` the build rejects.
- When a declaration or assignment is too long, keep the start of the right-hand side on the `=` line and wrap inside it, with continuation lines four columns further in: `string toolDll = Path.Combine(repoDir, "src", ...,` then the remaining arguments on the next line. Break after `=` only when the left-hand side leaves no room for it, or for a `+` chain of strings as described above.
- Never break between a method name and its `(`. When nested calls do not fit, break after the outer call's `(` and put the inner call whole on the next line: `string dependencies = string.Concat(`, then `g.Select(d => $"..."));`.
- A multi-line object or collection initializer ends its last entry with a comma, like every other entry.
- An argument that is an object creation with a multi-line initializer starts on its own line, four columns further in than the call, with `{` and `}` under `new` and the entries four columns further in: `.Add("lib/net48",`, then `new FixtureAssembly`, `{`, `Name = "App",`, `})` on separate lines. Do not align the initializer under a `new` that follows other arguments on the call's line.
- Keep every line, including `///` comments and string literals, at 120 characters or fewer. `.editorconfig` sets `max_line_length = 120` for the IDE only; `LineLengthTests` in `tests/NuGetStrongName.Tool.Tests` checks every `.cs` file under `src/` and `tests/` and fails on any longer line.
- Before reporting a change done, reread each added line for length and each new identifier against the naming rules. This matters most when code comes from a prototype or a throwaway script.
- Do not name other projects that use this tool or that its conventions came from, in code, docs, plans or commit messages. Describe the convention itself.

## Plans and docs

- Feature work follows a plan in `Docs/<Name>-Plan.md` with a Simplified Chinese translation `Docs/<Name>-Plan.zh-CN.md`. The English plan is authoritative; update the translation in the same change. Use the continue-plan skill to resume one slice at a time.
- Behavior changes are test-first: the new test must fail before the change, and the plan records that.
- A slice is `done` only after Windows and Linux acceptance, both tool target frameworks (`net10.0`, `net11.0`), and a recorded diff review.
