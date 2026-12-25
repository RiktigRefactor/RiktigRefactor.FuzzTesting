"""Prints the jobs of the *Fuzz C#* workflow as a GitHub Actions matrix."""

import json
import sys


def project(name, repository, commit, workspace, test):
    return {"name": name, "repository": repository, "commit": commit, "workspace": workspace, "test": test}


def build_then(solution, test):
    return f"dotnet build {solution} -p:TreatWarningsAsErrors=false && {test}"


CORE = [
    project("GuardClauses", "ardalis/GuardClauses", "7a5cbc075fe80066682359b2d086ad3b86864c44", "GuardClauses.slnx",
            "dotnet test GuardClauses.slnx -p:TreatWarningsAsErrors=false"),
    project("MediatR", "jbogard/MediatR", "1fad4c7a35c8dd4e733a0f8d43e28eddc1aa5f5b", "MediatR.slnx",
            "dotnet test MediatR.slnx -p:TreatWarningsAsErrors=false"),
    # Its net462 tests run on Windows only: every target framework is built, and net10.0 is tested.
    project("Stateless", "dotnet-state-machine/stateless", "11960687bb4124baf6cde0b7ea589d9c0abbb85d", "Stateless.sln",
            build_then("Stateless.sln", "dotnet test Stateless.sln --no-build -f net10.0 -p:TreatWarningsAsErrors=false")),
    project("Scrutor", "khellang/Scrutor", "7f315dab5b0f7134a6be58941db1da8c904507e2", "Scrutor.sln",
            build_then("Scrutor.sln", "dotnet run --project test/Scrutor.Tests --no-build")),
    project("DiffPlex", "mmanela/diffplex", "4ae5a4e53849f39e2c0c6aadc9965c3d57a808cb", "Facts.DiffPlex/Facts.DiffPlex.csproj",
            "dotnet test Facts.DiffPlex/Facts.DiffPlex.csproj -p:TreatWarningsAsErrors=false"),
]

# More static members, for Move Static Member.
MORE_STATIC_MEMBERS = [
    project("FluentValidation", "FluentValidation/FluentValidation", "5903fa65863ec66dabf10646b9c09b33130a03e8",
            "src/FluentValidation.Tests/FluentValidation.Tests.csproj",
            "dotnet test src/FluentValidation.Tests/FluentValidation.Tests.csproj -p:TreatWarningsAsErrors=false"),
    project("Serilog", "serilog/serilog", "f951c20cbccf2154eb09920437bd95e8b37f75c0", "test/Serilog.Tests/Serilog.Tests.csproj",
            "dotnet test test/Serilog.Tests/Serilog.Tests.csproj -f net10.0 -p:TreatWarningsAsErrors=false"),
]


def jobs(seeds):
    for seed in seeds:
        for refactoring in ["rename", "extract-method", "extract-iife"]:
            yield from ({"project": of, "refactoring": refactoring, "seed": seed} for of in CORE)
        yield from ({"project": of, "refactoring": "move-static-member", "seed": seed} for of in CORE + MORE_STATIC_MEMBERS)

    # Make Method Static, each followed by its inverse.
    yield from ({"project": of, "refactoring": "round-trip", "seed": seeds[0]} for of in CORE)


print(json.dumps({"include": list(jobs(json.loads(sys.argv[1])))}))
