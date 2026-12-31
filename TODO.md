# To do

- Add Override Marker has nothing to test in the corpus, until [Mesa](https://github.com/projectmesa/mesa) is curated: it accepts only Python 3.12 or later, and `riktig-py` accepts about 4 in 10 of the places in a sample of 100.
  Its workflow is written; `curate` has to run where `gh` may fork into `RiktigRefactor-Corpus`, which a cloud session may not.
  One `riktig-py` call takes up to about 30 seconds on Mesa, so the default selection time would leave few places for each refactoring:

  ```shell
  riktig-fuzz curate --upstream projectmesa/mesa --commit 67e545aac1401d8b0b0a4b1092f8c65f69c04b5c --workflow corpus/python/workflows/projectmesa__mesa.yml --seed 1 --riktig-py path/to/riktig-py --count-per-refactoring 5 --selection-timeout 14400
  ```

  Then add to [the design](docs/design.md#choosing-projects) that Mesa was not chosen at random.
- Local runs: each step parses the whole checkout for the places of every refactoring, also with `--refactoring`; a run of one refactoring applies few steps in a large project.
- Corpus entries for C#, once one-at-a-time corpus runs exist, or batch mode, which is switched off, is back.
- Promote a release once it has had 100 applications over 5 projects, the threshold that the owner chose.
- Local runs: leave more time to find the refactoring that breaks the tests; in 60 minutes, two GuardClauses rename runs ran out after the first bisect step.
- Proposal, for the owner to decide: run the *Fuzz C#* workflow nightly, with a seed that changes each night. No schedule is set.
