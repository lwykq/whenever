#!/bin/sh
# Builds, then runs the parts of the tests at the same time. "build test" does the same one after the other.
cd "$(dirname "$0")/.." || exit 1
MSYS2_ARG_CONV_EXCL='*' cmd /c '.\build.cmd test none' | grep -v "^All 0" | sed 's/^.*\\whenever\\//'
for part in ${@:-reading random nonsense engine files store claude pc}; do ( out/Tests.exe $part > out/$part.txt 2>&1 ) & done
wait
for part in ${@:-reading random nonsense engine files store claude pc}; do grep -v "checks passed" out/$part.txt; done
