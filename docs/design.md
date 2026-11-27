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
  "seed": 1234,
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
- `seed` is the seed that curation picked the candidate refactorings with.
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

`riktig-fuzz curate` does every step but the first:

```shell
riktig-fuzz curate --upstream example/project --commit <40-character SHA> --workflow riktig-fuzz.yml --seed 1234 --riktig-py path/to/riktig-py [--count 20] [--corpus corpus]
```

1. Write `riktig-fuzz.yml` by hand from the project's CI: only the build and test jobs, triggered by `push` and `workflow_dispatch`.
   Limiting `push` to `branches: ['**']` saves a run when the base tag is pushed.
1. Fork the project into `RiktigRefactor-Corpus` (`gh repo fork --default-branch-only`), and enable Actions on the fork.
1. Create `baseCommit`: check out `upstreamCommit`, remove every other workflow, and add `riktig-fuzz.yml`.
   The commit has a fixed author and the date of `upstreamCommit`, so curating the same commit with the same workflow again gives the same `baseCommit`.
1. Push `baseCommit` to the branches `riktig-fuzz/curation/baseline-1` to `-3`, and wait for the workflow's push run on each.
   Every run must pass every job, or the project is rejected.
1. Tag `baseCommit` as `riktig-fuzz/base`, and push the tag.
1. Pick candidate refactorings at random from the seed, in the tracked `*.py` files that `riktig-py` sees: random names (outside comments and strings, and not keywords) for rename, with random fresh new names in the old name's style, and random runs of 1 to 3 sibling statements for Extract IIFE.
   The same seed and the same files give the same candidates.
1. Try each candidate alone with `riktig-py`, and keep the accepted ones, until the batch has the target size (`--count`) or `--max-candidates` have been tried.
1. Run `riktig-py batch --json` on the whole batch.
   Drop every action it refuses, using `conflictsWith` to see which actions conflicted, and repeat until the batch is accepted with `status` `success`.
   If no action is left, the project is rejected.
1. Apply the batch, commit, push to `riktig-fuzz/curation/refactored`, and wait for the workflow's run.
   If it fails, that's already a bug: `curate` reports it and exits with 3, and keeps the entry, because it is a reproducing case.
1. Write the entry to `corpus/python/<owner>__<repo>.json`.
1. Delete the `riktig-fuzz/curation/*` branches.

`curate` exits with 0 when the entry is written and its refactored run passes, and 1 when the project is rejected.
It talks to GitHub with `gh`, which must be signed in with the `repo` and `workflow` scopes, and pushes with `git` through the clone that `gh` makes.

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

- The `RiktigRefactor-Corpus` organization, and the token above.

## Later

- Other languages, starting with the ones that already have an implementation.
- Triggering runs from tool commits or releases, and on a schedule.
- Finding the guilty action in a failing batch automatically, by bisecting.
- Minimizing a failure into a spec test case.
