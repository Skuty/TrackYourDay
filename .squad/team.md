# Squad Team

> TrackYourDay

## Coordinator

| Name | Role | Notes |
|------|------|-------|
| Squad | Coordinator | Routes work, enforces handoffs and reviewer gates. |

## Members

| Name | Role | Charter | Status |
|------|------|---------|--------|
| Lead | Lead | `.squad/agents/lead/charter.md` | Active |
| Frontend | MAUI/Blazor UI | `.squad/agents/frontend/charter.md` | Active |
| Backend | Core Tracking | `.squad/agents/backend/charter.md` | Active |
| Integrations | Teams/Jira/GitLab Integrations | `.squad/agents/integrations/charter.md` | Active |
| Tester | Test Quality | `.squad/agents/tester/charter.md` | Active |

## Built-in Support Agents

| Name | Role | Charter | Status |
|------|------|---------|--------|
| Scribe | Decision Merger | `.squad/agents/scribe/charter.md` | Silent |
| Ralph | Work Monitor | `.squad/agents/ralph/charter.md` | Monitor |
| Rai | RAI Reviewer | `.squad/agents/rai/charter.md` | RAI |
| Fact Checker | Devil's Advocate & Verification Agent | `.squad/agents/fact-checker/charter.md` | Verifier |

## Coding Agent

<!-- copilot-auto-assign: false -->

| Name | Role | Charter | Status |
|------|------|---------|--------|
| @copilot | Coding Agent | — | 🤖 Coding Agent |

### Capabilities

**🟢 Good fit — auto-route when enabled:**
- Bug fixes with clear reproduction steps
- Test coverage (adding missing tests, fixing flaky tests)
- Lint/format fixes and code style cleanup
- Dependency updates and version bumps
- Small isolated features with clear specs
- Boilerplate/scaffolding generation
- Documentation fixes and README updates

**🟡 Needs review — route to @copilot but flag for squad member PR review:**
- Medium features with clear specs and acceptance criteria
- Refactoring with existing test coverage
- API endpoint additions following established patterns
- Migration scripts with well-defined schemas

**🔴 Not suitable — route to squad member instead:**
- Architecture decisions and system design
- Multi-system integration requiring coordination
- Ambiguous requirements needing clarification
- Security-critical changes (auth, encryption, access control)
- Performance-critical paths requiring benchmarking
- Changes requiring cross-team discussion

## Project Context

- **Project:** TrackYourDay
- **Owner:** @Skuty
- **Stack:** C# 12, .NET 8, .NET MAUI, Blazor, MudBlazor, SQLite, ML.NET
- **Description:** A Windows desktop time-tracking application that monitors system and application activity and presents insights.
- **Created:** 2026-12-12T21:37:49.094+01:00
