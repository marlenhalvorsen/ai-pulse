---
name: implement
description: Make failing tests pass with clean production code. Use after write-tests. Part of the TDD pipeline. Enforces Clean Architecture, SOLID, DRY, and zero warnings.
---

# Implement

Make failing tests pass with minimum clean production code.
Tests must already exist and be failing before this skill runs.

## Architecture rules (non-negotiable)
Domain ← Application ← Infrastructure ← Web

- Domain — pure models and enums, zero dependencies
- Application — interfaces, use cases, DTOs — references Domain only
- Infrastructure — fetchers, repository, jobs — depends on the core and its data-access and job libraries
- API handlers and Blazor pages use application contracts. The API composition root wires Infrastructure and owns startup tasks.

## SOLID
- One class, one job
- New data source = new ITrendFetcher — no existing code modified
- All implementations interchangeable via interfaces
- Small focused interfaces: ITrendFetcher, IContentRepository, ITrendingQuery
- All dependencies via constructor — no `new ConcreteClass()` outside Program.cs

## DRY
- Scoring logic only in TrendScoreCalculator
- Keep generic URL classification in UrlClassifier. Existing fetchers assign fixed types for their own sources.
- All config in appsettings.json — never hardcoded

## Security
- API keys only from IConfiguration — never hardcoded, never logged
- Use EF Core parameterised queries for new data access. Do not add raw SQL. The existing startup podcast cleanup uses a fixed DELETE inside a transaction.
- No cookies, no analytics, no PII

## Rules
1. Write minimum code to pass tests — no gold plating
2. `dotnet build` — zero warnings, fix all before continuing
3. `dotnet test` — all tests green including existing tests
4. If existing tests break, fix before continuing
5. Register new services in DependencyInjection.cs

## Commit
```
feat: implement {feature}

AI-Assisted-By: {actual agent name}
```

## Stop condition
Stop after zero warnings and all tests green. Pipeline continues with /review.
