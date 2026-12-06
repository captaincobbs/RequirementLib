### CODE STYLE

<!-- This is largely copied from my other projects, some of the rules may not apply to this project but are still good to enforce for consistency -->
#### Class Design
- Classes not intended to be inherited from should always be `sealed`.
- Class variables that are not intended to be mutable should always be `readonly`.
- Prefer `init` over `set` when objects should only be configured during initialization.
- Records should generally be `readonly struct`s when value-type semantics are appropriate.
- Avoid mutable `struct`s.
- Avoid mutable static fields and properties, prefer `static` readonly fields and immutable properties except for singletons or dependency injection.
- Prefer constructor injection over property injection for dependencies.
- Avoid service locators.
- Keep classes focused on a single responsibility.
- Blah blah blah prefer composition over inheritance

#### Safety and Error Handling
- Never suppress nullable warnings with `!` without a documented reason.
- Validate public method arguments and throw `ArgumentNullException` or `ArgumentException` when invalid arguments are provided, prefer `ArgumentException.ThrowIf` methods when possible.
- Throw specific exception types whenever possible. If No suitable system exception type exists, create a new one.
- Exception messages should be clear and descriptive. Use `nameof` arguments when the exception type supports it, if possible.
- Do not silently swallow exceptions without a documented reason. Log exceptions and rethrow them if they cannot be handled.
- Preserve the original exception when rethrowing. Use `throw;` instead of `throw ex;`.
- Always dispose of `IDisposable` and `IAsyncDisposable` objects when ownership requires it.
- Prefer traditional `using` statements (blocks) over using declarations.
- If a function returns something you should use it or discard it, do not ignore it.

#### Code Organization
- Prefer longer, descriptive names for variables and functions. Names should be descriptive enough on their own to explain what is being done without comments.
- Comments should explain why something is done, not what is done. The exception to this is for when a library being used has terrible naming.
- Function calls with many arguments should be kept to one line.
- Prefer namespace blocks over file-scoped namespaces.
- Multiple function calls or `if` statements with many conditions should be split across multiple lines.
- Functions using expression bodies should be kept to one line.
- Expression bodies should be preferred for single line functions.
- Functions containing multiple statements should use multiple lines.
- Small XML documentation summaries should be kept on one line when possible.
- Constants should use ALL_CAPS_WITH_UNDERSCORES.
- Local variables and parameters should use camelCase.
- Private and protected fields and properties should use _camelCase.
- Public and internal fields and properties should use PascalCase.
- Class, method, and function names should use PascalCase.
- Interfaces should start with an I, followed by a PascalCase name.
- Do not use magic numbers, use named constants or enums instead.
- Use explicit type declarations for variables and return types.
- Files should end with exactly one newline character.
- Sort directives with `System` namespaces first, followed by project-specific namespaces, then finally third-party namespaces. Sort alphabetically within each group.
- Prefer to not use Primary Constructors except for records.
- Organize methods using regions in the following order:
	1. Public/Internal Properties/Fields
	2. Protected/Private Properties/Fields
	3. Constructors
	4. Public/Internal Methods
	5. Protected Methods
	6. Private Methods

#### Performance
- Avoid LINQ in performance-critical code, especially inside loops, and avoid LINQ when it creates unnecessary allocations.
- Prefer `StringBuilder` when building strings in loops. Avoid repeated string concatenation in loops.
- Avoid unnecessary allocations in frequently executed code.
- Avoid unnecessary collection copies and conversions.

#### Async
- Never use async void except for event handlers.
- Never synchronously block on async operations using `.Result` or `.Wait()`. Use await instead.
- Prefer `await` over manually managing tasks.
- Prefer `ConfigureAwait(false)` when awaiting tasks in library code, unless the synchronization context is required.
- Pass `CancellationToken` through async call chains wherever cancellation is supported.
- Avoid unobserved fire-and-forget tasks.

#### Language Conventions
- Prefer the null-coalescing (`??`), null-conditional access (`?.`, `?[]`), and null-coalescing assignment (`??=`) over explicit null checks.
- Use Ternary operators when appropriate.
- Prefer `is` pattern matching over `== null`.
- Prefer switch expressions for simple-value-based branching.
- Use enums instead of integer constants for representing states.
- Prefer string interpolation over string concatenation when building strings.
- Use StringComparison.Ordinal or StringComparison.OrdinalIgnoreCase when comparing non-linguistic strings.
- Prefer collection expressions when initializing collections, and use collection initializers when possible.
- Prefer target-typed new() when the type can be inferred from the context.
- Avoid unnecessary implicit conversions and operator overloads.
- Avoid using dynamic. Prefer reflection or generics when appropriate.
- Put braces on their own line, except for anonymous functions, do whatever you want.

#### API
- Avoid unnecessary public APIs. Use the most restrictive access modifiers possible.
- Avoid exposing mutable objects through public APIs.
- Prefer read-only collections for public APIs.
- Avoid optional parameters in public APIs when their defaults may need to change, since compiled callers can retain the old default values.
