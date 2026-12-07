---
name: open-pr
description: Push branch and open PR. Final step of pipeline. Always stops after PR.
---

# Open PR

## Pre-conditions
- `dotnet build` zero warnings + `dotnet test` all green
- /review passed
- Not on main

## PR body template
```
{agent attribution line from AGENTS.md}

## Summary
{what was built and why}

## Tests
{new tests and what they verify}

## Decisions
{non-obvious choices and why}
```

## Command
```
gh pr create --title "type: description" --body-file {path-to-pr-description}
```

## Stop
**STOP COMPLETELY after opening PR.**
Do not write code. Do not merge. Wait for human "continue".
