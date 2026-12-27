#!/bin/sh
# Prove that the storefront fixture is a real, passing solution, that a restored, built copy gives the golden plan too,
# and that Ctrl+C ends a whodunit search cleanly.
# Usage: smoke.sh <path to cutline.dll>. Works on a disposable copies.
set -eu
tool=$(cd "$(dirname "$1")" && pwd)/$(basename "$1")
root=$(cd "$(dirname "$0")/.." && pwd)
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
export GIT_CONFIG_GLOBAL=/dev/null GIT_CONFIG_NOSYSTEM=1

mkdir "$work/target"
(cd "$root/fixtures/storefront" && tar -cf - --exclude=bin --exclude=obj .) | tar -xf - -C "$work/target"
cd "$work/target"
git init -q
git add .
git -c user.name=fixture -c user.email=fixture@example.invalid commit -q -m fixture
base=$(git rev-parse HEAD)

dotnet test Storefront.slnx --nologo -v q -m:2
# Not built by the line above, which is the point: dotnet test only sees declared test projects.
dotnet run --project tests/Storefront.Integration/Storefront.Integration.csproj

echo "// changed" >> src/Catalog/PriceList.cs
for format in plain:txt json:json; do
  dotnet "$tool" plan --solution Storefront.slnx --base HEAD "--${format%:*}" | sed "s/$base/<base>/" > "$work/actual"
  diff -u "$root/tests/Cutline.Cli.Tests/Goldens/plan-catalog.${format#*:}" "$work/actual"
done

# A restored project without the test SDK must be classified, not reported as undetermined.
sed '/Microsoft.NET.Test.Sdk/d' tests/Catalog.Tests/Catalog.Tests.csproj > "$work/project"
cp "$work/project" tests/Catalog.Tests/Catalog.Tests.csproj
dotnet "$tool" plan --solution Storefront.slnx --base HEAD --json > "$work/actual"
grep -q '"unknownProjects": \[\]' "$work/actual" || { echo "smoke: restore was not recognized" >&2; exit 1; }

# whodunit never changes the exercise it reads.
mkdir "$work/checkout"
(cd "$root/fixtures/checkout" && tar -cf - --exclude=bin --exclude=obj .) | tar -xf - -C "$work/checkout"
cp -Rp "$work/checkout" "$work/original"

# Interrupt a search in its first trial. Git Bash cannot send Ctrl+C to a Windows program, so this part needs POSIX.
case $(uname -s) in
  MINGW* | MSYS* | CYGWIN*) echo "smoke: interrupt not checked on this platform" ;;
  *)
    mkdir "$work/tmp"
    status=0
    # Ten seconds are enough to start and far too few to finish. timeout sends the signal, because a script's own
    # background jobs would ignore it.
    TMPDIR="$work/tmp" timeout --preserve-status --foreground -s INT 10 \
      dotnet "$tool" whodunit --fixture "$work/checkout" > "$work/actual" 2> "$work/log" || status=$?
    [ "$status" -eq 130 ] || { echo "smoke: interrupted search ended with $status" >&2; cat "$work/log" >&2; exit 1; }
    grep -q '^conclusion: cancelled' "$work/actual" || { echo "smoke: no partial report" >&2; exit 1; }
    [ -z "$(find "$work/tmp" -name 'cutline-whodunit-*')" ] || { echo "smoke: trial folders were left behind" >&2; exit 1; }
    ;;
esac
diff -r "$work/original" "$work/checkout"
echo "smoke: ok"
