# RiktigRefactor.FuzzTesting

[![Build and test](https://github.com/RiktigRefactor/RiktigRefactor.FuzzTesting/actions/workflows/build-and-test.yml/badge.svg)](https://github.com/RiktigRefactor/RiktigRefactor.FuzzTesting/actions/workflows/build-and-test.yml)
![Status: early development](https://img.shields.io/badge/status-early%20development-orange)

RiktigRefactor is a family of refactoring tools that always preserve behavior, including in weird edge cases, in untested code, and in very large and complicated code.<!-- include: https://raw.githubusercontent.com/RiktigRefactor/.github/main/profile/about.include.md -->
The bar: select an arbitrary chunk in the middle of a 10,000-line method, extract a new method, and ship to production without worry.

When Riktig cannot prove a transformation is safe, it refuses with a clear reason instead of guessing.<!-- endInclude -->

Tests the [RiktigRefactor](https://github.com/RiktigRefactor/riktigrefactor.spec) tools on real open-source projects.
It applies a fixed batch of refactorings to each project in a curated corpus, runs the project's own CI on the result, and reports any refactoring that breaks the build or the tests.

The corpus is Python only so far, through [RiktigRefactor.Python](https://github.com/RiktigRefactor/RiktigRefactor.Python).
Local runs also cover C#, TypeScript and Java.

See [the design](docs/design.md).

## Usage

- `riktig-fuzz validate corpus` checks every corpus entry.
- `riktig-fuzz curate` curates a new entry; see [Curating an entry](docs/design.md#curating-an-entry).
- `riktig-fuzz run` runs one entry on its fork and gives a verdict; see [A run](docs/design.md#a-run).
- `riktig-fuzz local` applies random refactorings to a clone of a checkout, and runs the project's tests before and after; see [Local runs](docs/design.md#local-runs).
- The [Fuzz](.github/workflows/fuzz.yml) workflow, nightly or started by hand, runs every entry with `riktig-py` from RiktigRefactor.Python `main`, and uses it [as a user does](docs/design.md#as-a-user); it needs the `CORPUS_TOKEN` secret described in [Credentials](docs/design.md#credentials).

## Building and testing

Install [mise](https://mise.jdx.dev/), then run `./build-and-test`.
