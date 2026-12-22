---
name: C#
description: Rules for all C# code
applyTo: "**/*.cs"
---

- Follow `.editorconfig` and the style of neighbouring files. Keep nullable reference types on, and fix warnings rather than hiding them with `!` or `#pragma`.
- Pass a `CancellationToken` through every async I/O call. Never use `.Result`, `.Wait()` or `async void`.
- Split a class when it has more than one reason to change, not because it is long. Prefer composition to inheritance.
- Add an interface only at a real boundary, such as a network, a clock or a model, or when there are several implementations.
- Validate arguments at public boundaries. Catch only exceptions you can handle.
- Log with message templates. Never log secrets, tokens, prompts or personal data.
- Use `TimeProvider`, `IHttpClientFactory` and `Azure.Identity`. Do not put keys or connection strings in code.
- Test methods: name them for the behaviour, keep one reason to fail, and never use `Thread.Sleep`. A skipped test needs a reason with an issue link.
