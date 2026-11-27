# Design

RiktigRefactor.FuzzTesting checks that RiktigRefactor's refactorings preserve behavior in real code.
For each project in a curated corpus, it applies a fixed batch of refactorings, runs the project's own CI on the result, and expects it to pass.

The corpus is chosen at random once, then kept stable.
So a change in results comes from a change in the tool, and every failure reproduces.

## Scope

- Python first, through `riktig-py` from the `main` branch of RiktigRefactor.Python.
- Only refactorings the tool accepted at curation time are tested.
  Testing refusals is out of scope.
- A run is started by hand (`workflow_dispatch`).
  Triggering runs from tool commits, releases or a schedule comes later.

## The corpus

Each entry is a JSON file under `corpus/<language>/`, named `<owner>__<repo>.json`:

```json
{
  "upstream": "example/project",
  "upstreamCommit": "<40-character SHA>",
  "fork": "RiktigRefactor-Corpus/project",
  "baseCommit": "<40-character SHA>",
  "workflow": "riktig-fuzz.yml",
  "actions": [
    {
      "refactoring": "rename",
      "location": { "file": "src/project/order.py", "start": { "line": 12, "column": 5 }, "end": { "line": 12, "column": 5 } },
      "options": { "newName": "count" }
    }
  ]
}
```

- `upstreamCommit` pins the upstream project.
- `fork` is the project's fork in the dedicated `RiktigRefactor-Corpus` organization.
- `baseCommit` is a commit on the fork: `upstreamCommit` plus the trimmed CI workflow (see [Forks](#forks)).
- `workflow` names the workflow under `.github/workflows` whose result decides pass or fail.
- `actions` are [protocol](https://github.com/RiktigRefactor/riktigrefactor.spec/blob/main/protocol.md) requests without `workspace`.
  Their locations refer to `baseCommit`, and are applied together as one batch with snapshot semantics.

### Choosing projects

A good project:

- is written mostly in Python, at a version `riktig-py` supports;
- has a GitHub Actions workflow that installs dependencies, then runs tests, with no secrets and no services that a fork can't reach;
- passes that workflow on the pinned commit, every time;
- has tests that cover a good part of the code, so a broken refactoring is likely to fail them;
- finishes CI in a reasonable time (say, under 20 minutes);
- has a license that allows forking.

### Curating an entry

1. Fork the project into `RiktigRefactor-Corpus`.
1. Create `baseCommit`: check out `upstreamCommit`, remove every other workflow, and add `riktig-fuzz.yml`, which holds only the build and test jobs, triggered by `push` and `workflow_dispatch`.
1. Run the workflow on `baseCommit` several times (say, 3).
   Every run must pass every job, or the project is rejected.
1. Pick candidate refactorings at random from a recorded seed: random positions on identifiers for rename, random statement ranges for Extract IIFE, with random new names.
1. Keep each candidate that `riktig-py` accepts, until the batch has the target size or the candidates run out.
1. Check that `riktig-py batch` accepts the whole batch with no conflicts, then drop conflicting actions until it does.
1. Run the workflow on the refactored code.
   If it fails, that's already a bug: report it, and keep the entry, because it is a reproducing case.
1. Write the entry to the corpus.

## A run

A run is a workflow in this repository, `fuzz.yml`, with one job per corpus entry:

1. Build `riktig-py` from RiktigRefactor.Python `main`, and record its commit.
1. Check out the fork at `baseCommit`.
1. Push `baseCommit` to the branch `riktig-fuzz/<run id>/baseline`.
1. Run `riktig-py batch` on the entry's actions and apply the edits.
1. Commit, and push to `riktig-fuzz/<run id>/refactored`.
1. Wait for the fork's workflow to finish on both branches.
1. Delete both branches.

### Verdicts

| Baseline | Batch | Refactored CI | Verdict |
|---|---|---|---|
| Fails | — | — | **Stale**: the environment changed under the pinned commit; recurate the entry |
| Passes | Any action is refused or conflicts | — | **Fail**: a newly refused refactoring |
| Passes | The tool errors or crashes | — | **Fail** |
| Passes | Accepted | Fails | **Fail**: a refactoring broke the project |
| Passes | Accepted | Passes | **Pass** |

The run's summary (`$GITHUB_STEP_SUMMARY`) lists each entry with its verdict, links to both fork CI runs, and the `riktig-py` commit.
For a failure it also gives the refused action and its reason, or the failing jobs.

Finding which action in a failing batch is to blame is done by hand for now, by rerunning with a subset of the actions.

## Forks

- Pushing to a fork does not notify the upstream project.
  The fuzzer never opens pull requests or issues upstream.
- Actions are disabled by default on a new fork; curation enables them.
- `baseCommit` replaces the upstream workflows with `riktig-fuzz.yml`, so deploy, publish, release and scheduled jobs never run on the fork.
- Each branch of a run is deleted when the run ends, so the forks hold only their default branches and `baseCommit`.
  A tag `riktig-fuzz/base` on `baseCommit` keeps it from being garbage-collected.

## Credentials

The `fuzz.yml` workflow needs a token, `CORPUS_TOKEN`, that can push code and workflow files to the `RiktigRefactor-Corpus` repositories and read their Actions runs.
A GitHub App installed on that organization, with Contents, Workflows and Actions permissions, is the narrowest option.

## Prerequisites

- `riktig-py batch`: the [batch mode](https://github.com/RiktigRefactor/riktigrefactor.spec/blob/main/protocol.md#batch-mode) of the spec, which RiktigRefactor.Python doesn't have yet.
- The `RiktigRefactor-Corpus` organization, and the token above.

## Later

- Other languages, starting with the ones that already have an implementation.
- Triggering runs from tool commits or releases, and on a schedule.
- Finding the guilty action in a failing batch automatically, by bisecting.
- Minimizing a failure into a spec test case.
