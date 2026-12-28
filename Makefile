# Cutline task runner. `make help` lists every target; docs/design.md lists the native commands behind them.
SOLUTION := Cutline.slnx
CONFIGURATION ?= Debug
JOBS ?= 2
MIN_COVERAGE := 85
RUN_ID ?= bench-$(shell date -u +%Y%m%dT%H%M%SZ)
RUN_ID := $(RUN_ID)
TOOL := src/Cutline.Cli/bin/$(CONFIGURATION)/net10.0/cutline.dll

.PHONY: help setup up restore build lint guard test cov smoke check bench bench-whodunit report

help: ## List targets
	@grep -E '^[a-z-]+:.*## ' $(MAKEFILE_LIST) | awk 'BEGIN{FS=":.*## "}{printf "  %-14s %s\n", $$1, $$2}'

setup: ## Install the git hooks for this clone
	git config core.hooksPath scripts/hooks

up: build ## Build, then show the command-line help
	dotnet $(TOOL) --help

restore: ## Restore exactly the locked packages; known vulnerabilities fail the restore
	dotnet restore $(SOLUTION) --locked-mode -m:$(JOBS)

build: restore ## Compile with warnings as errors
	dotnet build $(SOLUTION) --no-restore -c $(CONFIGURATION) -m:$(JOBS) --nologo

lint: restore ## Check formatting and code style
	dotnet format $(SOLUTION) --verify-no-changes --no-restore

guard: ## Check attribution rules and test the guards themselves
	sh scripts/check-attribution.sh
	sh scripts/test-guards.sh

test: build ## Run every test
	dotnet test $(SOLUTION) --no-build -c $(CONFIGURATION) -m:$(JOBS) --nologo

# Only the unit tests are measured: the collector would also instrument, and slow down, every process other tests start.
cov: test ## Run every test, then the unit tests again with the coverage gate for domain and application
	rm -rf artifacts/coverage
	dotnet test tests/Cutline.Core.Tests --no-build -c $(CONFIGURATION) --nologo \
	  --collect "Code Coverage;Format=cobertura" --results-directory artifacts/coverage
	find artifacts/coverage -name '*.cobertura.xml' -exec sh scripts/coverage-gate.sh $(MIN_COVERAGE) {} +

smoke: build ## Build and test the fixtures, compare plans from a restored copy, and interrupt a search
	sh scripts/smoke.sh $(TOOL)

check: guard lint cov smoke ## Everything that must pass before a change is done

bench: ## Measure on the fixture and write results/$(RUN_ID); set RUN_ID, REPETITIONS, SEED
	$(WRAP) $(MAKE) build CONFIGURATION=Release
	sh experiments/run.sh results/$(RUN_ID) Release

bench-whodunit: ## Solve the bundled exercise and write results/$(RUN_ID); set RUN_ID, REPETITIONS
	$(WRAP) $(MAKE) build CONFIGURATION=Release
	sh experiments/whodunit.sh results/$(RUN_ID) Release

report: build ## Rewrite the report of results/$(RUN_ID) from its raw data
	dotnet analysis/Cutline.Analysis/bin/$(CONFIGURATION)/net10.0/Cutline.Analysis.dll results/$(RUN_ID)
