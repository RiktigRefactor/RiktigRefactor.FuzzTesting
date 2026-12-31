# To do

- Add Override Marker has nothing to test in the corpus: `riktig-py` accepts no place there, because no project has both an unmarked override and an import of the marker that it may add.
  Proposal, for the owner to decide: curate a project that accepts only Python 3.12 or later and has overrides without the marker.
- Local runs: each step parses the whole checkout for the places of every refactoring, also with `--refactoring`; a run of one refactoring applies few steps in a large project.
- Corpus entries for C#, once one-at-a-time corpus runs exist, or batch mode, which is switched off, is back.
- Promote a release once it has had 100 applications over 5 projects, the threshold that the owner chose.
- Local runs: leave more time to find the refactoring that breaks the tests; in 60 minutes, two GuardClauses rename runs ran out after the first bisect step.
- Proposal, for the owner to decide: run the *Fuzz C#* workflow nightly, with a seed that changes each night. No schedule is set.
