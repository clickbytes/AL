# Engineering rules

These rules apply from the first prototype, including adapters, tools, scripts and tests. Choose the simplest design that separates independent reasons to change.

## SOLID in AL

| Principle | How we check it in AL |
|---|---|
| Single responsibility | The host coordinates sessions. The terminal owner runs the PTY, the snapshot store persists state and admission enforces budgets. A SQLite schema change should touch only the store. |
| Open for extension | A new agent adapter registers without provider-specific exceptions in session logic. |
| Substitutable | Every provider keeps the guarantees of its declared contract. Shared tests cover cancellation, failure and loss of the owner. |
| Segregated interfaces | An observer needs state reads. Controlling input, ending a session and changing limits have separate contracts and permissions. |
| Dependency inversion | Session logic names the operations it needs. The composition layer supplies ConPTY, SQLite and Windows job implementations. |

## In review

- Name the change that should stay local, then check its effect on dependencies and tests.
- One process can contain several responsibilities, as long as the code separates them.
- Justify a new interface or project with a real behavior boundary.
- Check the direction of project references against [the architecture](../ARCHITECTURE.md#projects-and-dependencies).

## Working with agents

[AGENTS.md](../../AGENTS.md) holds the working rules for agents: RTK and CodeGraph, delegation, `/goal` coordination and build output on the build drive.
