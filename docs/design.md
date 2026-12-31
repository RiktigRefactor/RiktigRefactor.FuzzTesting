# Design

RiktigRefactor.FuzzTesting checks that RiktigRefactor's refactorings preserve behavior in real code.
For each project in a curated corpus, it applies a fixed batch of refactorings, runs the project's own CI on the result, and expects it to pass.

The corpus is chosen at random once, then kept stable.
So a change in results comes from a change in the tool, and every failure reproduces.

## Scope

- The corpus is Python only so far, through `riktig-py` from the `main` branch of RiktigRefactor.Python.
  [Local runs](#local-runs) also cover C#, TypeScript and Java.
- Only refactorings the tool accepts are tested.
  Testing refusals is out of scope.
- The corpus runs every night, and can be started by hand (`workflow_dispatch`).
  Triggering runs from tool commits or releases comes later.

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
- `actions` are [protocol](https://github.com/RiktigRefactor/riktigrefactor.spec/blob/main/request-and-result-protocol.md) requests without `workspace`.
  Their locations refer to `baseCommit`, and are applied together as one batch with snapshot semantics.

### Choosing projects

The corpus of every language includes [ApprovalTests](https://github.com/approvals) for that language, such as `approvals/ApprovalTests.Python`.
ApprovalTests exists in many languages and has excellent test coverage.
Add it when adding a language.

The other projects are chosen at random.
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
riktig-fuzz curate --upstream example/project --commit <40-character SHA> --workflow riktig-fuzz.yml --seed 1234 --riktig-py path/to/riktig-py [--count-per-refactoring 100] [--python python] [--corpus corpus]
```

1. Write `riktig-fuzz.yml` by hand from the project's CI: only the build and test jobs, triggered by `push` and `workflow_dispatch`.
   Limiting `push` to `branches: ['**']` saves a run when the base tag is pushed.
1. Fork the project into `RiktigRefactor-Corpus` (`gh repo fork --default-branch-only`), and enable Actions on the fork.
   Wait 10 seconds after forking, before the next GitHub call, because the runs API otherwise answers that the workflow is not found on the default branch.
   Clone the fork into the work directory, after deleting a clone that an earlier attempt left there.
1. Create `baseCommit`: check out `upstreamCommit`, remove every other workflow, and add `riktig-fuzz.yml`.
   The commit has a fixed author and the date of `upstreamCommit`, so curating the same commit with the same workflow again gives the same `baseCommit`.
1. Push `baseCommit` to the branches `riktig-fuzz/curation/baseline-1` to `-3`, and wait for the workflow's push run on each.
   Every run must pass every job, or the project is rejected.
1. Tag `baseCommit` as `riktig-fuzz/base`, and push the tag.
1. Pick candidate refactorings at random from the seed, in the tracked `*.py` files that `riktig-py` sees: random names (outside comments and strings, and not keywords) for rename, with random fresh new names in the old name's style, and random runs of 1 to 3 sibling statements for Extract Non-capturing Lambda / IIFE and Extract Method (which also gets a random fresh name).
   For every other refactoring, `find_refactoring_sites.py` parses the files with `--python` and lists the places where it is likely to be accepted.
   Change Comment and Remove Comment get every whole comment, and Change Comment a fresh comment of one or two lines.
   Add Override Marker gets each method without the marker that may override one of a base class, and each class that has such a method.
   Every refactoring in `riktig-py`'s registry (`riktigrefactor.refactorings`) has places there, unless `RefactoringsNotFuzzed.cs` gives a reason not to try it; an integration test fails otherwise.
   The refactorings take turns, and the same seed and the same files give the same candidates.
1. Try each candidate alone with `riktig-py`, as a batch of one, and keep the accepted ones, until every refactoring that has candidates has `--count-per-refactoring` accepted candidates or `--max-candidates` have been tried.
   Batch mode is switched off for users of `riktig-py`, so `riktig-py batch` here means that `riktig-fuzz` turns it on, with the Python beside `riktig-py` in its virtual environment.
   The batch takes one accepted candidate of each refactoring in turn, so places that one refactoring can't fill go to the others.
   Each candidate gets `--candidate-timeout` seconds (default 60); a candidate that runs longer is killed, with its whole process tree, then logged and skipped as if refused.
   Selection as a whole gets `--selection-timeout` seconds (default 1800); when that is up, curation goes on with the candidates accepted so far.
   Projects with huge generated files, such as the tables in `kjd/idna`, otherwise make selection run for half an hour or more.
1. Run `riktig-py batch --json --experimental` on the whole batch.
   Drop every action it refuses, using `conflictsWith` to see which actions conflicted, and repeat until the batch is accepted with `status` `success`.
   If no action is left, the project is rejected.
1. Apply the batch, commit, push to `riktig-fuzz/curation/refactored`, and wait for the workflow's run.
   If it fails, that's already a bug: `curate` reports it and exits with 3, and keeps the entry, because it is a reproducing case.
1. Write the entry to `corpus/python/<owner>__<repo>.json`.
1. Delete the `riktig-fuzz/curation/*` branches.

`curate` exits with 0 when the entry is written and its refactored run passes, and 1 when the project is rejected.
It talks to GitHub with `gh`, which must be signed in with the `repo` and `workflow` scopes, and pushes with `git` through the clone that `gh` makes.

## A run

A run is a workflow in this repository, `fuzz.yml`, which runs every night and can be started by hand.
One job lists the corpus entries, then a matrix job runs each entry, without stopping the others when one fails:

1. Build `riktig-py` from RiktigRefactor.Python `main` into a virtual environment, and record its commit.
1. Run `riktig-fuzz run` on the entry, which does the rest.

`riktig-fuzz run` runs one entry:

```shell
riktig-fuzz run --entry corpus/python/<owner>__<repo>.json --riktig-py path/to/riktig-py [--riktig-py-commit <SHA>] [--run-id <run id>] [--work-directory <directory>]
```

1. Clone the fork into the work directory, after deleting a clone that an earlier attempt left there, and check out `baseCommit`.
1. Push `baseCommit` to the branch `riktig-fuzz/<run id>/baseline`.
1. Run `riktig-py batch --json --experimental --apply` on the entry's actions, as one atomic batch.
1. If the batch is accepted, commit the edits, with the same fixed author as curation and the date of `baseCommit`, and push to `riktig-fuzz/<run id>/refactored`.
1. Wait for the fork's workflow to finish on the baseline branch, then on the refactored branch, unless the verdict is already known.
1. Delete both branches, however the run ends, even when it fails or is cancelled.
1. Print the verdict, and append it as Markdown to the file that `$GITHUB_STEP_SUMMARY` names, when it is set.

The workflow uses `<run id>` = `<workflow run id>-<attempt>`.
Run by hand, the default is `local-<UTC time>`.
It may only have letters, digits, `.`, `_` and `-`.

### Verdicts

| Baseline | Batch | Refactored CI | Verdict | Exit code |
| --- | --- | --- | --- | --- |
| Fails | — | — | **Stale**: the environment changed under the pinned commit; recurate the entry | 3 |
| Passes | Any action is refused or conflicts | — | **Fail: newly refused** | 1 |
| Passes | The tool errors or crashes | — | **Fail: tool error** | 1 |
| Passes | Accepted | Fails | **Fail: CI**: a refactoring broke the project | 1 |
| Passes | Accepted | Passes | **Pass** | 0 |

When git, `gh` or GitHub fails, so that there is no verdict on `riktig-py`, the verdict is **Error** and the exit code is 2.
A usage error also exits with 1.

The summary lists each entry with its verdict, links to both fork CI runs (or "not run"), and the `riktig-py` commit.
For a newly refused action it also gives the action, the reasons, and the actions it conflicts with.
For a CI failure, the link to the refactored run shows the failing jobs.

Finding which action in a failing batch is to blame is done by hand for now, by rerunning with a subset of the actions.

## As a user

The [Fuzz](../.github/workflows/fuzz.yml) workflow also uses `riktig-py` every night as a user does, on no fork ([_as-a-user.yml](../.github/workflows/_as-a-user.yml), with the scripts in [as-a-user](../as-a-user)):

1. It makes the npm package from RiktigRefactor.Python `main`, and installs that.
1. It follows the [Gilded Rose tutorial](https://github.com/RiktigRefactor/RiktigRefactor.Tutorial.GildedRose), and compares the code after every step with the tutorial's.
1. It follows the katas of RiktigRefactor.Python through the MCP server, and runs each program after every step.
1. It applies a fixed list of refactorings to a huge project, one after the other, and runs the project's own tests before and after.
   `as-a-user/projects/mypy.json` has the commit, the commands and the requests for mypy, which has about 190,000 lines.
   Every request was accepted when it was chosen, so a refusal fails the run too.

When a nightly run fails, whichever part it was, the job `report` opens an issue, or comments on the open one.

RiktigRefactor.Python runs the same workflow on the commit that it is about to publish, and publishes only when it passes.
A pull request that changes this part runs it with the `main` of RiktigRefactor.Python.

## Local runs

`riktig-fuzz local` tests a checkout where it is, with no fork, token or GitHub Actions:

```shell
riktig-fuzz local --language csharp --checkout path/to/project --tool path/to/riktig-cs --workspace App.slnx --setup "dotnet restore App.slnx" --test "dotnet test App.slnx -p:TreatWarningsAsErrors=false" [--seed 1234] [--count 20] [--max-tries 200] [--refactoring rename] [--round-trip] [--tool-commit <SHA>] [--output <directory>]
riktig-fuzz local --language python --checkout path/to/project --tool path/to/riktig-py --test "python -m pytest -q"
riktig-fuzz local --language typescript --checkout path/to/project --tool path/to/riktig-ts/dist/src/cli.js --workspace tsconfig.json --setup "npm ci" --test "npx tsc --noEmit && npm test"
riktig-fuzz local --language java --checkout path/to/project --tool path/to/riktig-java.jar --java path/to/jdk-25/bin/java --workspace src/main/java --test "mvn -q -B test"
```

The test command runs the project's code on this machine, so only test projects that you trust.

1. Clone the checkout's `HEAD` into the output directory, so the checkout is never changed.
1. Run `--setup` once, then `--test`.
   If either fails, the verdict is **Stale**.
   The test command must also build, and should not treat warnings as errors, because a refactoring may rightly add a warning.
1. Apply refactorings one at a time, each to the result of the one before, until `--count` are applied or `--max-tries` candidates have been tried.
   Each pick is a random refactoring, then a random place for it, from the seed: the same seed, checkout and tool repeat a run.
   C# places come from the syntax of the tracked `*.cs` files, and Python places from the same code as [curation](#curating-an-entry).
   TypeScript places come from `find_typescript_sites.js`, which `--node` runs with the TypeScript that `--tool` loads, in the files that the tsconfig includes.
   Java places come from `FindJavaSites.java`, which `--java` runs, in the tracked `*.java` files under `--workspace`.
   Refactorings that are experimental are run with `--experimental`.
   A request that the tool fails on, without refusing it, is a **tool error**.
1. Run `--test` again.
   With `--minutes`, the run stops applying in time for this: it keeps back a third of the budget, or two test runs if they take longer.
   It then finds the first breaking refactoring only as far as the budget allows, and a run that is out of time is **Broken** without one.
   If it fails, but still passes on the unchanged code, find the first refactoring after which it fails, by replaying shorter prefixes, and report it with its diff.
1. Print the verdict, and write it with the seed and every applied command to `report.json` in the output directory, with a count of the reasons for the refusals.
   The file is also written after each candidate, with the verdict **Unfinished**, so a run that is killed keeps its applied steps and refusal counts.

The verdicts are **Passed** (exit 0), **Broken** and **ToolError** (exit 1), and **Stale** (exit 3).

With `--skip-visible-outside-workspace`, a change that the tool warns `visible-outside-workspace` about is left out, and counted with the refusals.
Use it when tests use the code from outside the workspace, where the tool can't update them, as with a Java library.
Those changes then go untested.
It is not for Python.

With `--skip-framework-may-use`, a change that `riktig-cs` warns `framework-may-use` about is left out in the same way:
names that only a framework looks up are out of scope, so a test that fails because of one is no finding.

`riktig-java` compiles the workspace against the JDK alone, so it refuses a workspace that imports a library.
Give it a source tree without dependencies, such as `src/main/java` of a library that has none; `--test` can still run the project's whole build.

With `--round-trip` (C# only), each Make Method Static is followed by Convert Static Method to Instance Method, for the [forms that it accepts](https://github.com/RiktigRefactor/riktigrefactor.spec/blob/main/testing-releases-and-telemetry.md#fuzzing): a `ref` or `in` receiver is left as it is.
The report counts how often the inverse gave back the original text, gave other text, or refused; none of these fails the run.
Python has no round trip, because the inverse does not accept a `@staticmethod`.

The [Fuzz C#](../.github/workflows/fuzz-csharp.yml) workflow does local runs of `riktig-cs` on GitHub Actions, one job for each project, refactoring and seed, and one of round trips for each project.
Every job builds the same commit of RiktigRefactor.CSharp, which the summary names.
Move Static Member also runs on projects with many static members.
It is started by hand, or by a push to a branch named `agent/fuzz-csharp-run…`, and its summary adds up how many refactorings were applied, at how many distinct sites, tested and failed.
A site is a file and the text of the line where the refactoring was asked for.

## Forks

- Pushing to a fork does not notify the upstream project.
  The fuzzer never opens pull requests or issues upstream.
- Actions are disabled by default on a new fork; curation enables them.
- `baseCommit` replaces the upstream workflows with `riktig-fuzz.yml`, so deploy, publish, release and scheduled jobs never run on the fork.
- Each branch of a run is deleted when the run ends, so the forks hold only their default branches and `baseCommit`.
  A tag `riktig-fuzz/base` on `baseCommit` keeps it from being garbage-collected.

## Credentials

The `fuzz.yml` workflow needs a token, `CORPUS_TOKEN`, that can push code and workflow files to the `RiktigRefactor-Corpus` repositories and read their Actions runs.
The workflow gives it to `gh` as `GH_TOKEN`, and `gh auth setup-git` lets `git` push with it.

To create it:

1. Make sure the `RiktigRefactor-Corpus` organization allows fine-grained personal access tokens (organization settings, Personal access tokens), and approve the token there if the organization requires approval.
1. Create a fine-grained personal access token (Settings, Developer settings, Personal access tokens, Fine-grained tokens) with:
   - Resource owner: `RiktigRefactor-Corpus`.
   - Repository access: All repositories, so that newly curated forks are covered.
   - Repository permissions: Contents read and write, Workflows read and write, Actions read and write, and Metadata read-only (which GitHub adds by itself).
   - An expiration date; renew the token before it expires.
1. Add it as a secret of this repository, pasting the token when asked:

   ```shell
   gh secret set CORPUS_TOKEN -R RiktigRefactor/RiktigRefactor.FuzzTesting
   ```

`riktig-fuzz curate` and a local `riktig-fuzz run` use the `gh` login of whoever runs them instead.

## Prerequisites

- The `RiktigRefactor-Corpus` organization, and the token above.

## Later

- Corpus entries for languages other than Python.
- Triggering runs of the corpus from tool commits or releases.
- Finding the guilty action in a failing batch automatically, by bisecting.
- Minimizing a failure into a spec test case.
