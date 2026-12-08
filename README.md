# RiktigRefactor.FuzzTesting

[![Build and test](https://github.com/RiktigRefactor/RiktigRefactor.FuzzTesting/actions/workflows/build-and-test.yml/badge.svg)](https://github.com/RiktigRefactor/RiktigRefactor.FuzzTesting/actions/workflows/build-and-test.yml)
![Status: early development](https://img.shields.io/badge/status-early%20development-orange)

<!-- include: https://raw.githubusercontent.com/RiktigRefactor/.github/main/profile/about.include.md -->
RiktigRefactor is a family of refactoring tools that always preserve behavior, including in weird edge cases, in untested code, and in very large and complicated code.
The bar: select an arbitrary chunk in the middle of a 10,000-line method, extract a new method, and ship to production without worry.

When a tool cannot prove a transformation is safe, it refuses with a clear reason instead of guessing.
<!-- endInclude -->

Tests the [RiktigRefactor](https://github.com/RiktigRefactor/riktigrefactor.spec) tools on real open-source projects.
It applies a fixed batch of refactorings to each project in a curated corpus, runs the project's own CI on the result, and reports any refactoring that breaks the build or the tests.

Python, through [RiktigRefactor.Python](https://github.com/RiktigRefactor/RiktigRefactor.Python), is the first language.

See [the design](docs/design.md).

## Usage

- `riktig-fuzz validate corpus` checks every corpus entry.
- `riktig-fuzz curate` curates a new entry; see [Curating an entry](docs/design.md#curating-an-entry).
- `riktig-fuzz run` runs one entry on its fork and gives a verdict; see [A run](docs/design.md#a-run).
- The [Fuzz](.github/workflows/fuzz.yml) workflow, started by hand, runs every entry with `riktig-py` from RiktigRefactor.Python `main`; it needs the `CORPUS_TOKEN` secret described in [Credentials](docs/design.md#credentials).

## Building and testing

Install [mise](https://mise.jdx.dev/), then run `./build-and-test`.
