# RiktigRefactor.FuzzTesting

[![Build and test](https://github.com/RiktigRefactor/RiktigRefactor.FuzzTesting/actions/workflows/build-and-test.yml/badge.svg)](https://github.com/RiktigRefactor/RiktigRefactor.FuzzTesting/actions/workflows/build-and-test.yml)
![Status: early development](https://img.shields.io/badge/status-early%20development-orange)

Tests the [RiktigRefactor](https://github.com/RiktigRefactor/riktigrefactor.spec) tools on real open-source projects.
It applies a fixed batch of refactorings to each project in a curated corpus, runs the project's own CI on the result, and reports any refactoring that breaks the build or the tests.

Python, through [RiktigRefactor.Python](https://github.com/RiktigRefactor/RiktigRefactor.Python), is the first language.

See [the design](docs/design.md).

## Usage

- `riktig-fuzz validate corpus` checks every corpus entry.
- `riktig-fuzz curate` curates a new entry; see [Curating an entry](docs/design.md#curating-an-entry).

## Building and testing

Install [mise](https://mise.jdx.dev/), then run `./build-and-test`.
