# To do

- Corpus entries for C#, once a `riktig-cs` batch command or one-at-a-time corpus runs exist.
- Promote a release once it has had 100 applications over 5 projects, the threshold that the owner chose.
- Local runs for C#: leave out a change that the tool warns `framework-may-use` about, as `--skip-visible-outside-workspace` does for its warning.
  Otherwise a test method that becomes static with a new parameter fails the run, which the owner put out of scope.
